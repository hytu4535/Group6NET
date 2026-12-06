namespace PetManagementSystem.Services;

public interface IPetGalleryAiClient
{
    Task RegisterImageAsync(int petId, string imageKey, CancellationToken cancellationToken = default);

    Task DeleteImageAsync(int petId, string imageKey, CancellationToken cancellationToken = default);

    Task DeletePetAsync(int petId, CancellationToken cancellationToken = default);
}
