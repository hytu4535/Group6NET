using PetManagementSystem.Helpers;
using PetManagementSystem.Models;
using PetManagementSystem.Repositories;
using Microsoft.EntityFrameworkCore;
using PetManagementSystem.Data;
using System.Data;

namespace PetManagementSystem.Services;

public class OrderBillingService(
    AppDbContext dbContext,
    IOrderRepository orderRepository,
    IInvoiceRepository invoiceRepository,
    ILogger<OrderBillingService> logger,
    PetPackageRules petPackageRules) : IOrderBillingService
{
    public async Task<bool> EnsurePaidOrderFinalizedAsync(int orderId)
    {
        await using var transaction = dbContext.Database.CurrentTransaction is null
            ? await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable) : null;
        var order = await dbContext.Orders
            .Include(x => x.Items).ThenInclude(x => x.ServicePackage)
            .Include(x => x.Payments)
            .FirstOrDefaultAsync(x => x.Id == orderId);

        if (order is null || order.Status == OrderStatuses.Cancelled || order.TotalAmount <= 0)
        {
            return false;
        }

        var paid = order.Payments
            .Where(payment => payment.Status == PaymentStatuses.Completed)
            .Sum(payment => payment.Amount);
        if (paid < order.TotalAmount)
        {
            return false;
        }

        var comboLines = order.Items.Where(item => item.ServicePackageId.HasValue).ToList();
        if (comboLines.Any(line => line.PetId is null || line.ServicePackage is null))
        {
            logger.LogError("Paid order {OrderId} contains a Combo line without its selected pet or package", order.Id);
            return false;
        }

        if (comboLines.Any(line => (PackageEntitlementSnapshots.Deserialize(line.EntitlementSnapshotJson)?.ValidityDays
            ?? line.ServicePackage!.ValidityDays) <= 0))
        {
            logger.LogError("Paid order {OrderId} contains a Combo without a valid duration", order.Id);
            return false;
        }

        if (comboLines.GroupBy(line => new { line.PetId, line.ServicePackageId }).Any(group => group.Count() > 1))
        {
            logger.LogWarning("Order {OrderId} has duplicate Combo lines for the same pet and package", order.Id);
            return false;
        }

        foreach (var line in comboLines)
        {
            if (await dbContext.PetPackages.AnyAsync(package => package.OrderItemId == line.Id))
                continue;
            var unresolved = await dbContext.PetPackages.AnyAsync(package =>
                package.PetId == line.PetId && package.PackageId == line.ServicePackageId
                && package.OrderItemId == null
                && !dbContext.LegacyPurchaseReviews.Any(review => review.OrderItemId == line.Id
                    && review.PetPackageId == package.Id && !review.SamePurchase));
            if (unresolved)
            {
                var marker = $"[Combo chờ đối chiếu giao dịch #{line.Id}]";
                if (!(order.Note?.Contains(marker, StringComparison.Ordinal) ?? false))
                {
                    var existingNote = order.Note?.Trim();
                    var max = Math.Max(0, 255 - marker.Length - 3);
                    if (existingNote?.Length > max) existingNote = existingNote[..max];
                    order.Note = string.IsNullOrEmpty(existingNote) ? marker : $"{existingNote} | {marker}";
                    await dbContext.SaveChangesAsync();
                }
                if (transaction is not null) await transaction.CommitAsync();
                logger.LogWarning("Order {OrderId} Combo line {OrderItemId} has unresolved legacy purchases", order.Id, line.Id);
                return false;
            }
            if (await petPackageRules.HasActiveSamePackageAsync(line.PetId!.Value, line.ServicePackageId!.Value))
            {
                var marker = $"[Combo chờ xử lý #{line.Id}]";
                if (!(order.Note?.Contains(marker, StringComparison.Ordinal) ?? false))
                {
                    var existingNote = order.Note?.Trim();
                    var max = Math.Max(0, 255 - marker.Length - 3);
                    if (existingNote?.Length > max) existingNote = existingNote[..max];
                    order.Note = string.IsNullOrEmpty(existingNote) ? marker : $"{existingNote} | {marker}";
                    await dbContext.SaveChangesAsync();
                }
                if (transaction is not null) await transaction.CommitAsync();
                logger.LogWarning("Order {OrderId} Combo line {OrderItemId} conflicts with an active package", order.Id, line.Id);
                return false;
            }
        }

        var comboOnly = order.Items.Count > 0 && comboLines.Count == order.Items.Count;
        if (comboOnly)
        {
            // Với đơn chỉ mua Combo, hoàn tất thanh toán cũng hoàn tất giao dịch; không dùng các trạng thái giao hàng.
            order.Status = OrderStatuses.Completed;
        }
        else if (order.Status == OrderStatuses.Pending)
        {
            order.Status = OrderStatuses.Confirmed;
        }

        foreach (var line in comboLines)
        {
            var petId = line.PetId!.Value;
            var snapshot = PackageEntitlementSnapshots.Deserialize(line.EntitlementSnapshotJson);
            var validityDays = snapshot?.ValidityDays ?? line.ServicePackage!.ValidityDays;

            // Mỗi OrderItem Combo tạo đúng một bản ghi; khóa này giúp callback lặp không tạo gói trùng.
            var alreadyActivated = await dbContext.PetPackages.AnyAsync(package => package.OrderItemId == line.Id);
            if (alreadyActivated)
            {
                continue;
            }

            dbContext.PetPackages.Add(new PetPackage
            {
                PetId = petId,
                PackageId = line.ServicePackageId!.Value,
                OrderItemId = line.Id,
                PurchasedAt = DateTime.Now,
                VerifiedPurchaseDate = order.Payments
                    .Where(payment => payment.Status == PaymentStatuses.Completed)
                    .OrderByDescending(payment => payment.PaymentDate)
                    .Select(payment => (DateTime?)payment.PaymentDate.Date)
                    .FirstOrDefault(),
                StartDate = DateTime.Today,
                EndDate = DateTime.Today.AddDays(validityDays),
                TotalUses = snapshot?.TotalUses,
                UsedUses = 0,
                Status = 1,
                EntitlementSnapshotJson = line.EntitlementSnapshotJson,
                EntitlementStatus = (byte)(PackageEntitlementSnapshots.IsComplete(snapshot, line.ServicePackageId.Value, line.Price) ? 1 : 0),
                EntitlementVerifiedAt = PackageEntitlementSnapshots.IsComplete(snapshot, line.ServicePackageId.Value, line.Price) ? DateTime.Now : null
            });
        }

        await dbContext.SaveChangesAsync();
        var invoiced = await EnsureInvoiceAsync(orderId);
        if (transaction is not null) await transaction.CommitAsync();
        if (!invoiced)
            logger.LogError("Paid order {OrderId} has no invoice; invoice creation requires retry", orderId);
        return invoiced;
    }

    public async Task<bool> EnsureInvoiceAsync(int orderId)
    {
        var order = await orderRepository.GetByIdWithDetailsAsync(orderId);
        if (order is null || order.Status == OrderStatuses.Cancelled || order.TotalAmount <= 0)
        {
            return false;
        }

        var paid = order.Payments
            .Where(p => p.Status == PaymentStatuses.Completed)
            .Sum(p => p.Amount);

        if (paid < order.TotalAmount)
        {
            return false;
        }

        if (order.Invoice is not null || await invoiceRepository.ExistsForOrderAsync(orderId))
            return true;

        var created = await invoiceRepository.TryAddAsync(new Invoice
        {
            OrderId = order.Id,
            InvoiceDate = DateTime.Now,
            TotalAmount = order.TotalAmount,
            TaxAmount = InvoiceDefaults.CalculateIncludedTax(order.TotalAmount),
            IssuedBy = null // null = hệ thống tự lập
        });

        if (created)
        {
            logger.LogInformation("Đã tự lập hóa đơn cho đơn hàng {OrderId}", order.Id);
        }

        return created || await invoiceRepository.ExistsForOrderAsync(orderId);
    }
}
