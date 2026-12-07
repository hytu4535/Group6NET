namespace PetManagementSystem.Services;

public interface IChatCompletionService
{
    Task<string> CompleteAsync(
        string systemPrompt,
        string context,
        IReadOnlyList<(string Role, string Content)> history,
        string question,
        CancellationToken cancellationToken = default);
}
