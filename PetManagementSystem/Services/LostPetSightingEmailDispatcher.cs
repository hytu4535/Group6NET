using System.Net.Mail;

namespace PetManagementSystem.Services;

public sealed class LostPetSightingEmailDispatcher(
    IServiceScopeFactory scopeFactory,
    ILogger<LostPetSightingEmailDispatcher> logger) : ILostPetSightingEmailDispatcher
{
    public void Queue(int petId, string? recipientEmail, string petName, DateTime sightingTime, string message, string? finderContact, string mapUrl)
    {
        if (string.IsNullOrWhiteSpace(recipientEmail) || !MailAddress.TryCreate(recipientEmail, out _)) return;
        _ = Task.Run(() => SendAsync(petId, recipientEmail, petName, sightingTime, message, finderContact, mapUrl));
    }

    private async Task SendAsync(int petId, string recipientEmail, string petName, DateTime sightingTime, string message, string? finderContact, string mapUrl)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var emailService = scope.ServiceProvider.GetRequiredService<IEmailService>();
            await emailService.SendLostPetSightingAsync(recipientEmail, petName, sightingTime, message, finderContact, mapUrl);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Không gửi được email sighting cho thú cưng {PetId}.", petId);
        }
    }

}
