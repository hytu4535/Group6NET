using PetManagementSystem.Helpers;
using PetManagementSystem.Models;
using PetManagementSystem.Repositories;
using Microsoft.EntityFrameworkCore;
using PetManagementSystem.Data;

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
            var servicePackage = line.ServicePackage!;

            // Mỗi OrderItem Combo tạo đúng một bản ghi; khóa này giúp callback lặp không tạo gói trùng.
            var alreadyActivated = await dbContext.PetPackages.AnyAsync(package => package.OrderItemId == line.Id);
            if (alreadyActivated)
            {
                continue;
            }

            if (await petPackageRules.HasActiveSamePackageAsync(petId, servicePackage.Id))
            {
                var marker = $"[Combo chờ xử lý #{line.Id}]";
                logger.LogWarning(
                    "Paid order {OrderId} Combo line {OrderItemId} conflicts with an active package for pet {PetId}, package {PackageId}",
                    order.Id, line.Id, petId, servicePackage.Id);
                if (!(order.Note?.Contains(marker, StringComparison.Ordinal) ?? false))
                {
                    var detail = $"{marker} Thú cưng {petId} đã có Combo {servicePackage.Id} còn hiệu lực; cần admin xử lý.";
                    var existingNote = order.Note?.Trim();
                    var separator = string.IsNullOrEmpty(existingNote) ? string.Empty : " | ";
                    var maxExistingLength = Math.Max(0, 255 - separator.Length - detail.Length);
                    if (existingNote?.Length > maxExistingLength)
                    {
                        existingNote = existingNote[..maxExistingLength];
                    }

                    order.Note = $"{existingNote}{separator}{detail}";
                }

                continue;
            }

            dbContext.PetPackages.Add(new PetPackage
            {
                PetId = petId,
                PackageId = servicePackage.Id,
                OrderItemId = line.Id,
                PurchasedAt = DateTime.Now,
                StartDate = DateTime.Today,
                EndDate = DateTime.Today.AddDays(servicePackage.ValidityDays),
                TotalUses = servicePackage.UsageLimit,
                UsedUses = 0,
                Status = 1
            });
        }

        await dbContext.SaveChangesAsync();
        await EnsureInvoiceAsync(orderId);
        return true;
    }

    public async Task<bool> EnsureInvoiceAsync(int orderId)
    {
        var order = await orderRepository.GetByIdWithDetailsAsync(orderId);
        if (order is null || order.Status == OrderStatuses.Cancelled || order.Invoice is not null || order.TotalAmount <= 0)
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

        return created;
    }
}
