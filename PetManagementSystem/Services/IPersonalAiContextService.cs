namespace PetManagementSystem.Services;

public interface IPersonalAiContextService
{
    Task<string> BuildContextAsync(
        int userId,
        string question,
        CancellationToken cancellationToken = default);
}
