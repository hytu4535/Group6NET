namespace PetManagementSystem.Models;

public class PetPackageEntitlementResolution
{
    public int Id { get; set; }
    public int PetPackageId { get; set; }
    public int ServiceId { get; set; }
    public string ResolutionType { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public byte Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public int CreatedByUserId { get; set; }
    public DateTime? ConfirmedAt { get; set; }
    public int? ConfirmedByUserId { get; set; }
    public DateTime? CustomerConsentedAt { get; set; }
    public int? CustomerConsentedByUserId { get; set; }

    public PetPackage? PetPackage { get; set; }
    public Service? Service { get; set; }
}
