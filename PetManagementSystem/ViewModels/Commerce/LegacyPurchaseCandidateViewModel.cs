namespace PetManagementSystem.ViewModels.Commerce;

public sealed class LegacyPurchaseCandidateViewModel
{
    public int OrderItemId { get; set; }
    public int PetPackageId { get; set; }
    public string PetName { get; set; } = string.Empty;
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
}
