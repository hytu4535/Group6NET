namespace PetManagementSystem.Models;

public class ServiceAvailabilityChange
{
    public int Id { get; set; }
    public int ServiceId { get; set; }
    public bool IsUnavailable { get; set; }
    public string? Reason { get; set; }
    public DateTime ChangedAt { get; set; }
    public int ChangedByUserId { get; set; }

    public Service? Service { get; set; }
    public User? ChangedBy { get; set; }
}
