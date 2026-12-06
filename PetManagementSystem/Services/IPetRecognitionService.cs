using PetManagementSystem.ViewModels;

namespace PetManagementSystem.Services;

public interface IPetRecognitionService
{
    Task<PetRecognitionResponse> RecognizeAsync(
        IFormFile file,
        CancellationToken cancellationToken);

    Task<PetLiveDetectionResponse> DetectLiveAsync(
        IFormFile file,
        CancellationToken cancellationToken);

    Task<PetRecognitionConfirmationResult> ConfirmAsync(
        int petId,
        int userId,
        double? similarity,
        string? imageKey,
        IFormFile? imageFile,
        CancellationToken cancellationToken);

    Task<PetRecognitionHistoryPageViewModel> GetRecognitionHistoriesAsync(
        PetRecognitionHistoryFilter filter,
        CancellationToken cancellationToken);
}