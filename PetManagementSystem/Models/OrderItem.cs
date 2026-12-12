namespace PetManagementSystem.Models;

public class OrderItem
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int? ProductId { get; set; }
    public int? ServiceId { get; set; }
    public int? ServicePackageId { get; set; }
    public int? PetId { get; set; }
    public string ItemName { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal Price { get; set; }
    public decimal Subtotal { get; set; }
    public string? EntitlementSnapshotJson { get; set; }
    public string? EntitlementVerificationNote { get; set; }
    public DateTime? EntitlementVerifiedAt { get; set; }
    public int? EntitlementVerifiedByUserId { get; set; }

    public Order? Order { get; set; }
    public Product? Product { get; set; }
    public Service? Service { get; set; }
    public ServicePackage? ServicePackage { get; set; }
    public Pet? Pet { get; set; }
    public PetPackage? PetPackage { get; set; }
}
