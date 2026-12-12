using System.Net.Mail;
using System.Collections.Concurrent;

namespace PetManagementSystem.Services;

public sealed class LostPetSightingEmailDispatcher(
    IServiceScopeFactory scopeFactory,
    ILogger<LostPetSightingEmailDispatcher> logger) : ILostPetSightingEmailDispatcher
{
    private static readonly TimeSpan EmailCooldown = TimeSpan.FromMinutes(10);
    private readonly ConcurrentDictionary<int, long> nextEmailAllowedAt = new();

    public void Queue(int petId, string? recipientEmail, string petName, DateTime sightingTime, string message, string? finderContact, string mapUrl)
    {
        if (string.IsNullOrWhiteSpace(recipientEmail) || !MailAddress.TryCreate(recipientEmail, out _)) return;
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var nextAllowed = now + (long)EmailCooldown.TotalMilliseconds;
        while (true)
        {
            if (nextEmailAllowedAt.TryGetValue(petId, out var currentNextAllowed))
            {
                if (currentNextAllowed > now) return;
                if (nextEmailAllowedAt.TryUpdate(petId, nextAllowed, currentNextAllowed)) break;
            }
            else if (nextEmailAllowedAt.TryAdd(petId, nextAllowed))
            {
                break;
            }
        }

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
