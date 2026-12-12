namespace PetManagementSystem.Models;

public class CartItem
{
    public int Id { get; set; }
    public int CartId { get; set; }
    public int? ProductId { get; set; }
    public int? ServiceId { get; set; }
    public int? ServicePackageId { get; set; }
    public int? PetId { get; set; }
    public int Quantity { get; set; }
    public decimal Price { get; set; }

    public Cart? Cart { get; set; }
    public Product? Product { get; set; }
    public Service? Service { get; set; }
    public ServicePackage? ServicePackage { get; set; }
    public Pet? Pet { get; set; }
}
