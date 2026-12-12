using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Options;
using PetManagementSystem.Data;
using PetManagementSystem.Models;
using PetManagementSystem.Helpers;
using Microsoft.EntityFrameworkCore;

namespace PetManagementSystem.Services;

public sealed class SmtpEmailService(
    IOptions<EmailOptions> options,
    AppDbContext dbContext,
    ILogger<SmtpEmailService> logger) : IEmailService
{
    private readonly EmailOptions options = options.Value;

    public Task SendPasswordResetAsync(string recipientEmail, string resetLink) =>
        SendAsync(recipientEmail, "Đặt lại mật khẩu", $"<p>Bạn vừa yêu cầu đặt lại mật khẩu.</p><p>Liên kết có hiệu lực trong 1 giờ:</p><p><a href=\"{WebUtility.HtmlEncode(resetLink)}\">Đặt lại mật khẩu</a></p><p>Nếu bạn không yêu cầu, hãy bỏ qua email này.</p>");

    public async Task SendAppointmentCreatedAsync(int appointmentId)
    {
        var appointment = await dbContext.Appointments.AsNoTracking().Include(a => a.User).Include(a => a.Pet).FirstOrDefaultAsync(a => a.Id == appointmentId);
        if (appointment?.User?.Email is { Length: > 0 } email)
        {
            await SendAsync(email, "Xác nhận đặt lịch hẹn", $"<p>Lịch hẹn cho thú cưng <b>{Html(appointment.Pet?.Name)}</b> đã được tiếp nhận.</p><p>Ngày: {appointment.AppointmentDate:dd/MM/yyyy}, giờ: {appointment.AppointmentTime.ToString(@"hh\:mm")}. Trạng thái: <b>{AppointmentStatusLabel(appointment.Status)}</b>.</p>");
        }
    }

    public async Task SendAppointmentStatusChangedAsync(int appointmentId)
    {
        var appointment = await dbContext.Appointments.AsNoTracking().Include(a => a.User).Include(a => a.Pet).FirstOrDefaultAsync(a => a.Id == appointmentId);
        if (appointment?.User?.Email is { Length: > 0 } email)
        {
            await SendAsync(email, "Cập nhật trạng thái lịch hẹn", $"<p>Lịch hẹn cho thú cưng <b>{Html(appointment.Pet?.Name)}</b> đã cập nhật.</p><p>Ngày: {appointment.AppointmentDate:dd/MM/yyyy}, giờ: {appointment.AppointmentTime.ToString(@"hh\:mm")}. Trạng thái mới: <b>{AppointmentStatusLabel(appointment.Status)}</b>.</p>");
        }
    }

    public async Task SendLostPetSightingAsync(string recipientEmail, string petName, DateTime sightingTime, string message, string? finderContact, string mapUrl)
    {
        if (!MailAddress.TryCreate(recipientEmail, out _))
        {
            logger.LogWarning("Bỏ qua email báo thú cưng thất lạc vì địa chỉ nhận không hợp lệ.");
            return;
        }

        var safePetName = (petName ?? string.Empty).Replace("\r", string.Empty).Replace("\n", string.Empty);
        var contactHtml = string.IsNullOrWhiteSpace(finderContact)
            ? string.Empty
            : $"<p>Liên hệ người nhặt: {Html(finderContact)}</p>";
        var body = $"<p>Có người đã báo nhìn thấy thú cưng <b>{Html(petName)}</b>.</p>" +
            $"<p>Thời gian: {sightingTime:dd/MM/yyyy HH:mm}</p>" +
            $"<p>Lời nhắn: {Html(message)}</p>{contactHtml}" +
            $"<p><a href=\"{Html(mapUrl)}\">Xem bản đồ và chi tiết báo cáo</a></p>";
        await SendAsync(recipientEmail, $"Có người báo đã thấy {safePetName}", body);
    }

    public async Task SendOrderCreatedAsync(int orderId) => await SendOrderAsync(orderId, "Xác nhận đặt hàng", "Đơn hàng của bạn đã được tiếp nhận.");

    public async Task SendOrderStatusChangedAsync(int orderId) => await SendOrderAsync(orderId, "Cập nhật trạng thái đơn hàng", "Trạng thái đơn hàng của bạn đã được cập nhật.");

    private async Task SendOrderAsync(int orderId, string subject, string message)
    {
        var order = await dbContext.Orders.AsNoTracking().Include(o => o.User).FirstOrDefaultAsync(o => o.Id == orderId);
        var email = order?.ReceiverEmail ?? order?.User?.Email;
        if (order is not null && !string.IsNullOrWhiteSpace(email))
        {
            await SendAsync(email, subject, $"<p>{message}</p><p>Mã đơn hàng: <b>#{order.Id}</b></p><p>Ngày đặt: {order.OrderDate:dd/MM/yyyy HH:mm}. Trạng thái: <b>{Html(OrderStatusLabel(order.Status))}</b>.</p><p>Tổng tiền: <b>{order.TotalAmount:N0} đ</b>.</p>");
        }
    }

    private async Task SendAsync(string recipientEmail, string subject, string htmlBody)
    {
        if (string.IsNullOrWhiteSpace(options.UserName) || string.IsNullOrWhiteSpace(options.Password))
        {
            logger.LogWarning("Email chưa được cấu hình; bỏ qua gửi email đến {RecipientEmail}", recipientEmail);
            return;
        }

        try
        {
            using var client = new SmtpClient(options.Host, options.Port)
            {
                EnableSsl = options.EnableSsl,
                Credentials = new NetworkCredential(options.UserName, options.Password)
            };
            using var message = new MailMessage
            {
                From = new MailAddress(options.UserName, options.FromName),
                Subject = subject,
                Body = htmlBody,
                IsBodyHtml = true
            };
            message.To.Add(new MailAddress(recipientEmail));
            await client.SendMailAsync(message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Không thể gửi email {Subject} đến {RecipientEmail}", subject, recipientEmail);
        }
    }

    private static string Html(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
    private static string AppointmentStatusLabel(byte status) => status switch
    {
        AppointmentStatus.Pending => "Chờ xác nhận",
        AppointmentStatus.Confirmed => "Đã xác nhận",
        AppointmentStatus.Completed => "Đã hoàn thành",
        AppointmentStatus.Cancelled => "Đã hủy",
        _ => "Không xác định"
    };
    private static string OrderStatusLabel(string status) => status switch
    {
        OrderStatuses.Pending => "Chờ xác nhận",
        OrderStatuses.Confirmed => "Đã xác nhận",
        OrderStatuses.Shipping => "Đang giao hàng",
        OrderStatuses.Completed => "Đã hoàn thành",
        OrderStatuses.Cancelled => "Đã hủy",
        _ => status
    };
}
