namespace PetManagementSystem.Models;

public class PetSighting
{
    public int Id { get; set; }
    public int PetId { get; set; }
    public decimal Latitude { get; set; }
    public decimal Longitude { get; set; }
    public string Message { get; set; } = string.Empty;
    public string? FinderContact { get; set; }
    public DateTime CreatedAt { get; set; }
    public bool IsRead { get; set; }
    public Pet? Pet { get; set; }
}
