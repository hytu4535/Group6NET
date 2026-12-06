using PetManagementSystem.ViewModels;
using System.Security.Cryptography;

namespace PetManagementSystem.Services;

public sealed record StoredRecognitionImage(string FileName, string Url);

public sealed class RecognitionImageStorage
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg",
        ".jpeg",
        ".png",
        ".webp"
    };

    private readonly string _directoryPath;

    public RecognitionImageStorage(IWebHostEnvironment environment)
    {
        _directoryPath = Path.GetFullPath(
            Path.Combine(environment.ContentRootPath, "..", "Storage", "recognition"));
    }

    public async Task<StoredRecognitionImage> GetOrSaveAsync(
        string? imageKey,
        IFormFile? imageFile,
        CancellationToken cancellationToken)
    {
        if (imageFile is null ||
            !new RecognitionImageFileAttribute().IsValid(imageFile) ||
            !await PetRecognitionService.HasValidImageSignatureAsync(imageFile, cancellationToken))
        {
            throw new InvalidDataException(
                "Ảnh xác nhận không hợp lệ. Chỉ chấp nhận JPG, JPEG, PNG hoặc WEBP tối đa 5 MB.");
        }

        if (!string.IsNullOrWhiteSpace(imageKey))
        {
            if (!IsValidFileName(imageKey))
            {
                throw new InvalidDataException("Khóa ảnh nhận diện không hợp lệ.");
            }

            var imagePath = Path.Combine(_directoryPath, imageKey);
            if (!File.Exists(imagePath))
            {
                throw new InvalidDataException("Không tìm thấy ảnh nhận diện trong Storage/recognition.");
            }

            await using var storedImage = File.OpenRead(imagePath);
            await using var uploadedImage = imageFile.OpenReadStream();
            var storedHash = await SHA256.HashDataAsync(storedImage, cancellationToken);
            var uploadedHash = await SHA256.HashDataAsync(uploadedImage, cancellationToken);
            if (!CryptographicOperations.FixedTimeEquals(storedHash, uploadedHash))
            {
                throw new InvalidDataException(
                    "Ảnh đã chọn không khớp với ảnh được nhận diện. Hãy nhận diện lại rồi xác nhận.");
            }

            return new StoredRecognitionImage(imageKey, GetImageUrl(imageKey));
        }

        Directory.CreateDirectory(_directoryPath);
        var extension = Path.GetExtension(imageFile.FileName).ToLowerInvariant();
        var fileName = $"{Guid.NewGuid():N}{extension}";
        var destinationPath = Path.Combine(_directoryPath, fileName);

        await using (var destination = new FileStream(
            destinationPath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None))
        {
            await imageFile.CopyToAsync(destination, cancellationToken);
        }

        return new StoredRecognitionImage(fileName, GetImageUrl(fileName));
    }

    public bool TryGetImage(string fileName, out string path, out string contentType)
    {
        path = string.Empty;
        contentType = string.Empty;

        if (!IsValidFileName(fileName))
        {
            return false;
        }

        var imagePath = Path.Combine(_directoryPath, fileName);
        if (!File.Exists(imagePath))
        {
            return false;
        }

        path = imagePath;
        contentType = Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => string.Empty
        };
        return contentType.Length > 0;
    }

    private static bool IsValidFileName(string fileName)
    {
        if (!string.Equals(Path.GetFileName(fileName), fileName, StringComparison.Ordinal))
        {
            return false;
        }

        var extension = Path.GetExtension(fileName);
        return AllowedExtensions.Contains(extension) &&
               Guid.TryParseExact(Path.GetFileNameWithoutExtension(fileName), "N", out _);
    }

    private static string GetImageUrl(string fileName) =>
        $"/PetRecognition/RecognitionImages/{Uri.EscapeDataString(fileName)}";
}
