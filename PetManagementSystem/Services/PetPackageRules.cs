using Microsoft.EntityFrameworkCore;
using PetManagementSystem.Data;
using PetManagementSystem.Helpers;

namespace PetManagementSystem.Services;

public class PetPackageRules(AppDbContext dbContext)
{
    public async Task<bool> HasActiveSamePackageAsync(
        int petId,
        int servicePackageId,
        int? excludePetPackageId = null)
    {
        var today = DateTime.Today;
        return await dbContext.PetPackages.AnyAsync(package =>
            package.PetId == petId
            && package.PackageId == servicePackageId
            && package.Status == 1
            && package.EndDate >= today
            && (package.TotalUses == null || package.UsedUses < package.TotalUses)
            && (!excludePetPackageId.HasValue || package.Id != excludePetPackageId.Value));
    }

    public async Task<DateTime?> GetActiveSamePackageEndDateAsync(int petId, int servicePackageId)
    {
        var today = DateTime.Today;
        return await dbContext.PetPackages
            .Where(package => package.PetId == petId
                && package.PackageId == servicePackageId
                && package.Status == 1
                && package.EndDate >= today
                && (package.TotalUses == null || package.UsedUses < package.TotalUses))
            .OrderByDescending(package => package.EndDate)
            .Select(package => (DateTime?)package.EndDate)
            .FirstOrDefaultAsync();
    }

    public async Task<bool> HasPendingSamePackageOrderAsync(
        int petId,
        int servicePackageId,
        int? excludeOrderId = null)
    {
        return await dbContext.OrderItems.AnyAsync(item =>
            item.PetId == petId
            && item.ServicePackageId == servicePackageId
            && item.Order != null
            && item.Order.Status != OrderStatuses.Cancelled
            && (!excludeOrderId.HasValue || item.OrderId != excludeOrderId.Value)
            && !dbContext.PetPackages.Any(package => package.OrderItemId == item.Id)
            && item.Order.Payments
                .OrderByDescending(payment => payment.PaymentDate)
                .ThenByDescending(payment => payment.Id)
                .Select(payment => payment.Status)
                .FirstOrDefault() != PaymentStatuses.Failed
            && item.Order.Payments
                .OrderByDescending(payment => payment.PaymentDate)
                .ThenByDescending(payment => payment.Id)
                .Select(payment => payment.Status)
                .FirstOrDefault() != PaymentStatuses.Refunded);
    }

    public async Task<string?> GetSamePackageConflictMessageAsync(int petId, int servicePackageId)
    {
        var endDate = await GetActiveSamePackageEndDateAsync(petId, servicePackageId);
        if (endDate.HasValue)
        {
            return $"Thú cưng này đang có Combo này còn hiệu lực (hết hạn {endDate.Value:dd/MM/yyyy}) hoặc đang có đơn Combo chờ thanh toán.";
        }

        return await HasPendingSamePackageOrderAsync(petId, servicePackageId)
            ? "Thú cưng này đang có đơn Combo chờ thanh toán."
            : null;
    }
}
