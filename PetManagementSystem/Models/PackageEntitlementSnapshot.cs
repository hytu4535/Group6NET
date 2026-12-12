using System.Text.Json;

namespace PetManagementSystem.Models;

public sealed class PackageEntitlementSnapshot
{
    public int Version { get; set; } = 1;
    public int PackageId { get; set; }
    public string PackageName { get; set; } = string.Empty;
    public decimal? PurchasePrice { get; set; }
    public int? ValidityDays { get; set; }
    public int? TotalUses { get; set; }
    public string? UsageType { get; set; }
    public int? DurationMinutes { get; set; }
    public DateTime CapturedAt { get; set; }
    public bool IsReconciledFromEvidence { get; set; }
    public List<PackageEntitlementServiceSnapshot> Services { get; set; } = [];
}

public sealed class PackageEntitlementServiceSnapshot
{
    public int ServiceId { get; set; }
    public string Name { get; set; } = string.Empty;
    public byte ServiceType { get; set; }
    public int DurationMinutes { get; set; }
    public decimal Price { get; set; }
}

public static class PackageEntitlementSnapshots
{
    public const string Unlimited = "Unlimited";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static PackageEntitlementSnapshot Create(
        ServicePackage package,
        IEnumerable<Service> services,
        DateTime capturedAt,
        decimal? purchasePrice = null) =>
        new()
        {
            PackageId = package.Id,
            PackageName = package.Name,
            PurchasePrice = purchasePrice ?? package.Price,
            ValidityDays = package.ValidityDays,
            TotalUses = package.UsageLimit,
            DurationMinutes = package.DurationMinutes,
            CapturedAt = capturedAt,
            Services = services.OrderBy(service => service.Id).Select(service => new PackageEntitlementServiceSnapshot
            {
                ServiceId = service.Id,
                Name = service.Name,
                ServiceType = service.ServiceType,
                DurationMinutes = service.DurationMinutes,
                Price = service.Price
            }).ToList()
        };

    public static PackageEntitlementSnapshot CreateForPurchase(
        ServicePackage package, IEnumerable<Service> services, DateTime capturedAt, decimal purchasePrice)
    {
        var snapshot = Create(package, services, capturedAt, purchasePrice);
        snapshot.UsageType = Unlimited;
        snapshot.TotalUses = null;
        return snapshot;
    }

    public static bool IsUnlimited(PackageEntitlementSnapshot? snapshot) =>
        snapshot?.UsageType == Unlimited && snapshot.TotalUses is null;

    public static bool HasKnownTerms(PetPackage package, PackageEntitlementSnapshot? snapshot) =>
        package.EntitlementStatus == 1 && IsUsable(snapshot, package.PackageId)
        && (IsUnlimited(snapshot) || snapshot!.UsageType is null && snapshot.TotalUses is > 0
            && package.TotalUses == snapshot.TotalUses);

    public static bool HasAvailableUses(PetPackage package, PackageEntitlementSnapshot? snapshot) =>
        HasKnownTerms(package, snapshot)
        && (IsUnlimited(snapshot) || package.UsedUses < package.TotalUses);

    public static string Serialize(PackageEntitlementSnapshot snapshot) =>
        JsonSerializer.Serialize(snapshot, JsonOptions);

    public static bool IsComplete(PackageEntitlementSnapshot? snapshot, int packageId, decimal purchasePrice) =>
        IsUsable(snapshot, packageId)
        && snapshot is { ValidityDays: > 0 }
        && snapshot.PackageId == packageId
        && snapshot.PurchasePrice == purchasePrice
        && (snapshot.TotalUses is null or > 0);

    public static bool IsUsable(PackageEntitlementSnapshot? snapshot, int packageId) =>
        snapshot is { Version: 1, Services.Count: > 0 } && snapshot.PackageId == packageId
        && snapshot.Services.All(service => service.ServiceId > 0 && !string.IsNullOrWhiteSpace(service.Name)
            && service.ServiceType is ServiceTypes.Medical or ServiceTypes.Care && service.DurationMinutes > 0)
        && snapshot.Services.Select(service => service.ServiceId).Distinct().Count() == snapshot.Services.Count;

    public static Service ApplyBenefit(Service service, PackageEntitlementServiceSnapshot benefit) =>
        new()
        {
            Id = service.Id,
            Name = benefit.Name,
            ServiceType = benefit.ServiceType,
            DurationMinutes = benefit.DurationMinutes,
            Price = service.Price,
            Status = service.Status,
            IsUnavailable = service.IsUnavailable
        };

    public static PackageEntitlementSnapshot? Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            var snapshot = JsonSerializer.Deserialize<PackageEntitlementSnapshot>(json, JsonOptions);
            return snapshot?.Services is null ? null : snapshot;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
