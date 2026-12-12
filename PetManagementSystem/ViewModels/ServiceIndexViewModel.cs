using PetManagementSystem.Models;

namespace PetManagementSystem.ViewModels;

public class ServiceIndexViewModel
{
    public List<Service> Services { get; set; } = new();
    public List<ServicePackage> Packages { get; set; } = new();
    public string? Search { get; set; }
    public decimal? MinPrice { get; set; }
    public decimal? MaxPrice { get; set; }
    public int? MinDuration { get; set; }
    public int? MaxDuration { get; set; }
    public bool ServicesTabActive { get; set; }
    public Dictionary<int, Dictionary<int, DateTime>> ActivePackageEndDatesByPet { get; set; } = [];
    public Dictionary<int, HashSet<int>> UnverifiedPackageIdsByPet { get; set; } = [];
}
