namespace PetManagementSystem.ViewModels.AI;

public class ChatConversationAdminViewModel
{
    public int Id { get; init; }
    public int UserId { get; init; }
    public string? Username { get; init; }
    public string? Title { get; init; }
    public string UserRequest { get; init; } = string.Empty;
    public string AiResponse { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
}
