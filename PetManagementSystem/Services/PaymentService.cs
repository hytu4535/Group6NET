using Microsoft.EntityFrameworkCore;
using PetManagementSystem.Helpers;
using PetManagementSystem.Data;
using PetManagementSystem.Models;
using PetManagementSystem.Repositories;
using PetManagementSystem.ViewModels.Commerce;
using System.Data;

namespace PetManagementSystem.Services;

public class PaymentService(
    AppDbContext dbContext,
    IPaymentRepository paymentRepository,

    IOrderRepository orderRepository,
    IOrderBillingService billingService) : IPaymentService

{
    public async Task<PaymentListViewModel> GetListAsync(string? search, string? status, string? method, int page)
    {
        var normalizedStatus = CommerceMapping.NormalizeOption(status, PaymentStatuses.All);
        var normalizedMethod = CommerceMapping.NormalizeOption(method, PaymentMethods.All);

        var result = await paymentRepository.SearchAsync(
            search,
            string.IsNullOrEmpty(normalizedStatus) ? null : normalizedStatus,
            string.IsNullOrEmpty(normalizedMethod) ? null : normalizedMethod,
            page,
            Paging.DefaultPageSize);

        return new PaymentListViewModel
        {
            Search = search?.Trim(),
            Status = string.IsNullOrEmpty(normalizedStatus) ? null : normalizedStatus,
            Method = string.IsNullOrEmpty(normalizedMethod) ? null : normalizedMethod,
            Page = result.Page,
            PageSize = result.PageSize,
            TotalCount = result.TotalCount,
            Items = result.Items.Select(x => x.ToRow()).ToList()
        };
    }

    public async Task<PaymentUpsertViewModel> BuildCreateModelAsync(int? orderId = null, PaymentUpsertViewModel? model = null)
    {
        var isNew = model is null;
        model ??= new PaymentUpsertViewModel();

        var orders = await orderRepository.GetOrdersForPaymentAsync();
        model.OrderOptions = orders.Select(x => x.ToOption()).ToList();

        if (isNew && orderId.HasValue)
        {
            var selected = model.OrderOptions.FirstOrDefault(x => x.Id == orderId.Value);
            if (selected is not null)
            {
                model.OrderId = selected.Id;
                model.Amount = Math.Max(0, selected.TotalAmount - selected.PaidAmount);
            }
        }

        return model;
    }

    public async Task<PaymentUpsertViewModel?> GetForEditAsync(int id)
    {
        var payment = await paymentRepository.GetByIdAsync(id);
        if (payment is null)
        {
            return null;
        }

        return new PaymentUpsertViewModel
        {
            Id = payment.Id,
            OrderId = payment.OrderId,
            PaymentMethod = payment.PaymentMethod,
            Amount = payment.Amount,
            PaymentDate = payment.PaymentDate,
            Status = payment.Status,
            TransactionCode = payment.TransactionCode,
            OrderText = $"#{payment.OrderId} - {CommerceFormat.DisplayName(payment.Order?.User)}"
        };
    }

    public async Task<ServiceResult> CreateAsync(PaymentUpsertViewModel model)
    {
        var order = await orderRepository.GetByIdWithDetailsAsync(model.OrderId);
        if (order is null)
        {
            return ServiceResult.Fail("Đơn hàng không tồn tại", nameof(model.OrderId));
        }

        if (order.Status == OrderStatuses.Cancelled)
        {
            return ServiceResult.Fail("Không thể tạo thanh toán cho đơn hàng đã hủy", nameof(model.OrderId));
        }

        if (model.Status == PaymentStatuses.Completed && order.Items.Any(item => item.ServicePackageId.HasValue))
        {
            return ServiceResult.Fail("Đơn có Combo chỉ được xác nhận thanh toán từ giao dịch chờ sẵn có; không tạo giao dịch đã thanh toán thủ công.", nameof(model.Status));
        }

        var alreadyPaid = order.Payments
            .Where(payment => payment.Status == PaymentStatuses.Completed)
            .Sum(payment => payment.Amount);
        if (alreadyPaid >= order.TotalAmount)
        {
            return ServiceResult.Fail("Đơn hàng đã được thanh toán đủ", nameof(model.OrderId));
        }

        if (model.Status == PaymentStatuses.Pending &&
            order.Payments.Any(payment => payment.Status == PaymentStatuses.Pending))
        {
            return ServiceResult.Fail(
                "Đơn hàng đã có giao dịch đang chờ thanh toán",
                nameof(model.OrderId));
        }

        var amount = Math.Round(model.Amount, 2);
        var check = await ValidateAmountAsync(order, amount, model.Status, excludePaymentId: null);
        if (!check.Success)
        {
            return check;
        }

        var code = model.TransactionCode.TrimToNull();
        if (code is null)
        {
            // Cột transaction_code là UNIQUE và SQL Server chỉ cho phép một dòng NULL,
            // nên tự sinh mã khi người dùng không nhập.
            code = GenerateTransactionCode(order.Id);
        }
        else if (await paymentRepository.ExistsTransactionCodeAsync(code))
        {
            return ServiceResult.Fail("Mã giao dịch đã tồn tại", nameof(model.TransactionCode));
        }

        await paymentRepository.AddAsync(new Payment
        {
            OrderId = order.Id,
            PaymentMethod = model.PaymentMethod,
            Amount = amount,
            PaymentDate = model.PaymentDate,
            Status = model.Status,
            TransactionCode = code
        });


        if (model.Status == PaymentStatuses.Completed)
        {
            await billingService.EnsurePaidOrderFinalizedAsync(order.Id);
        }

        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> UpdateAsync(PaymentUpsertViewModel model)
    {
        if (!model.Id.HasValue)
        {
            return ServiceResult.Fail("Không xác định được giao dịch cần cập nhật");
        }

        var payment = await paymentRepository.GetByIdAsync(model.Id.Value);
        if (payment is null)
        {
            return ServiceResult.Fail("Không tìm thấy giao dịch");
        }

        var order = await orderRepository.GetByIdWithDetailsAsync(payment.OrderId);
        if (order is null)
        {
            return ServiceResult.Fail("Đơn hàng của giao dịch không còn tồn tại");
        }


        if (order.Status == OrderStatuses.Cancelled && model.Status == PaymentStatuses.Completed)
        {
            return ServiceResult.Fail("Không thể đánh dấu \"Đã thanh toán\" cho đơn hàng đã hủy", nameof(model.Status));
        }

        var containsCombo = order.Items.Any(item => item.ServicePackageId.HasValue);
        var revokingCombo = containsCombo
            && payment.Status == PaymentStatuses.Completed
            && model.Status == PaymentStatuses.Refunded;
        var comboPackagesToRevoke = new List<PetPackage>();
        var usedUsesInRevokedPackages = 0;
        if (revokingCombo)
        {
            var comboOrderItemIds = order.Items
                .Where(item => item.ServicePackageId.HasValue)
                .Select(item => item.Id)
                .ToList();
            comboPackagesToRevoke = await dbContext.PetPackages
                .Where(package => package.OrderItemId.HasValue
                    && comboOrderItemIds.Contains(package.OrderItemId.Value))
                .ToListAsync();
            var packageIds = comboPackagesToRevoke.Select(package => package.Id).ToList();
            if (packageIds.Count > 0 && await dbContext.AppointmentServices.AnyAsync(appointmentService =>
                    appointmentService.PetPackageId.HasValue
                    && packageIds.Contains(appointmentService.PetPackageId.Value)
                    && (appointmentService.Appointment.Status == AppointmentStatus.Pending
                        || appointmentService.Appointment.Status == AppointmentStatus.Confirmed)))
            {
                return ServiceResult.Fail("Hãy hủy các lịch hẹn dùng Combo này trước.", nameof(model.Status));
            }

            usedUsesInRevokedPackages = comboPackagesToRevoke.Sum(package => package.UsedUses);
            foreach (var package in comboPackagesToRevoke)
            {
                package.Status = 0;
            }
        }

        if (containsCombo && model.Status == PaymentStatuses.Completed
            && (payment.Status != PaymentStatuses.Pending
                || payment.PaymentMethod != PaymentMethods.Cash
                || model.PaymentMethod != PaymentMethods.Cash))
        {
            return ServiceResult.Fail(
                "Combo chỉ được kích hoạt khi nhân viên xác nhận đã thu tiền mặt; thanh toán VNPay phải được xác nhận qua callback VNPay.",
                nameof(model.Status));
        }


        var amount = Math.Round(model.Amount, 2);
        var check = await ValidateAmountAsync(order, amount, model.Status, payment.Id);
        if (!check.Success)
        {
            return check;
        }

        var code = model.TransactionCode.TrimToNull() ?? payment.TransactionCode ?? GenerateTransactionCode(order.Id);
        if (await paymentRepository.ExistsTransactionCodeAsync(code, payment.Id))
        {
            return ServiceResult.Fail("Mã giao dịch đã tồn tại", nameof(model.TransactionCode));
        }

        await using var transaction = model.Status == PaymentStatuses.Completed
            ? await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable)
            : null;

        // Không đổi đơn hàng của một giao dịch.
        payment.PaymentMethod = model.PaymentMethod;
        payment.Amount = amount;
        payment.PaymentDate = containsCombo && model.Status == PaymentStatuses.Completed
            ? DateTime.Now
            : model.PaymentDate;
        payment.Status = model.Status;
        payment.TransactionCode = code;

        await paymentRepository.UpdateAsync(payment);


        if (payment.Status == PaymentStatuses.Completed)
        {
            await billingService.EnsurePaidOrderFinalizedAsync(order.Id);
            await transaction!.CommitAsync();
        }


        return ServiceResult.Ok(revokingCombo && usedUsesInRevokedPackages > 0
            ? $"Đã hoàn tiền; Combo đã có tổng cộng {usedUsesInRevokedPackages} lượt sử dụng và đã được vô hiệu hóa."
            : null);
    }

    public async Task<ServiceResult> DeleteAsync(int id)
    {
        var payment = await paymentRepository.GetByIdAsync(id);
        if (payment is null)
        {
            return ServiceResult.Fail("Không tìm thấy giao dịch");
        }

        if (payment.Status is not (PaymentStatuses.Pending or PaymentStatuses.Failed))
        {
            return ServiceResult.Fail("Chỉ được xóa giao dịch đang chờ hoặc thất bại. Giao dịch đã thanh toán/hoàn tiền cần giữ lại để đối soát.");
        }

        await paymentRepository.DeleteAsync(payment);
        return ServiceResult.Ok();
    }

    /// <summary>Tổng các giao dịch đã thanh toán thành công không được vượt giá trị đơn hàng.</summary>
    private async Task<ServiceResult> ValidateAmountAsync(Order order, decimal amount, string status, int? excludePaymentId)
    {
        if (status != PaymentStatuses.Completed)
        {
            return ServiceResult.Ok();
        }

        var alreadyPaid = await paymentRepository.GetCompletedTotalAsync(order.Id, excludePaymentId);
        if (alreadyPaid + amount > order.TotalAmount)
        {
            var remaining = Math.Max(0, order.TotalAmount - alreadyPaid);
            return ServiceResult.Fail(
                $"Số tiền vượt quá giá trị đơn hàng. Số tiền còn phải thu: {CommerceFormat.Money(remaining)}",
                nameof(PaymentUpsertViewModel.Amount));
        }

        return ServiceResult.Ok();
    }

    private static string GenerateTransactionCode(int orderId) =>
        $"PAY-{orderId}-{DateTime.Now:yyyyMMddHHmmssfff}";
}
