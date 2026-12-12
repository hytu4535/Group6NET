namespace PetManagementSystem.ViewModels.Pets;

public sealed class PetPublicInfoViewModel
{
    public string Name { get; init; } = string.Empty;
    public string Species { get; init; } = string.Empty;
    public string? Breed { get; init; }
    public string Gender { get; init; } = string.Empty;
    public decimal? WeightKg { get; init; }
    public bool IsLost { get; init; }
    public DateTime? LostSince { get; init; }
    public string? LostNote { get; init; }
    public string OwnerName { get; init; } = string.Empty;
    public string? PhoneNumber { get; init; }
    public string AvatarUrl { get; init; } = "/images/pet-avatar-default.jpeg";
    public string? GoogleMapsApiKey { get; init; }
}
