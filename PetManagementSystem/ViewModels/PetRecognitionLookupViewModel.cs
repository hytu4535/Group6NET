namespace PetManagementSystem.ViewModels;

/// <summary>Thông tin thú cưng được tra cứu bằng mã QR.</summary>
public sealed record PetRecognitionLookupViewModel(
    int Id,
    string Name,
    string Species,
    string? Breed,
    string OwnerName,
    string? OwnerPhone,
    string? AvatarUrl);
