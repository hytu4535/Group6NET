namespace PetManagementSystem.Models;

public class LegacyPurchaseReview
{
    public int Id { get; set; }
    public int OrderItemId { get; set; }
    public int PetPackageId { get; set; }
    public bool SamePurchase { get; set; }
    public string EvidenceNote { get; set; } = string.Empty;
    public int ReviewedByUserId { get; set; }
    public DateTime ReviewedAt { get; set; }
    public OrderItem? OrderItem { get; set; }
    public PetPackage? PetPackage { get; set; }
}
