using System.Security.Claims;
using PetManagementSystem.ViewModels;
using PetManagementSystem.Models;
using PetManagementSystem.Repositories;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;

namespace PetManagementSystem.Services;

public class PetService(
    IPetRepository petRepository,
    IHttpContextAccessor httpContextAccessor,
    ILogger<PetService> logger,
    IWebHostEnvironment webHostEnvironment,
    PetGalleryImageStorage petGalleryImageStorage,
    IPetGalleryAiClient petGalleryAiClient) : IPetService
{
    private const long MaxPetImageSize = 5 * 1024 * 1024;
    private static readonly SemaphoreSlim GalleryReconciliationLock = new(1, 1);
    private static readonly HashSet<string> AllowedPetImageExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".webp" };

    public async Task<List<Pet>> GetAllPetsAsync(string? searchKeyword = null)
    {
        try
        {
            return await petRepository.GetAllAsync(searchKeyword);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Lỗi hệ thống khi lấy danh sách thú cưng với từ khóa: {Keyword}", searchKeyword);
            return [];
        }
    }

    public Task<List<Pet>> GetAdminPetImagePetsAsync() => petRepository.GetAdminPetImagePetsAsync();

    public async Task<PagedResult<PetImage>> GetAdminPetImagesPagedAsync(
        int? petId,
        string? searchKeyword,
        bool? isAvatar,
        int page,
        int pageSize)
    {
        await SynchronizeGalleryMetadataAsync();
        return await petRepository.GetAdminPetImagesPagedAsync(
            petId, searchKeyword, isAvatar, page, pageSize);
    }

    private async Task SynchronizeGalleryMetadataAsync()
    {
        await GalleryReconciliationLock.WaitAsync();
        try
        {
            var galleryFiles = petGalleryImageStorage.GetGalleryImageFiles();
            if (galleryFiles.Count == 0)
            {
                return;
            }

            var petIds = (await petRepository.GetAdminPetImagePetsAsync())
                .Select(pet => pet.Id)
                .ToHashSet();
            var filesByKey = galleryFiles
                .Where(file => petIds.Contains(file.PetId))
                .ToDictionary(
                    file => GetGalleryRecordKey(file.PetId, file.ImageKey),
                    file => file,
                    StringComparer.OrdinalIgnoreCase);
            var existingImages = await petRepository.GetAdminPetImagesAsync();
            var existingByKey = new Dictionary<string, PetImage>(StringComparer.OrdinalIgnoreCase);
            var convertedLegacyUrls = 0;

            foreach (var image in existingImages)
            {
                if (!petGalleryImageStorage.TryGetGalleryImageKey(image.PetId, image.ImageUrl, out var imageKey))
                {
                    continue;
                }

                var recordKey = GetGalleryRecordKey(image.PetId, imageKey);
                if (!filesByKey.TryGetValue(recordKey, out var galleryFile))
                {
                    continue;
                }

                if (!string.Equals(image.ImageUrl, galleryFile.ImageUrl, StringComparison.Ordinal))
                {
                    image.ImageUrl = galleryFile.ImageUrl;
                    convertedLegacyUrls++;
                }

                existingByKey.TryAdd(recordKey, image);
            }

            var newImages = filesByKey
                .Where(entry => !existingByKey.ContainsKey(entry.Key))
                .Select(entry => new PetImage
                {
                    PetId = entry.Value.PetId,
                    ImageUrl = entry.Value.ImageUrl,
                    UploadedAt = entry.Value.UploadedAt
                })
                .ToList();

            await petRepository.SaveGalleryReconciliationAsync(newImages);

            var allImagesByKey = new Dictionary<string, PetImage>(existingByKey, StringComparer.OrdinalIgnoreCase);
            foreach (var image in newImages)
            {
                petGalleryImageStorage.TryGetGalleryImageKey(image.PetId, image.ImageUrl, out var imageKey);
                allImagesByKey[GetGalleryRecordKey(image.PetId, imageKey)] = image;
            }

            foreach (var petFiles in filesByKey.Values.GroupBy(file => file.PetId))
            {
                var petImages = petFiles
                    .Select(file => allImagesByKey[GetGalleryRecordKey(file.PetId, file.ImageKey)])
                    .ToList();
                if (petImages.Any(image => image.IsAvatar))
                {
                    continue;
                }

                var avatarFile = petFiles.OrderBy(file => file.ImageKey, StringComparer.OrdinalIgnoreCase).First();
                await petRepository.SetPetImageAsAvatarAsync(
                    allImagesByKey[GetGalleryRecordKey(avatarFile.PetId, avatarFile.ImageKey)]);
            }

            if (newImages.Count > 0 || convertedLegacyUrls > 0)
            {
                logger.LogInformation(
                    "Synchronized pet gallery metadata: imported {ImportedCount} images and normalized {NormalizedCount} legacy URLs.",
                    newImages.Count,
                    convertedLegacyUrls);
            }
        }
        finally
        {
            GalleryReconciliationLock.Release();
        }
    }

    private static string GetGalleryRecordKey(int petId, string imageKey) =>
        $"{petId}:{imageKey.ToUpperInvariant()}";

    public async Task<PetImage?> AddAdminPetImageAsync(int petId, IFormFile file, bool setAsAvatar)
    {
        await ValidateClientPetImageAsync(file);
        await GalleryReconciliationLock.WaitAsync();
        try
        {
            var pet = await petRepository.GetPetForImageUploadAsync(petId);
            if (pet is null)
            {
                return null;
            }

            var (imageUrl, filePath) = await SaveAvatarAsync(file, petId);
            var image = new PetImage
            {
                PetId = petId,
                ImageUrl = imageUrl,
                UploadedAt = DateTime.UtcNow,
                Pet = pet
            };

            try
            {
                await RegisterGalleryImageAsync(petId, imageUrl);
                await petRepository.AddPetImageAsync(image, setAsAvatar);
                return image;
            }
            catch
            {
                await TryDeleteGalleryImageAsync(petId, imageUrl);
                DeleteFileIfExists(filePath);
                throw;
            }
        }
        finally
        {
            GalleryReconciliationLock.Release();
        }
    }

    public async Task<(bool Success, string ErrorMessage)> SetAdminPetImageAsAvatarAsync(int petId, int imageId)
    {
        await GalleryReconciliationLock.WaitAsync();
        try
        {
            var updated = await petRepository.SetAvatarAsync(petId, imageId);
            return updated ? (true, string.Empty) : (false, "Không tìm thấy ảnh thuộc thú cưng đã chọn.");
        }
        finally
        {
            GalleryReconciliationLock.Release();
        }
    }

    public async Task<(bool Success, string ErrorMessage)> DeleteAdminPetImageAsync(int petId, int imageId)
    {
        await GalleryReconciliationLock.WaitAsync();
        try
        {
            var image = await petRepository.GetAdminPetImageAsync(petId, imageId);
            if (image is null)
            {
                return (false, "Không tìm thấy ảnh thú cưng.");
            }

            var imageKey = GetGalleryImageKey(petId, image.ImageUrl);
            try
            {
                if (imageKey is not null)
                {
                    await petGalleryAiClient.DeleteImageAsync(petId, imageKey);
                }
                await petRepository.DeletePetImageAsync(image);
            }
            catch
            {
                await TryRestoreGalleryImageAsync(petId, image.ImageUrl);
                throw;
            }

            DeletePetImageFile(image.ImageUrl);
            return (true, string.Empty);
        }
        finally
        {
            GalleryReconciliationLock.Release();
        }
    }

    public async Task<PagedResult<Pet>> GetPagedPetsAsync(string? searchKeyword, string? species, string? gender, int? ownerId, bool? hasImages, int page, int pageSize)
    {
        try
        {
            return await petRepository.GetPagedAsync(searchKeyword, species, gender, ownerId, hasImages, page, pageSize);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Lỗi hệ thống khi lấy trang danh sách thú cưng.");
            return new PagedResult<Pet>([], 0, page, pageSize);
        }
    }

    public async Task<Pet?> GetPetByIdAsync(int id)
    {
        try
        {
            return await petRepository.GetByIdAsync(id);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Lỗi khi lấy thông tin thú cưng ID: {PetId}", id);
            return null;
        }
    }

    public async Task<Pet?> GetPetByTokenAsync(string token)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(token)) return null;
            return await petRepository.GetByTokenAsync(token.Trim());
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Lỗi khi lấy thông tin thú cưng theo token: {Token}", token);
            return null;
        }
    }

    public async Task<List<Pet>> GetPetsByUserIdAsync(int userId)
    {
        try
        {
            return await petRepository.GetByUserIdAsync(userId);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Lỗi khi lấy danh sách thú cưng của User ID: {UserId}", userId);
            return [];
        }
    }

    public async Task<(bool Success, string ErrorMessage)> CreatePetAsync(
        Pet pet,
        IFormFile? avatarFile = null)
    {
        string? savedAvatarPath = null;
        string? savedAvatarUrl = null;
        try
        {
            if (IsUserAdmin())
            {
                if (pet.UserId <= 0)
                {
                    return (false, "Vui lòng chọn chủ nuôi cho thú cưng.");
                }
            }
            else
            {
                var currentUserId = GetCurrentUserId();
                if (!currentUserId.HasValue)
                {
                    return (false, "Người dùng chưa đăng nhập hoặc không xác định được danh tính.");
                }

                pet.UserId = currentUserId.Value;
            }

            if (!TryNormalizePetText(pet, out var validationError))
            {
                return (false, validationError);
            }

            if (avatarFile is not null)
            {
                await ValidateClientPetImageAsync(avatarFile);
            }

            await petRepository.AddAsync(pet);
            if (avatarFile is not null)
            {
                var (avatarUrl, filePath) = await SaveAvatarAsync(avatarFile, pet.Id);
                savedAvatarUrl = avatarUrl;
                savedAvatarPath = filePath;
                await RegisterGalleryImageAsync(pet.Id, avatarUrl);
                await petRepository.AddPetImageAsync(new PetImage
                {
                    PetId = pet.Id,
                    ImageUrl = avatarUrl,
                    UploadedAt = DateTime.UtcNow
                }, setAsAvatar: true);
            }

            return (true, string.Empty);
        }
        catch (Exception ex)
        {
            if (savedAvatarUrl is not null)
            {
                await TryDeleteGalleryImageAsync(pet.Id, savedAvatarUrl);
            }
            DeleteFileIfExists(savedAvatarPath);
            if (pet.Id > 0 && avatarFile is not null)
            {
                try
                {
                    await petRepository.DeleteAsync(pet.Id);
                }
                catch (Exception rollbackException)
                {
                    logger.LogError(
                        rollbackException,
                        "Không thể hoàn tác hồ sơ thú cưng {PetId} sau khi tải ảnh thất bại.",
                        pet.Id);
                }
            }

            logger.LogError(ex, "Lỗi hệ thống khi thêm thú cưng mới.");
            return (false, ex is PetGallerySyncException or InvalidDataException or ArgumentException
                ? ex.Message
                : "Không thể thêm thú cưng do lỗi hệ thống.");
        }
    }

    public async Task<(bool Success, string ErrorMessage)> UpdatePetAsync(
        Pet pet,
        IFormFile? avatarFile = null)
    {
        string? savedAvatarPath = null;
        string? savedAvatarUrl = null;
        try
        {
            var existingPet = await petRepository.GetByIdAsync(pet.Id);
            if (existingPet is null)
            {
                return (false, "Không tìm thấy thông tin thú cưng.");
            }

            // Kiểm tra quyền chỉnh sửa
            var currentUserId = GetCurrentUserId();
            var isUserAdmin = IsUserAdmin();
            if (!isUserAdmin && existingPet.UserId != currentUserId)
            {
                return (false, "Bạn không có quyền chỉnh sửa thú cưng này.");
            }

            if (isUserAdmin)
            {
                if (pet.UserId <= 0)
                {
                    return (false, "Vui lòng chọn chủ nuôi cho thú cưng.");
                }

                existingPet.UserId = pet.UserId;
            }

            if (!TryNormalizePetText(pet, out var validationError))
            {
                return (false, validationError);
            }

            existingPet.Name = pet.Name;
            existingPet.Species = pet.Species;
            existingPet.Breed = pet.Breed;
            existingPet.Gender = pet.Gender;
            existingPet.WeightKg = pet.WeightKg;

            (string Url, string FilePath)? avatar = avatarFile is null
                ? null
                : await SaveAvatarAsync(avatarFile, existingPet.Id);
            savedAvatarUrl = avatar?.Url;
            savedAvatarPath = avatar?.FilePath;

            if (avatar is not null)
            {
                await RegisterGalleryImageAsync(existingPet.Id, avatar.Value.Url);
            }
            await petRepository.UpdateAsync(existingPet, avatar?.Url);

            return (true, string.Empty);
        }
        catch (Exception ex)
        {
            if (savedAvatarUrl is not null)
            {
                await TryDeleteGalleryImageAsync(pet.Id, savedAvatarUrl);
            }
            DeleteFileIfExists(savedAvatarPath);
            logger.LogError(ex, "Lỗi hệ thống khi cập nhật thú cưng ID: {PetId}", pet.Id);
            return (false, ex is PetGallerySyncException or InvalidDataException
                ? ex.Message
                : "Không thể cập nhật thú cưng do lỗi hệ thống.");
        }
    }

    public async Task<(bool Success, string ErrorMessage)> SetPetAvatarAsync(int petId, int imageId)
    {
        try
        {
            var pet = await petRepository.GetByIdAsync(petId);
            if (pet is null)
            {
                return (false, "Không tìm thấy thú cưng.");
            }

            var currentUserId = GetCurrentUserId();
            if (!IsUserAdmin() && pet.UserId != currentUserId)
            {
                return (false, "Bạn không có quyền thay đổi ảnh đại diện của thú cưng này.");
            }

            var updated = await petRepository.SetAvatarAsync(petId, imageId);
            return updated
                ? (true, string.Empty)
                : (false, "Ảnh được chọn không thuộc thư viện của thú cưng này.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Lỗi khi đặt ảnh {ImageId} làm ảnh đại diện cho thú cưng {PetId}.", imageId, petId);
            return (false, "Không thể cập nhật ảnh đại diện do lỗi hệ thống.");
        }
    }

    public async Task<(bool Success, string ErrorMessage)> DeletePetAsync(int id)
    {
        Pet? petToRestore = null;
        var galleryDeleteAttempted = false;
        var petDeleted = false;
        try
        {
            var pet = await petRepository.GetByIdAsync(id);
            if (pet is null)
            {
                return (false, "Không tìm thấy thú cưng cần xóa.");
            }

            // Kiểm tra quyền xóa
            var currentUserId = GetCurrentUserId();
            var isUserAdmin = IsUserAdmin();
            if (!isUserAdmin && pet.UserId != currentUserId)
            {
                return (false, "Bạn không có quyền xóa thú cưng này.");
            }

            petToRestore = pet;
            galleryDeleteAttempted = true;
            await petGalleryAiClient.DeletePetAsync(id);
            await petRepository.DeleteAsync(id);
            petDeleted = true;
            foreach (var image in pet.PetImages)
            {
                try
                {
                    DeletePetImageFile(image.ImageUrl);
                }
                catch (Exception cleanupException)
                {
                    logger.LogWarning(
                        cleanupException,
                        "Không thể xóa tệp ảnh {ImageUrl} sau khi xóa thú cưng {PetId}.",
                        image.ImageUrl,
                        id);
                }
            }

            return (true, string.Empty);
        }
        catch (Exception ex)
        {
            if (galleryDeleteAttempted && !petDeleted && petToRestore is not null)
            {
                await TryRestoreGalleryPetAsync(petToRestore);
            }

            logger.LogError(ex, "Lỗi hệ thống khi xóa thú cưng ID: {PetId}", id);
            return (false, ex is PetGallerySyncException
                ? ex.Message
                : "Không thể xóa thú cưng vì còn ràng buộc.");
        }
    }

    private static bool TryNormalizePetText(Pet pet, out string error)
    {
        pet.Name = pet.Name?.Trim() ?? string.Empty;
        pet.Species = pet.Species?.Trim() ?? string.Empty;
        pet.Breed = pet.Breed?.Trim();

        if (string.IsNullOrEmpty(pet.Name))
        {
            error = "Tên thú cưng không được để trống.";
            return false;
        }
        if (pet.Name.Length > 100)
        {
            error = "Tên thú cưng không được vượt quá 100 ký tự.";
            return false;
        }
        if (string.IsNullOrEmpty(pet.Species))
        {
            error = "Loài thú cưng không được để trống.";
            return false;
        }
        if (pet.Species.Length > 50)
        {
            error = "Loài thú cưng không được vượt quá 50 ký tự.";
            return false;
        }
        if (string.IsNullOrEmpty(pet.Breed))
        {
            error = "Giống thú cưng không được để trống.";
            return false;
        }
        if (pet.Breed.Length > 80)
        {
            error = "Giống thú cưng không được vượt quá 80 ký tự.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private int? GetCurrentUserId()
    {
        var claimValue = httpContextAccessor.HttpContext?.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(claimValue, out var userId) ? userId : null;
    }

    private bool IsUserAdmin()
    {
        return httpContextAccessor.HttpContext?.User?.IsInRole("admin") ?? false;
    }

    public Task<PagedResult<Pet>> GetClientPetsPagedAsync(int userId, int page, int pageSize)
    {
        return petRepository.GetPagedByUserIdAsync(userId, page, pageSize);
    }

    public Task<Pet?> GetClientPetAsync(int userId, int petId)
    {
        return petRepository.GetByIdAndUserIdAsync(petId, userId);
    }

    public async Task<Pet> CreateClientPetAsync(int userId, Pet pet)
    {
        pet.UserId = userId;
        pet.Name = pet.Name.Trim();
        pet.Species = pet.Species.Trim();
        pet.Breed = pet.Breed?.Trim();
        await petRepository.AddClientPetAsync(pet);
        return pet;
    }

    public async Task<Pet?> UpdateClientPetAsync(int userId, int petId, Pet updatedPet)
    {
        var pet = await petRepository.GetByIdAndUserIdAsync(petId, userId);
        if (pet is null)
        {
            return null;
        }

        pet.Name = updatedPet.Name.Trim();
        pet.Species = updatedPet.Species.Trim();
        pet.Breed = updatedPet.Breed?.Trim();
        pet.Gender = updatedPet.Gender;
        pet.WeightKg = updatedPet.WeightKg;
        await petRepository.UpdateClientPetAsync(pet);
        return pet;
    }

    public async Task<(bool Success, string? ErrorMessage)> DeleteClientPetAsync(int userId, int petId)
    {
        var pet = await petRepository.GetByIdAndUserIdAsync(petId, userId);
        if (pet is null)
        {
            return (false, "Không tìm thấy thú cưng.");
        }

        if (await petRepository.HasAppointmentsAsync(petId))
        {
            return (false, "Không thể xóa thú cưng vì vẫn còn lịch hẹn liên quan. Bạn hãy giữ lại hồ sơ để bảo toàn lịch sử.");
        }

        try
        {
            await petRepository.DeleteClientPetAsync(pet);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 547 })
        {
            return (false, "Không thể xóa thú cưng vì vẫn còn dữ liệu liên quan, chẳng hạn như lịch hẹn.");
        }
        catch
        {
            throw;
        }

        try
        {
            await petGalleryAiClient.DeletePetAsync(petId);
        }
        catch (PetGallerySyncException cleanupException)
        {
            logger.LogWarning(
                cleanupException,
                "Không thể dọn gallery AI cho thú cưng {PetId} sau khi đã xóa dữ liệu chính.",
                petId);
        }

        foreach (var image in pet.PetImages)
        {
            try
            {
                DeletePetImageFile(image.ImageUrl);
            }
            catch (Exception cleanupException)
            {
                logger.LogWarning(
                    cleanupException,
                    "Không thể xóa tệp ảnh {ImageUrl} sau khi xóa thú cưng {PetId}.",
                    image.ImageUrl,
                    petId);
            }
        }

        return (true, null);
    }

    public async Task<PetImage?> AddClientPetImageAsync(
        int userId,
        int petId,
        IFormFile file,
        bool setAsAvatar)
    {
        await ValidateClientPetImageAsync(file);
        await GalleryReconciliationLock.WaitAsync();
        try
        {
            if (await petRepository.GetByIdAndUserIdAsync(petId, userId) is null)
            {
                return null;
            }

            var (imageUrl, physicalPath) = await SaveAvatarAsync(file, petId);
            var image = new PetImage
            {
                PetId = petId,
                ImageUrl = imageUrl,
                UploadedAt = DateTime.UtcNow
            };

            try
            {
                await RegisterGalleryImageAsync(petId, imageUrl);
                await petRepository.AddPetImageAsync(image, setAsAvatar);
                return image;
            }
            catch
            {
                await TryDeleteGalleryImageAsync(petId, imageUrl);
                DeleteFileIfExists(physicalPath);
                throw;
            }
        }
        finally
        {
            GalleryReconciliationLock.Release();
        }
    }

    public async Task ValidateClientPetImageAsync(IFormFile file)
    {
        if (file.Length == 0 || file.Length > MaxPetImageSize)
        {
            throw new ArgumentException("Ảnh phải có dung lượng từ 1 byte đến 5 MB.");
        }

        var extension = Path.GetExtension(file.FileName);
        if (!AllowedPetImageExtensions.Contains(extension))
        {
            throw new ArgumentException("Chỉ chấp nhận ảnh JPG, PNG hoặc WEBP.");
        }

        var signature = new byte[12];
        await using var stream = file.OpenReadStream();
        var bytesRead = await stream.ReadAsync(signature);
        var isJpeg = bytesRead >= 3 && signature[0] == 0xFF && signature[1] == 0xD8 && signature[2] == 0xFF;
        var isPng = bytesRead >= 8 &&
            signature.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        var isWebp = bytesRead >= 12 &&
            signature.AsSpan(0, 4).SequenceEqual("RIFF"u8) &&
            signature.AsSpan(8, 4).SequenceEqual("WEBP"u8);
        var extensionMatchesContent =
            (extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
             extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase)) && isJpeg ||
            extension.Equals(".png", StringComparison.OrdinalIgnoreCase) && isPng ||
            extension.Equals(".webp", StringComparison.OrdinalIgnoreCase) && isWebp;

        if (!extensionMatchesContent)
        {
            throw new ArgumentException("Nội dung tệp không khớp với định dạng ảnh được hỗ trợ.");
        }
    }

    public async Task<List<PetImage>?> GetClientPetImagesAsync(int userId, int petId)
    {
        var pet = await petRepository.GetByIdAndUserIdAsync(petId, userId);
        return pet?.PetImages.OrderByDescending(image => image.UploadedAt).ToList();
    }

    public async Task<bool> DeleteClientPetImageAsync(int userId, int petId, int imageId)
    {
        await GalleryReconciliationLock.WaitAsync();
        try
        {
            var image = await petRepository.GetPetImageAsync(imageId, petId, userId);
            if (image is null)
            {
                return false;
            }

            var imageKey = GetGalleryImageKey(petId, image.ImageUrl);
            try
            {
                if (imageKey is not null)
                {
                    await petGalleryAiClient.DeleteImageAsync(petId, imageKey);
                }
                await petRepository.DeletePetImageAsync(image);
            }
            catch
            {
                await TryRestoreGalleryImageAsync(petId, image.ImageUrl);
                throw;
            }

            DeletePetImageFile(image.ImageUrl);
            return true;
        }
        finally
        {
            GalleryReconciliationLock.Release();
        }
    }

    public async Task<bool> SetClientPetImageAsAvatarAsync(int userId, int petId, int imageId)
    {
        await GalleryReconciliationLock.WaitAsync();
        try
        {
            var image = await petRepository.GetPetImageAsync(imageId, petId, userId);
            if (image is null)
            {
                return false;
            }

            await petRepository.SetPetImageAsAvatarAsync(image);
            return true;
        }
        finally
        {
            GalleryReconciliationLock.Release();
        }
    }

    private async Task<(string Url, string FilePath)> SaveAvatarAsync(IFormFile file, int petId)
    {
        await ValidateClientPetImageAsync(file);
        return await petGalleryImageStorage.SaveAsync(petId, file);
    }

    private async Task RegisterGalleryImageAsync(int petId, string imageUrl)
    {
        var imageKey = GetGalleryImageKey(petId, imageUrl);
        if (imageKey is null)
        {
            throw new InvalidOperationException("Ảnh không nằm trong Storage/gallery của thú cưng.");
        }

        await petGalleryAiClient.RegisterImageAsync(petId, imageKey);
    }

    private string? GetGalleryImageKey(int petId, string imageUrl) =>
        petGalleryImageStorage.TryGetGalleryImageKey(petId, imageUrl, out var imageKey)
            ? imageKey
            : null;

    private async Task TryDeleteGalleryImageAsync(int petId, string imageUrl)
    {
        var imageKey = GetGalleryImageKey(petId, imageUrl);
        if (imageKey is null)
        {
            return;
        }

        try
        {
            await petGalleryAiClient.DeleteImageAsync(petId, imageKey);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Không thể hoàn tác đồng bộ ảnh {ImageKey} của thú cưng {PetId}.",
                imageKey,
                petId);
        }
    }

    private async Task TryRestoreGalleryImageAsync(int petId, string imageUrl)
    {
        var imageKey = GetGalleryImageKey(petId, imageUrl);
        if (imageKey is null ||
            !petGalleryImageStorage.TryGetFilePath(imageUrl, out var filePath) ||
            !File.Exists(filePath))
        {
            return;
        }

        try
        {
            await petGalleryAiClient.RegisterImageAsync(petId, imageKey);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Không thể khôi phục đồng bộ ảnh {ImageKey} của thú cưng {PetId}.",
                imageKey,
                petId);
        }
    }

    private async Task TryRestoreGalleryPetAsync(Pet pet)
    {
        foreach (var image in pet.PetImages)
        {
            await TryRestoreGalleryImageAsync(pet.Id, image.ImageUrl);
        }
    }

    private static void DeleteFileIfExists(string? filePath)
    {
        if (!string.IsNullOrWhiteSpace(filePath) && File.Exists(filePath))
        {
            File.Delete(filePath);
        }
    }

    private void DeletePetImageFile(string imageUrl)
    {
        if (petGalleryImageStorage.TryDeleteFile(imageUrl))
        {
            return;
        }

        var relativePath = imageUrl.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
        var physicalPath = Path.GetFullPath(Path.Combine(webHostEnvironment.WebRootPath, relativePath));
        var uploadRoot = Path.GetFullPath(Path.Combine(webHostEnvironment.WebRootPath, "uploads", "pets"))
            + Path.DirectorySeparatorChar;
        if (physicalPath.StartsWith(uploadRoot, StringComparison.OrdinalIgnoreCase) && File.Exists(physicalPath))
        {
            File.Delete(physicalPath);
        }
    }
}