using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PetManagementSystem.Data;
using PetManagementSystem.Helpers;
using PetManagementSystem.Models;
using PetManagementSystem.ViewModels.Shop;

namespace PetManagementSystem.Services;

public interface IVnPayService
{
    /// <summary>Tạo URL chuyển sang VNPay cho đơn của khách. Tự tạo/làm mới giao dịch chờ thanh toán.</summary>
    Task<ServiceResult<string>> CreatePaymentUrlAsync(int userId, int orderId, string returnUrl, string ipAddress);
    Task<ServiceResult<string>> CreateDepositPaymentUrlAsync(int userId, int appointmentId, string returnUrl, string ipAddress);

    /// <summary>Xử lý callback (Return hoặc IPN): kiểm tra chữ ký, số tiền, cập nhật giao dịch và đơn hàng (idempotent).</summary>
    Task<VnPayResultViewModel> ProcessCallbackAsync(Dictionary<string, string> query);
}

public class VnPayService(
    AppDbContext db,
    IOptions<VnPayOptions> options,
    IOrderBillingService billingService,
    ILogger<VnPayService> logger) : IVnPayService
{
    private readonly VnPayOptions _options = options.Value;

    public async Task<ServiceResult<string>> CreateDepositPaymentUrlAsync(int userId, int appointmentId, string returnUrl, string ipAddress)
    {
        if (!_options.IsConfigured)
        {
            return ServiceResult<string>.Fail("Cổng thanh toán VNPay chưa được cấu hình.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var appointment = await db.Appointments.Include(a => a.Deposits)
            .FirstOrDefaultAsync(a => a.Id == appointmentId && a.UserId == userId);
        var now = DateTime.Now;
        if (appointment is null)
            return ServiceResult<string>.Fail("Không tìm thấy lịch hẹn.");
        if (appointment.Status != AppointmentStatus.Pending || appointment.DepositStatus != DepositStatus.Pending ||
            appointment.DepositDueAt is null || appointment.DepositDueAt <= now ||
            appointment.AppointmentDate.Date.Add(appointment.AppointmentTime) <= now)
            return ServiceResult<string>.Fail("Lịch hẹn không còn trong thời hạn thanh toán cọc.");

        var deposit = appointment.Deposits.FirstOrDefault(d =>
            d.Method == "vnpay" && d.Status == DepositTransactionStatus.Pending && d.UrlIssuedAt == null);
        if (deposit is null)
        {
            foreach (var old in appointment.Deposits.Where(d => d.Status == DepositTransactionStatus.Pending))
                old.Status = DepositTransactionStatus.Superseded;

            var codeTime = now;
            string code;
            do
            {
                code = $"DEP{appointment.Id}T{codeTime:yyyyMMddHHmmssfff}";
                codeTime = codeTime.AddMilliseconds(1);
            } while (appointment.Deposits.Any(d => d.TransactionCode == code));

            deposit = new AppointmentDeposit
            {
                AppointmentId = appointment.Id,
                Amount = appointment.DepositAmount,
                Method = "vnpay",
                TransactionCode = code,
                CreatedAt = now
            };
            db.AppointmentDeposits.Add(deposit);
        }

        deposit.UrlIssuedAt = now;
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        var vnTime = DateTime.UtcNow.AddHours(7);
        var validFor = appointment.DepositDueAt.Value - DateTime.Now;
        if (validFor <= TimeSpan.Zero)
            return ServiceResult<string>.Fail("Lịch hẹn đã hết thời hạn thanh toán cọc.");
        if (validFor > TimeSpan.FromMinutes(15)) validFor = TimeSpan.FromMinutes(15);
        var data = new Dictionary<string, string>
        {
            ["vnp_Version"] = _options.Version,
            ["vnp_Command"] = "pay",
            ["vnp_TmnCode"] = _options.TmnCode,
            ["vnp_Amount"] = ((long)(deposit.Amount * 100)).ToString(),
            ["vnp_CreateDate"] = vnTime.ToString("yyyyMMddHHmmss"),
            ["vnp_ExpireDate"] = vnTime.Add(validFor).ToString("yyyyMMddHHmmss"),
            ["vnp_CurrCode"] = "VND",
            ["vnp_IpAddr"] = ipAddress,
            ["vnp_Locale"] = _options.Locale,
            ["vnp_OrderInfo"] = $"Coc lich hen {appointment.Id}",
            ["vnp_OrderType"] = "other",
            ["vnp_ReturnUrl"] = returnUrl,
            ["vnp_TxnRef"] = deposit.TransactionCode!
        };
        if (!string.IsNullOrWhiteSpace(_options.BankCode)) data["vnp_BankCode"] = _options.BankCode;
        return ServiceResult<string>.Ok(VnPayLibrary.BuildSignedUrl(_options.BaseUrl, data, _options.HashSecret));
    }

    public async Task<ServiceResult<string>> CreatePaymentUrlAsync(int userId, int orderId, string returnUrl, string ipAddress)
    {
        if (!_options.IsConfigured)
        {
            return ServiceResult<string>.Fail("Cổng thanh toán VNPay chưa được cấu hình");
        }

        var order = await db.Orders.Include(o => o.Payments).Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.UserId == userId);
        if (order is null)
        {
            return ServiceResult<string>.Fail("Không tìm thấy đơn hàng");
        }

        if (order.Status == OrderStatuses.Cancelled)
        {
            return ServiceResult<string>.Fail("Đơn hàng đã hủy, không thể thanh toán");
        }

        var paid = order.Payments.Where(p => p.Status == PaymentStatuses.Completed).Sum(p => p.Amount);
        var remaining = order.TotalAmount - paid;
        if (remaining <= 0)
        {
            return ServiceResult<string>.Fail("Đơn hàng đã được thanh toán đủ");
        }

        // Mỗi lần chuyển sang VNPay dùng một mã giao dịch (vnp_TxnRef) mới để VNPay không từ chối trùng mã.
        var code = $"VNP{order.Id}T{DateTime.Now:yyyyMMddHHmmssfff}";
        var payment = order.Payments.FirstOrDefault(p => p.Status == PaymentStatuses.Pending && p.PaymentMethod == PaymentMethods.EWallet);
        if (payment is null)
        {
            payment = new Models.Payment { OrderId = order.Id, PaymentMethod = PaymentMethods.EWallet };
            db.Payments.Add(payment);
        }

        payment.Amount = remaining;
        payment.Status = PaymentStatuses.Pending;
        payment.PaymentDate = DateTime.Now;
        payment.TransactionCode = code;
        await db.SaveChangesAsync();

        var vnTime = DateTime.UtcNow.AddHours(7);
        var data = new Dictionary<string, string>
        {
            ["vnp_Version"] = _options.Version,
            ["vnp_Command"] = "pay",
            ["vnp_TmnCode"] = _options.TmnCode,
            ["vnp_Amount"] = ((long)(remaining * 100)).ToString(),
            ["vnp_CreateDate"] = vnTime.ToString("yyyyMMddHHmmss"),
            ["vnp_ExpireDate"] = vnTime.AddMinutes(15).ToString("yyyyMMddHHmmss"),
            ["vnp_CurrCode"] = "VND",
            ["vnp_IpAddr"] = ipAddress,
            ["vnp_Locale"] = _options.Locale,
            ["vnp_OrderInfo"] = $"Thanh toan don hang {order.Id}",
            ["vnp_OrderType"] = "other",
            ["vnp_ReturnUrl"] = returnUrl,
            ["vnp_TxnRef"] = code
        };

        if (!string.IsNullOrWhiteSpace(_options.BankCode))
        {
            data["vnp_BankCode"] = _options.BankCode;
        }

        return ServiceResult<string>.Ok(VnPayLibrary.BuildSignedUrl(_options.BaseUrl, data, _options.HashSecret));
    }

    public async Task<VnPayResultViewModel> ProcessCallbackAsync(Dictionary<string, string> query)
    {
        query.TryGetValue("vnp_SecureHash", out var hash);
        var result = new VnPayResultViewModel();

        if (!_options.IsConfigured || !VnPayLibrary.ValidateSignature(query, hash ?? string.Empty, _options.HashSecret))
        {
            result.RspCode = "97";
            result.Message = "Chữ ký không hợp lệ";
            return result;
        }

        var txnRef = query.GetValueOrDefault("vnp_TxnRef");
        var responseCode = query.GetValueOrDefault("vnp_ResponseCode");
        var transactionStatus = query.GetValueOrDefault("vnp_TransactionStatus");
        long.TryParse(query.GetValueOrDefault("vnp_Amount"), out var amountRaw);
        result.TransactionNo = query.GetValueOrDefault("vnp_TransactionNo");
        result.BankCode = query.GetValueOrDefault("vnp_BankCode");
        result.TxnRef = txnRef;
        result.Amount = amountRaw / 100m;
        result.ResponseCode = responseCode;

        if (txnRef?.StartsWith("DEP", StringComparison.Ordinal) == true)
            return await ProcessDepositCallbackAsync();

        var payment = string.IsNullOrEmpty(txnRef)
            ? null
            : await db.Payments.Include(p => p.Order).FirstOrDefaultAsync(p => p.TransactionCode == txnRef && p.PaymentMethod == PaymentMethods.EWallet);
        if (payment is null)
        {
            result.RspCode = "01";
            result.Message = "Không tìm thấy giao dịch";
            return result;
        }

        async Task<VnPayResultViewModel> ProcessDepositCallbackAsync()
        {
            var depositId = await db.AppointmentDeposits.AsNoTracking()
                .Where(d => d.TransactionCode == txnRef && d.Method == "vnpay")
                .Select(d => new { d.Id, d.AppointmentId, d.Amount })
                .FirstOrDefaultAsync();
            if (depositId is null)
            {
                result.RspCode = "01";
                result.Message = "Không tìm thấy giao dịch cọc.";
                return result;
            }

            result.AppointmentId = depositId.AppointmentId;
            if (depositId.Amount != result.Amount)
            {
                result.RspCode = "04";
                result.Message = "Số tiền không khớp.";
                return result;
            }

            var depositSuccess = responseCode == "00" && transactionStatus == "00";
            await using var depositTransaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var appointment = await db.Appointments.AsNoTracking().SingleAsync(a => a.Id == depositId.AppointmentId);
            var deposit = await db.AppointmentDeposits.AsNoTracking().SingleAsync(d => d.Id == depositId.Id);
            if (deposit.Status is DepositTransactionStatus.Completed or DepositTransactionStatus.Refunded ||
                (!depositSuccess && deposit.Status == DepositTransactionStatus.Failed))
            {
                result.Success = deposit.Status is DepositTransactionStatus.Completed or DepositTransactionStatus.Refunded;
                result.RspCode = "02";
                result.Message = result.Success
                    ? deposit.RefundStatus == DepositRefundStatus.Refunded ? "Khoản thanh toán đã được hoàn."
                        : deposit.Kind == DepositKind.Main ? "Đã thanh toán tiền cọc." : "Đã nhận tiền; khoản này cần được hoàn lại."
                    : DescribeFailure(responseCode);
                return result;
            }

            var now = DateTime.Now;
            var isLate = appointment.Status == AppointmentStatus.Cancelled ||
                appointment.Status == AppointmentStatus.Pending && appointment.DepositStatus == DepositStatus.Pending &&
                (appointment.DepositDueAt <= now || appointment.AppointmentDate.Date.Add(appointment.AppointmentTime) <= now);
            var main = false;
            if (depositSuccess && !isLate && deposit.Status == DepositTransactionStatus.Pending)
            {
                main = await db.Appointments
                    .Where(a => a.Id == appointment.Id && a.Status == AppointmentStatus.Pending &&
                        a.DepositStatus == DepositStatus.Pending && a.DepositDueAt > now)
                    .ExecuteUpdateAsync(update => update.SetProperty(a => a.DepositStatus, DepositStatus.Paid)) == 1;
            }

            var allowedStatus = depositSuccess
                ? new[] { DepositTransactionStatus.Pending, DepositTransactionStatus.Superseded, DepositTransactionStatus.Failed }
                : new[] { DepositTransactionStatus.Pending, DepositTransactionStatus.Superseded };
            var depositAffected = await db.AppointmentDeposits.Where(d => d.Id == deposit.Id && allowedStatus.Contains(d.Status))
                .ExecuteUpdateAsync(update => update
                    .SetProperty(d => d.Status, depositSuccess ? DepositTransactionStatus.Completed : DepositTransactionStatus.Failed)
                    .SetProperty(d => d.PaidAt, depositSuccess ? now : (DateTime?)null)
                    .SetProperty(d => d.Kind, d => depositSuccess ? (main ? DepositKind.Main : isLate ? DepositKind.Late : DepositKind.Excess) : d.Kind)
                    .SetProperty(d => d.RefundStatus, d => depositSuccess && !main ? DepositRefundStatus.Pending : d.RefundStatus)
                    .SetProperty(d => d.RefundAmount, d => depositSuccess && !main ? d.Amount : d.RefundAmount)
                    .SetProperty(d => d.Note, d => depositSuccess && !main ? (isLate ? "Nhận muộn, cần hoàn tiền." : "Nhận thừa, cần hoàn tiền.") : d.Note));
            if (depositAffected != 1)
            {
                await depositTransaction.RollbackAsync();
                result.RspCode = "02";
                result.Message = "Giao dịch đã được xử lý.";
                return result;
            }

            await depositTransaction.CommitAsync();
            result.Success = depositSuccess;
            result.RspCode = "00";
            result.Message = depositSuccess
                ? main ? "Đã thanh toán tiền cọc." : "Đã nhận tiền; khoản này cần được hoàn lại."
                : DescribeFailure(responseCode);
            logger.LogInformation("VNPay deposit {TxnRef}, appointment {AppointmentId}: {Success}, main {Main}",
                txnRef, appointment.Id, depositSuccess, main);
            return result;
        }

        result.OrderId = payment.OrderId;

        if (payment.Amount != result.Amount)
        {
            result.RspCode = "04";
            result.Message = "Số tiền không khớp";
            return result;
        }

        var success = responseCode == "00" && transactionStatus == "00";
        result.Success = success;
        result.RspCode = "00";
        result.Message = success ? "Thanh toán thành công" : DescribeFailure(responseCode);

        if (payment.Status != PaymentStatuses.Pending)
        {
            // Đã xử lý trước đó (IPN và Return đến cùng lúc / gọi lại): chỉ trả kết quả theo trạng thái hiện tại.
            result.Success = payment.Status == PaymentStatuses.Completed;
            result.Message = result.Success ? "Thanh toán thành công" : result.Message;
            result.RspCode = "02";
            return result;
        }

        var newStatus = success ? PaymentStatuses.Completed : PaymentStatuses.Failed;

        // Chuyển trạng thái nguyên tử: chỉ một callback giành được giao dịch pending.
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var affected = await db.Payments
            .Where(p => p.Id == payment.Id && p.Status == PaymentStatuses.Pending)
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.Status, newStatus)
                .SetProperty(p => p.PaymentDate, DateTime.Now));
        if (affected == 0)
        {
            result.RspCode = "02";
            return result;
        }

        payment.Status = newStatus;
        payment.PaymentDate = DateTime.Now;
        if (success)
        {
            var finalized = await billingService.EnsurePaidOrderFinalizedAsync(payment.OrderId);
            var paidOrder = await db.Orders.Include(order => order.Items)
                .FirstOrDefaultAsync(order => order.Id == payment.OrderId);
            if (!finalized && paidOrder?.Items.Any(item => item.ServicePackageId.HasValue) == true)
            {
                result.Message = "Tiền đã được nhận, nhưng quyền lợi Combo hoặc hóa đơn đang chờ Admin kiểm tra.";
            }
        }

        await transaction.CommitAsync();

        logger.LogInformation("VNPay {TxnRef} đơn {OrderId}: {Status} (mã {Code})", txnRef, payment.OrderId, newStatus, responseCode);
        return result;
    }

    private static string DescribeFailure(string? code) => code switch
    {
        "24" => "Bạn đã hủy giao dịch",
        "09" => "Thẻ/Tài khoản chưa đăng ký Internet Banking",
        "10" or "11" or "12" or "13" => "Xác thực thất bại hoặc hết hạn thanh toán",
        "51" => "Tài khoản không đủ số dư",
        "65" => "Vượt hạn mức giao dịch trong ngày",
        "75" => "Ngân hàng đang bảo trì",
        _ => "Thanh toán không thành công"
    };
}
