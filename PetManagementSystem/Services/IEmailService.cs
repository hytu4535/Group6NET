namespace PetManagementSystem.Services;

public interface IEmailService
{
    Task SendPasswordResetAsync(string recipientEmail, string resetLink);
    Task SendAppointmentCreatedAsync(int appointmentId);
    Task SendAppointmentStatusChangedAsync(int appointmentId);
    Task SendOrderCreatedAsync(int orderId);
    Task SendOrderStatusChangedAsync(int orderId);
}
