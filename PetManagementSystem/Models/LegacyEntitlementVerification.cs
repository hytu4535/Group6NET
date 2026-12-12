namespace PetManagementSystem.Models;

public class LegacyEntitlementVerification
{
    public int Id { get; set; }
    public int PetPackageId { get; set; }
    public int? PreviousTotalUses { get; set; }
    public int PreviousUsedUses { get; set; }
    public int? VerifiedTotalUses { get; set; }
    public int VerifiedUsedUses { get; set; }
    public DateTime? VerifiedPurchaseDate { get; set; }
    public string EvidenceNote { get; set; } = string.Empty;
    public int VerifiedByUserId { get; set; }
    public DateTime VerifiedAt { get; set; }
    public PetPackage? PetPackage { get; set; }
}
