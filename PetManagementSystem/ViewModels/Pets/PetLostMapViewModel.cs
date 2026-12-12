namespace PetManagementSystem.ViewModels.Pets;

public sealed class PetLostMapViewModel
{
    public int PetId { get; init; }
    public string PetName { get; init; } = string.Empty;
    public bool IsLost { get; init; }
    public IReadOnlyList<PetSightingItemViewModel> Sightings { get; init; } = [];
    public string? GoogleMapsApiKey { get; init; }
}

public sealed class PetSightingItemViewModel
{
    public int Id { get; init; }
    public decimal Latitude { get; init; }
    public decimal Longitude { get; init; }
    public string Message { get; init; } = string.Empty;
    public string? FinderContact { get; init; }
    public DateTime CreatedAt { get; init; }
    public bool IsRead { get; init; }
}
