using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PetManagementSystem.Helpers;
using PetManagementSystem.Services;

namespace PetManagementSystem.Controllers;

public class VnPayController(IVnPayService vnPayService) : Controller
{
    /// <summary>Tạo thanh toán và chuyển khách sang VNPay (dùng khi thanh toán lại từ trang đơn hàng).</summary>
    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Pay(int orderId)
    {
        var userId = User.GetUserId();
        if (userId is null)
        {
            return Challenge();
        }

        var result = await vnPayService.CreatePaymentUrlAsync(userId.Value, orderId, BuildReturnUrl(), GetClientIp());
        if (!result.Success)
        {
            TempData["ErrorMessage"] = result.Error;
            return RedirectToAction("Details", "Order", new { id = orderId });
        }

        return Redirect(result.Data!);
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PayDeposit(int appointmentId)
    {
        var userId = User.GetUserId();
        if (userId is null) return Challenge();
        var result = await vnPayService.CreateDepositPaymentUrlAsync(userId.Value, appointmentId, BuildReturnUrl(), GetClientIp());
        if (!result.Success)
        {
            TempData["ErrorMessage"] = result.Error;
            return RedirectToAction("MyAppointments", "Account");
        }
        return Redirect(result.Data!);
    }

    /// <summary>VNPay đưa trình duyệt khách về đây: cập nhật giao dịch và hiển thị thành công/thất bại.</summary>
    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> Return()
    {
        var model = await vnPayService.ProcessCallbackAsync(ReadQuery());
        return View("Result", model);
    }

    /// <summary>Máy chủ VNPay gọi (IPN) để báo kết quả; phản hồi JSON theo đặc tả VNPay.</summary>
    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> Ipn()
    {
        var model = await vnPayService.ProcessCallbackAsync(ReadQuery());
        return Json(new { RspCode = model.RspCode == "00" ? "00" : model.RspCode, Message = model.Message });
    }

    private Dictionary<string, string> ReadQuery() =>
        Request.Query.Where(q => q.Key.StartsWith("vnp_", StringComparison.Ordinal))
            .ToDictionary(q => q.Key, q => q.Value.ToString());

    private string BuildReturnUrl() => Url.Action(nameof(Return), "VnPay", null, Request.Scheme)!;

    private string GetClientIp()
    {
        var ip = HttpContext.Connection.RemoteIpAddress;
        if (ip is null || System.Net.IPAddress.IsLoopback(ip))
        {
            return "127.0.0.1";
        }

        return ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4().ToString() : ip.ToString();
    }
}
