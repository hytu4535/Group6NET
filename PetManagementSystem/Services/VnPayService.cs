using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PetManagementSystem.Data;
using PetManagementSystem.Helpers;
using PetManagementSystem.ViewModels.Shop;

namespace PetManagementSystem.Services;

public interface IVnPayService
{
    /// <summary>Tạo URL chuyển sang VNPay cho đơn của khách. Tự tạo/làm mới giao dịch chờ thanh toán.</summary>
    Task<ServiceResult<string>> CreatePaymentUrlAsync(int userId, int orderId, string returnUrl, string ipAddress);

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

    public async Task<ServiceResult<string>> CreatePaymentUrlAsync(int userId, int orderId, string returnUrl, string ipAddress)
    {
        if (!_options.IsConfigured)
        {
            return ServiceResult<string>.Fail("Cổng thanh toán VNPay chưa được cấu hình");
        }

        var order = await db.Orders.Include(o => o.Payments)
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

        var payment = string.IsNullOrEmpty(txnRef)
            ? null
            : await db.Payments.Include(p => p.Order).FirstOrDefaultAsync(p => p.TransactionCode == txnRef && p.PaymentMethod == PaymentMethods.EWallet);
        if (payment is null)
        {
            result.RspCode = "01";
            result.Message = "Không tìm thấy giao dịch";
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

        if (success)
        {
            await db.Orders
                .Where(o => o.Id == payment.OrderId && o.Status == OrderStatuses.Pending)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatuses.Confirmed));
            await billingService.EnsureInvoiceAsync(payment.OrderId);
        }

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
