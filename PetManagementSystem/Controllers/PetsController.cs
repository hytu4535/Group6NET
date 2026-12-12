using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PetManagementSystem.Data;
using PetManagementSystem.Helpers;
using PetManagementSystem.Hubs;
using PetManagementSystem.Models;
using PetManagementSystem.Services;
using PetManagementSystem.ViewModels;
using PetManagementSystem.ViewModels.Pets;
using System.Security.Claims;

namespace PetManagementSystem.Controllers;

[Authorize]
public class PetsController(
    IPetService petService,
    AppDbContext dbContext,
    IConfiguration configuration,
    INotificationService notificationService,
    IHubContext<NotificationHub> notificationHub,
    ILostPetSightingEmailDispatcher emailDispatcher,
    ILogger<PetsController> logger) : Controller
{
    private const long MaximumAvatarRequestBytes =
        RecognitionImageFileAttribute.MaximumFileSizeBytes + 64 * 1024;

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConsentEntitlementResolution(int id, bool accepted)
    {
        var userId = User.GetUserId();
        if (userId is null) return Challenge();
        var resolution = await dbContext.PetPackageEntitlementResolutions
            .Include(item => item.PetPackage)
                .ThenInclude(package => package!.Pet)
            .FirstOrDefaultAsync(item => item.Id == id && item.Status == 0
                && item.PetPackage!.Pet!.UserId == userId.Value);
        if (resolution is null) return NotFound();
        resolution.Status = accepted ? (byte)1 : (byte)3;
        if (accepted)
        {
            resolution.CustomerConsentedAt = DateTime.Now;
            resolution.CustomerConsentedByUserId = userId.Value;
        }

        await dbContext.SaveChangesAsync();
        TempData[accepted ? "SuccessMessage" : "ErrorMessage"] = accepted
            ? "Đã ghi nhận bạn đồng ý với phương án; Admin cần xác nhận triển khai."
            : "Đã ghi nhận bạn chưa đồng ý. Quyền lợi và lượt Combo vẫn được giữ nguyên.";
        return RedirectToAction(nameof(Details), new { id = resolution.PetPackage!.PetId });
    }

    // GET: /Pets
    public async Task<IActionResult> Index(string? searchKeyword)
    {
        var pets = await petService.GetAllPetsAsync(searchKeyword);
        ViewData["SearchKeyword"] = searchKeyword;
        return View(pets);
    }

    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> PublicInfo(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return NotFound();

        var petInfo = await dbContext.Pets.AsNoTracking()
            .Where(pet => pet.QrToken == token.Trim())
            .Select(pet => new PetPublicInfoViewModel
            {
                Name = pet.Name,
                Species = pet.Species,
                Breed = pet.Breed,
                Gender = pet.Gender,
                WeightKg = pet.WeightKg,
                IsLost = pet.IsLost,
                LostSince = pet.LostSince,
                LostNote = pet.LostNote,
                OwnerName = pet.User == null ? string.Empty : (pet.User.FullName ?? pet.User.Username),
                PhoneNumber = pet.IsLost && pet.ShareContactWhenLost ? pet.User!.PhoneNumber : null,
                AvatarUrl = pet.PetImages.OrderByDescending(image => image.IsAvatar).Select(image => image.ImageUrl).FirstOrDefault() ?? "/images/pet-avatar-default.jpeg"
            }).FirstOrDefaultAsync();
        if (petInfo is null) return NotFound();
        petInfo = new PetPublicInfoViewModel
        {
            Name = petInfo.Name,
            Species = petInfo.Species,
            Breed = petInfo.Breed,
            Gender = petInfo.Gender,
            WeightKg = petInfo.WeightKg,
            IsLost = petInfo.IsLost,
            LostSince = petInfo.LostSince,
            LostNote = petInfo.LostNote,
            OwnerName = petInfo.OwnerName,
            PhoneNumber = petInfo.PhoneNumber,
            AvatarUrl = petInfo.AvatarUrl,
            GoogleMapsApiKey = configuration["GoogleMaps:ApiKey"]
        };
        return View(petInfo);
    }

    [AllowAnonymous]
    [HttpPost("/Pets/ReportSighting")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("pet-sighting")]
    public async Task<IActionResult> ReportSighting(string? token, string? latitude, string? longitude, string? message, string? finderContact)
    {
        token = token?.Trim();
        var pet = string.IsNullOrWhiteSpace(token)
            ? null
            : await dbContext.Pets.Include(item => item.User)
                .FirstOrDefaultAsync(item => item.QrToken == token && item.IsLost);
        if (pet is null) return NotFound();

        var note = message?.Trim();
        var contact = finderContact?.Trim();
        if (string.IsNullOrWhiteSpace(note) || note.Length > 500 || (message?.Length ?? 0) > 500 ||
            (contact?.Length ?? 0) > 100 ||
            !decimal.TryParse(latitude, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lat) ||
            !decimal.TryParse(longitude, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lng) ||
            lat < -90 || lat > 90 || lng < -180 || lng > 180)
        {
            TempData["SightingError"] = "Vui lòng nhập lời nhắn tối đa 500 ký tự và chọn vị trí hợp lệ trên bản đồ.";
            return RedirectToAction(nameof(PublicInfo), new { token });
        }

        var sightingTime = DateTime.Now;
        dbContext.PetSightings.Add(new PetSighting
        {
            PetId = pet.Id,
            Latitude = lat,
            Longitude = lng,
            Message = note,
            FinderContact = string.IsNullOrWhiteSpace(contact) ? null : contact,
            CreatedAt = sightingTime,
            IsRead = false
        });
        await dbContext.SaveChangesAsync();

        var shortMessage = note.Length <= 160 ? note : note[..157] + "...";
        var notificationMessage = $"Có người báo đã thấy {pet.Name}: {shortMessage}";
        try
        {
            await notificationService.SendNotificationAsync(pet.UserId, notificationMessage, "lost_pet", pet.Id);
        }
        catch (Exception exception)
        {
            logger.LogError(exception,
                "Không lưu được thông báo cho báo cáo nhìn thấy của thú cưng {PetId}, chủ nuôi {OwnerId}.",
                pet.Id, pet.UserId);
        }

        try
        {
            await notificationHub.Clients.Group($"user-{pet.UserId}").SendAsync("lostPetSighting", new
            {
                message = notificationMessage,
                petId = pet.Id,
                mapUrl = Url.Action(nameof(LostMap), "Pets", new { id = pet.Id }) ?? $"/Pets/LostMap/{pet.Id}"
            });
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Không phát được SignalR event cho báo cáo nhìn thấy của thú cưng {PetId}.", pet.Id);
        }

        var configuredBaseUrl = configuration["PublicBaseUrl"]?.TrimEnd('/');
        var mapUrl = Uri.TryCreate(configuredBaseUrl, UriKind.Absolute, out var baseUri) &&
            (baseUri.Scheme == Uri.UriSchemeHttp || baseUri.Scheme == Uri.UriSchemeHttps)
                ? $"{configuredBaseUrl}/Pets/LostMap/{pet.Id}"
                : Url.Action(nameof(LostMap), "Pets", new { id = pet.Id }, Request.Scheme) ?? $"/Pets/LostMap/{pet.Id}";
        try
        {
            emailDispatcher.Queue(pet.Id, pet.User?.Email, pet.Name, sightingTime, note, contact, mapUrl);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Không thể xếp hàng email báo nhìn thấy của thú cưng {PetId}.", pet.Id);
        }

        TempData["SightingSuccess"] = "Cảm ơn bạn đã gửi vị trí nhìn thấy thú cưng.";
        return RedirectToAction(nameof(PublicInfo), new { token });
    }

    [HttpGet("/Pets/LostMap/{id:int}")]
    public async Task<IActionResult> LostMap(int id)
    {
        var userId = User.GetUserId();
        if (userId is null) return Challenge();
        var pet = await dbContext.Pets.AsNoTracking()
            .Where(item => item.Id == id && item.UserId == userId.Value)
            .Select(item => new { item.Id, item.Name, item.IsLost })
            .FirstOrDefaultAsync();
        if (pet is null) return NotFound();

        var sightings = await dbContext.PetSightings.AsNoTracking()
            .Where(sighting => sighting.PetId == id)
            .OrderByDescending(sighting => sighting.CreatedAt)
            .Select(sighting => new PetSightingItemViewModel
            {
                Id = sighting.Id,
                Latitude = sighting.Latitude,
                Longitude = sighting.Longitude,
                Message = sighting.Message,
                FinderContact = sighting.FinderContact,
                CreatedAt = sighting.CreatedAt,
                IsRead = sighting.IsRead
            }).ToListAsync();
        return View(new PetLostMapViewModel
        {
            PetId = pet.Id,
            PetName = pet.Name,
            IsLost = pet.IsLost,
            Sightings = sightings,
            GoogleMapsApiKey = configuration["GoogleMaps:ApiKey"]
        });
    }

    [HttpPost("/Pets/LostMap/{id:int}/MarkRead")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkSightingRead(int id, int sightingId)
    {
        var userId = User.GetUserId();
        if (userId is null) return Challenge();
        var sighting = await dbContext.PetSightings.FirstOrDefaultAsync(item =>
            item.Id == sightingId && item.PetId == id && item.Pet!.UserId == userId.Value);
        if (sighting is null) return NotFound();
        sighting.IsRead = true;
        await dbContext.SaveChangesAsync();
        return RedirectToAction(nameof(LostMap), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetLostStatus(int id, bool isLost, string? lostNote, bool shareContactWhenLost = false)
    {
        var userIdValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var isAdmin = User.IsInRole("admin");
        if (!isAdmin && (!int.TryParse(userIdValue, out var userId) ||
            !await dbContext.Pets.AnyAsync(pet => pet.Id == id && pet.UserId == userId)))
            return Forbid();

        var pet = await dbContext.Pets.FirstOrDefaultAsync(item => item.Id == id);
        if (pet is null) return NotFound();
        if (isLost && (lostNote?.Length ?? 0) > 500)
        {
            TempData["ErrorMessage"] = "Ghi chú thất lạc tối đa 500 ký tự.";
            return RedirectToAction(nameof(Details), new { id });
        }

        pet.IsLost = isLost;
        if (isLost)
        {
            pet.LostSince = DateTime.Now;
            pet.LostNote = string.IsNullOrWhiteSpace(lostNote) ? null : lostNote.Trim();
            pet.ShareContactWhenLost = shareContactWhenLost;
        }
        else
        {
            pet.ShareContactWhenLost = false;
        }
        await dbContext.SaveChangesAsync();
        TempData["SuccessMessage"] = isLost ? "Đã bật chế độ thất lạc." : "Đã đánh dấu thú cưng đã tìm thấy.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [AllowAnonymous]
    [HttpGet("/Pets/Qr")]
    public async Task<IActionResult> Qr(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return NotFound();

        var petExists = await dbContext.Pets
            .AsNoTracking()
            .AnyAsync(pet => pet.QrToken == token);
        if (!petExists) return NotFound();

        var publicBaseUrl = configuration["PublicBaseUrl"];
        string publicUrl;
        if (Uri.TryCreate(publicBaseUrl, UriKind.Absolute, out var baseUri)
            && (baseUri.Scheme == Uri.UriSchemeHttp || baseUri.Scheme == Uri.UriSchemeHttps))
        {
            publicUrl = $"{publicBaseUrl!.TrimEnd('/')}/Pets/PublicInfo?token={Uri.EscapeDataString(token)}";
        }
        else
        {
            publicUrl = Url.Action("PublicInfo", "Pets", new { token }, Request.Scheme)
                ?? throw new InvalidOperationException("Could not generate the public pet information URL.");
        }

        return File(QrCodeGenerator.GeneratePng(publicUrl), "image/png");
    }

    // GET: /Pets/Details/5
    public async Task<IActionResult> Details(int id)
    {
        var pet = await GetAccessiblePetQuery(id).FirstOrDefaultAsync();
        if (pet is null) return NotFound();

        ViewBag.HealthRecords = await dbContext.PetHealthRecords
            .Include(record => record.MedicalPrescriptions)
            .Include(record => record.Veterinarian)
                .ThenInclude(vet => vet!.User)
            .AsNoTracking()
            .Where(record => record.PetId == id)
            .OrderByDescending(record => record.VisitDate)
            .ToListAsync();
        ViewBag.VaccinationRecords = await dbContext.VaccinationRecords
            .Include(record => record.Veterinarian)
                .ThenInclude(vet => vet!.User)
            .AsNoTracking()
            .Where(record => record.PetId == id)
            .OrderByDescending(record => record.AdministeredDate)
            .ToListAsync();
        ViewBag.ActivePetPackages = pet.PetPackages
              .Where(package => package.Status == 1 && package.StartDate <= DateTime.Today && package.EndDate >= DateTime.Today)
            .OrderBy(package => package.EndDate)
            .ThenBy(package => package.Id)
            .ToList();
        var ownedPackageIds = pet.PetPackages.Select(package => package.Id).ToList();
        var snapshotServiceIds = pet.PetPackages
            .SelectMany(package => package.ServicePackage?.ServicePackageServices
                .Select(service => service.ServiceId) ?? [])
            .Distinct()
            .ToList();
        ViewBag.UnavailableEntitlementServiceIds = await dbContext.Services.AsNoTracking()
            .Where(service => snapshotServiceIds.Contains(service.Id) && service.IsUnavailable)
            .Select(service => service.Id).ToListAsync();
        ViewBag.EntitlementResolutions = await dbContext.PetPackageEntitlementResolutions.AsNoTracking()
            .Where(resolution => ownedPackageIds.Contains(resolution.PetPackageId))
            .ToListAsync();

        return View(pet);
    }

    [HttpGet("/Pets/{id:int}/VaccinationHistory")]
    public async Task<IActionResult> VaccinationHistory(int id)
    {
        var pet = await GetAccessiblePetQuery(id).FirstOrDefaultAsync();
        if (pet is null) return NotFound();

        var records = await dbContext.VaccinationRecords
            .Include(record => record.Veterinarian)
                .ThenInclude(vet => vet!.User)
            .AsNoTracking()
            .Where(record => record.PetId == id)
            .OrderByDescending(record => record.AdministeredDate)
            .ToListAsync();

        ViewBag.Pet = pet;
        return View(records);
    }

    [HttpGet("/Pets/{id:int}/Prescriptions")]
    public async Task<IActionResult> Prescriptions(int id)
    {
        var pet = await GetAccessiblePetQuery(id).FirstOrDefaultAsync();
        if (pet is null) return NotFound();

        var prescriptions = await dbContext.MedicalPrescriptions
            .Include(prescription => prescription.PetHealthRecord)
            .AsNoTracking()
            .Where(prescription => prescription.PetHealthRecord != null &&
                prescription.PetHealthRecord.PetId == id)
            .OrderByDescending(prescription => prescription.PetHealthRecord!.VisitDate)
            .ThenBy(prescription => prescription.MedicationName)
            .ToListAsync();

        ViewBag.Pet = pet;
        return View(prescriptions);
    }

    // GET: /Pets/Create
    public IActionResult Create()
    {
        return View(new CreatePetViewModel());
    }

    // POST: /Pets/Create
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(MaximumAvatarRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaximumAvatarRequestBytes)]
    public async Task<IActionResult> Create(CreatePetViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var pet = new Pet
        {
            UserId = model.UserId,
            Name = model.Name,
            Species = model.Species,
            Breed = model.Breed,
            Gender = model.Gender,
            WeightKg = model.WeightKg
        };
        var (success, errorMessage) = await petService.CreatePetAsync(pet, model.AvatarFile);
        if (!success)
        {
            ModelState.AddModelError(string.Empty, errorMessage);
            return View(model);
        }

        TempData["SuccessMessage"] = "Thêm thú cưng thành công!";
        return RedirectToAction("MyPets", "Account");
    }

    // GET: /Pets/Edit/5
    public async Task<IActionResult> Edit(int id)
    {
        var pet = await petService.GetPetByIdAsync(id);
        if (pet is null) return NotFound();

        return View(new EditPetViewModel
        {
            Id = pet.Id,
            UserId = pet.UserId,
            Name = pet.Name,
            Species = pet.Species,
            Breed = pet.Breed,
            Gender = pet.Gender,
            WeightKg = pet.WeightKg,
            CurrentAvatarUrl = GetAvatarUrl(pet),
            GalleryImages = GetGalleryImages(pet)
        });
    }

    // POST: /Pets/Edit/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(MaximumAvatarRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaximumAvatarRequestBytes)]
    public async Task<IActionResult> Edit(int id, EditPetViewModel model)
    {
        if (id != model.Id) return BadRequest();
        if (!ModelState.IsValid)
        {
            var existingPet = await petService.GetPetByIdAsync(id);
            if (existingPet is null) return NotFound();
            model.CurrentAvatarUrl = GetAvatarUrl(existingPet);
            model.GalleryImages = GetGalleryImages(existingPet);
            return View(model);
        }

        var pet = new Pet
        {
            Id = model.Id,
            UserId = model.UserId,
            Name = model.Name,
            Species = model.Species,
            Breed = model.Breed,
            Gender = model.Gender,
            WeightKg = model.WeightKg
        };
        var (success, errorMessage) = await petService.UpdatePetAsync(pet, model.AvatarFile);
        if (!success)
        {
            ModelState.AddModelError(string.Empty, errorMessage);
            var existingPet = await petService.GetPetByIdAsync(id);
            if (existingPet is null) return NotFound();
            model.CurrentAvatarUrl = GetAvatarUrl(existingPet);
            model.GalleryImages = GetGalleryImages(existingPet);
            return View(model);
        }

        TempData["SuccessMessage"] = "Cập nhật thông tin thú cưng thành công!";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetAvatar(int petId, int imageId, string? returnUrl = null)
    {
        var (success, errorMessage) = await petService.SetPetAvatarAsync(petId, imageId);
        if (success)
        {
            TempData["SuccessMessage"] = "Đã cập nhật ảnh đại diện từ thư viện.";
        }
        else
        {
            TempData["ErrorMessage"] = errorMessage;
        }

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return LocalRedirect(returnUrl);
        }

        return RedirectToAction(nameof(Edit), new { id = petId });
    }

    // POST: /Pets/Delete/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var (success, errorMessage) = await petService.DeletePetAsync(id);
        if (!success)
        {
            TempData["ErrorMessage"] = errorMessage;
        }
        else
        {
            TempData["SuccessMessage"] = "Đã xóa thú cưng thành công!";
        }

        return RedirectToAction(nameof(Index));
    }

    private static string? GetAvatarUrl(Pet pet) => pet.PetImages
        .Where(image => image.IsAvatar)
        .OrderByDescending(image => image.Id)
        .Select(image => image.ImageUrl)
        .FirstOrDefault()
        ?? pet.PetImages
            .OrderByDescending(image => image.Id)
            .Select(image => image.ImageUrl)
            .FirstOrDefault();

    private static List<PetGalleryImageViewModel> GetGalleryImages(Pet pet) => pet.PetImages
        .OrderByDescending(image => image.Id)
        .Select(image => new PetGalleryImageViewModel
        {
            Id = image.Id,
            ImageUrl = image.ImageUrl,
            IsAvatar = image.IsAvatar
        })
        .ToList();

    private IQueryable<Pet> GetAccessiblePetQuery(int petId)
    {
        var query = dbContext.Pets
            .Where(pet => pet.Id == petId)
            .Include(pet => pet.PetImages)
            .Include(pet => pet.PetPackages)
                .ThenInclude(package => package.ServicePackage)
                    .ThenInclude(servicePackage => servicePackage!.ServicePackageServices)
                        .ThenInclude(packageService => packageService.Service)
            .AsQueryable();

        if (User.IsInRole("admin"))
        {
            return query;
        }

        var userIdValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(userIdValue, out var userId))
        {
            return query.Where(_ => false);
        }

        return query.Where(pet => pet.UserId == userId || pet.UserId == 0);
    }
}
