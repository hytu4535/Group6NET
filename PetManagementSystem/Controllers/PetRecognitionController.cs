using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PetManagementSystem.Data;
using PetManagementSystem.Filters;
using PetManagementSystem.Models;
using PetManagementSystem.Services;
using PetManagementSystem.ViewModels;

namespace PetManagementSystem.Controllers;

[Authorize]
[NotMemberAuthorize]
[Route("PetRecognition")]
public class PetRecognitionController(
    IPetRecognitionService petRecognitionService,
    AppDbContext dbContext,
    RecognitionImageStorage recognitionImageStorage) : Controller
{
    private const double MinimumDisplayedSimilarity = 0.45;
    private const long MaximumUploadRequestBytes =
        RecognitionImageFileAttribute.MaximumFileSizeBytes + 64 * 1024;

    [HttpGet("")]
    [Authorize(Policy = "pet_recognition.view")]
    public IActionResult Index()
    {
        ViewData["Active"] = "PetRecognition";
        return View();
    }

    [HttpGet("LookupByToken")]
    public async Task<ActionResult<ApiResponse<PetRecognitionLookupViewModel>>> LookupByToken(
        [FromQuery] string? token,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return NotFound(ApiResponse<PetRecognitionLookupViewModel>.Fail(
                "Không tìm thấy thú cưng."));
        }

        var normalizedToken = token.Trim();
        var pet = await dbContext.Pets
            .AsNoTracking()
            .Where(pet => pet.QrToken == normalizedToken)
            .Select(pet => new PetRecognitionLookupViewModel(
                pet.Id,
                pet.Name,
                pet.Species,
                pet.Breed,
                pet.User == null
                    ? "Không xác định"
                    : pet.User.FullName ?? pet.User.Username,
                pet.User == null ? null : pet.User.PhoneNumber,
                pet.PetImages
                    .Where(image => image.IsAvatar)
                    .OrderByDescending(image => image.Id)
                    .Select(image => image.ImageUrl)
                    .FirstOrDefault()
                    ?? pet.PetImages
                        .OrderByDescending(image => image.Id)
                        .Select(image => image.ImageUrl)
                        .FirstOrDefault()))
            .FirstOrDefaultAsync(cancellationToken);

        if (pet is null)
        {
            return NotFound(ApiResponse<PetRecognitionLookupViewModel>.Fail(
                "Không tìm thấy thú cưng."));
        }

        return Ok(ApiResponse<PetRecognitionLookupViewModel>.Ok(
            pet,
            "Tra cứu thú cưng thành công."));
    }

    [HttpGet("History")]
    [Authorize(Policy = "pet_recognition.view")]
    public async Task<IActionResult> History(
        [FromQuery] int? petId,
        [FromQuery] DateTime? fromDate,
        [FromQuery] DateTime? toDate,
        CancellationToken cancellationToken,
        [FromQuery] int page = 1)
    {
        if (petId is <= 0)
        {
            ModelState.AddModelError(
                nameof(petId),
                "Mã thú cưng phải lớn hơn 0.");
        }

        if (fromDate.HasValue &&
            toDate.HasValue &&
            fromDate.Value.Date > toDate.Value.Date)
        {
            ModelState.AddModelError(
                nameof(toDate),
                "Ngày kết thúc phải bằng hoặc sau ngày bắt đầu.");
        }

        var filter = new PetRecognitionHistoryFilter
        {
            PetId = petId,
            FromDate = fromDate.HasValue
                ? DateOnly.FromDateTime(fromDate.Value)
                : null,
            ToDate = toDate.HasValue
                ? DateOnly.FromDateTime(toDate.Value)
                : null,
            Page = page,
            PageSize = 10
        };

        ViewData["Active"] = "PetRecognition";
        var model = await petRecognitionService.GetRecognitionHistoriesAsync(
            filter,
            cancellationToken);
        return View("History", model);
    }

    [HttpPost("Recognize")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(MaximumUploadRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaximumUploadRequestBytes)]
    public async Task<IActionResult> Recognize(
        [FromForm] RecognizePetRequest request,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        PetRecognitionResponse aiResult;
        try
        {
            aiResult = await petRecognitionService.RecognizeAsync(
                request.File,
                cancellationToken);
        }
        catch (InvalidDataException exception)
        {
            ModelState.AddModelError(nameof(request.File), exception.Message);
            return ValidationProblem(ModelState);
        }

        var profiles = await GetCandidateProfilesAsync(
            aiResult.Candidates,
            cancellationToken);
        var candidates = MapCandidates(aiResult.Candidates, profiles);

        ViewData["CandidateMode"] = "ai";
        ViewData["RecognitionStatus"] = aiResult.Status;
        ViewData["RecognitionImageKey"] = aiResult.ImageKey;
        return PartialView("_PetCandidateList", candidates);
    }

    [HttpPost("DetectLive")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(MaximumUploadRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaximumUploadRequestBytes)]
    public async Task<IActionResult> DetectLive(
        [FromForm] RecognizePetRequest request,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        PetLiveDetectionResponse aiResult;
        try
        {
            aiResult = await petRecognitionService.DetectLiveAsync(
                request.File,
                cancellationToken);
        }
        catch (InvalidDataException exception)
        {
            ModelState.AddModelError(nameof(request.File), exception.Message);
            return ValidationProblem(ModelState);
        }

        var profiles = await GetCandidateProfilesAsync(
            aiResult.Detections.SelectMany(detection => detection.Candidates),
            cancellationToken);
        var detections = aiResult.Detections
            .Select((detection, index) => new PetLiveDetectionItemViewModel
            {
                Index = index + 1,
                X = detection.BoundingBox.X,
                Y = detection.BoundingBox.Y,
                Width = detection.BoundingBox.Width,
                Height = detection.BoundingBox.Height,
                Confidence = detection.Confidence,
                RecognitionStatus = detection.Status,
                Candidates = MapCandidates(detection.Candidates, profiles)
            })
            .ToList();

        return PartialView(
            "_PetLiveDetectionList",
            new PetLiveDetectionListViewModel
            {
                FrameWidth = aiResult.Width,
                FrameHeight = aiResult.Height,
                Detections = detections
            });
    }

    private async Task<Dictionary<string, PetRecognitionCandidateViewModel>> GetCandidateProfilesAsync(
        IEnumerable<PetRecognitionCandidate> candidates,
        CancellationToken cancellationToken)
    {
        var databasePetIdsByPetId = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var candidate in candidates)
        {
            if (candidate.Similarity < MinimumDisplayedSimilarity)
            {
                continue;
            }

            if (PetIdMappingService.TryGetDatabasePetId(
                    candidate.PetId,
                    out var databasePetId))
            {
                databasePetIdsByPetId[candidate.PetId] = databasePetId;
            }
        }

        var databasePetIds = databasePetIdsByPetId.Values.Distinct().ToArray();
        if (databasePetIds.Length == 0)
        {
            return new Dictionary<string, PetRecognitionCandidateViewModel>(
                StringComparer.OrdinalIgnoreCase);
        }

        var pets = await dbContext.Pets
            .AsNoTracking()
            .Where(pet => databasePetIds.Contains(pet.Id))
            .Select(pet => new PetRecognitionCandidateViewModel
            {
                DatabasePetId = pet.Id,
                PetName = pet.Name,
                Species = pet.Species,
                Breed = pet.Breed,
                OwnerName = pet.User == null
                    ? "Không xác định"
                    : pet.User.FullName ?? "Không xác định",
                OwnerPhone = pet.User == null ? null : pet.User.PhoneNumber,
                OwnerEmail = pet.User == null ? null : pet.User.Email,
                PetImageUrl = pet.PetImages
                    .Where(image => image.IsAvatar)
                    .OrderByDescending(image => image.Id)
                    .Select(image => image.ImageUrl)
                    .FirstOrDefault()
                    ?? pet.PetImages
                        .OrderByDescending(image => image.Id)
                        .Select(image => image.ImageUrl)
                        .FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        var petsById = pets.ToDictionary(pet => pet.DatabasePetId);
        var profiles = new Dictionary<string, PetRecognitionCandidateViewModel>(
            StringComparer.OrdinalIgnoreCase);
        foreach (var (petId, databasePetId) in databasePetIdsByPetId)
        {
            if (petsById.TryGetValue(databasePetId, out var profile))
            {
                profile.PetId = petId;
                profiles[petId] = profile;
            }
        }

        return profiles;
    }

    private static List<PetRecognitionCandidateViewModel> MapCandidates(
        IEnumerable<PetRecognitionCandidate> candidates,
        IReadOnlyDictionary<string, PetRecognitionCandidateViewModel> profiles)
    {
        var result = new List<PetRecognitionCandidateViewModel>();
        foreach (var candidate in candidates)
        {
            if (candidate.Similarity < MinimumDisplayedSimilarity ||
                !profiles.TryGetValue(candidate.PetId, out var profile))
            {
                continue;
            }

            result.Add(new PetRecognitionCandidateViewModel
            {
                PetId = candidate.PetId,
                DatabasePetId = profile.DatabasePetId,
                PetName = profile.PetName,
                Species = profile.Species,
                Breed = profile.Breed,
                OwnerName = profile.OwnerName,
                OwnerPhone = profile.OwnerPhone,
                OwnerEmail = profile.OwnerEmail,
                PetImageUrl = profile.PetImageUrl,
                Similarity = candidate.Similarity
            });
        }

        return result;
    }

    [HttpGet("SearchOwners")]
    public async Task<IActionResult> SearchOwners(
        [FromQuery] string? q,
        CancellationToken cancellationToken)
    {
        q = q?.Trim();
        if (string.IsNullOrWhiteSpace(q) || q.Length < 2)
        {
            ViewData["CandidateMode"] = "manual";
            return PartialView("_PetCandidateList", new List<PetRecognitionCandidateViewModel>());
        }

        var results = await dbContext.Pets
            .AsNoTracking()
            .Where(pet => pet.Name.Contains(q) ||
                (pet.User != null &&
                 ((pet.User.FullName != null && pet.User.FullName.Contains(q)) ||
                  (pet.User.PhoneNumber != null && pet.User.PhoneNumber.Contains(q)) ||
                  (pet.User.Email != null && pet.User.Email.Contains(q)))))
            .OrderBy(pet => pet.Name)
            .Take(20)
            .Select(pet => new PetRecognitionCandidateViewModel
            {
                PetId = $"PET{pet.Id:000}",
                DatabasePetId = pet.Id,
                PetName = pet.Name,
                Species = pet.Species,
                Breed = pet.Breed,
                OwnerName = pet.User == null
                    ? "Không xác định"
                    : pet.User.FullName ?? "Không xác định",
                OwnerPhone = pet.User == null ? null : pet.User.PhoneNumber,
                OwnerEmail = pet.User == null ? null : pet.User.Email,
                PetImageUrl = pet.PetImages
                    .Where(image => image.IsAvatar)
                    .OrderByDescending(image => image.Id)
                    .Select(image => image.ImageUrl)
                    .FirstOrDefault()
                    ?? pet.PetImages
                        .OrderByDescending(image => image.Id)
                        .Select(image => image.ImageUrl)
                        .FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        ViewData["CandidateMode"] = "manual";
        return PartialView("_PetCandidateList", results);
    }

    [HttpPost("Confirm")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(MaximumUploadRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaximumUploadRequestBytes)]
    public async Task<IActionResult> Confirm(
        [FromForm] ConfirmRecognitionRequest request,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var userIdValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(userIdValue, out var userId))
        {
            return Unauthorized(new ProblemDetails
            {
                Title = "Không xác định được tài khoản đăng nhập.",
                Status = StatusCodes.Status401Unauthorized
            });
        }

        PetRecognitionConfirmationResult result;
        try
        {
            result = await petRecognitionService.ConfirmAsync(
                request.PetId,
                userId,
                request.Similarity,
                request.ImageKey,
                request.ImageFile,
                cancellationToken);
        }
        catch (InvalidDataException exception)
        {
            return BadRequest(new ProblemDetails
            {
                Title = exception.Message,
                Status = StatusCodes.Status400BadRequest
            });
        }

        if (result.Status != PetRecognitionConfirmationStatus.Confirmed)
        {
            return result.Status switch
            {
                PetRecognitionConfirmationStatus.ActorNotAuthorized =>
                    StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
                    {
                        Title = result.Message,
                        Status = StatusCodes.Status403Forbidden
                    }),
                PetRecognitionConfirmationStatus.PetNotFound =>
                    NotFound(new ProblemDetails
                    {
                        Title = result.Message,
                        Status = StatusCodes.Status404NotFound
                    }),
                _ => throw new InvalidOperationException("Unknown pet recognition confirmation status.")
            };
        }

        return Ok(new
        {
            message = result.Message,
            historyId = result.HistoryId,
            petId = result.PetId,
            imageUrl = result.ImageUrl
        });
    }

    [HttpGet("RecognitionImages/{fileName}")]
    public IActionResult RecognitionImage(string fileName)
    {
        if (!recognitionImageStorage.TryGetImage(fileName, out var path, out var contentType))
        {
            return NotFound();
        }

        return PhysicalFile(path, contentType);
    }
}