using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PetManagementSystem.Data;
using PetManagementSystem.Helpers;
using PetManagementSystem.Models;
using PetManagementSystem.Services;
using PetManagementSystem.ViewModels;
using System.Security.Claims;

namespace PetManagementSystem.Controllers;

[Authorize]
public class PetsController(
    IPetService petService,
    AppDbContext dbContext,
    IConfiguration configuration) : Controller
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

        var pet = await petService.GetPetByTokenAsync(token);
        if (pet is null) return NotFound();

        return View(pet);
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
