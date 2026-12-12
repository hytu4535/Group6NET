namespace PetManagementSystem.Services;

public interface ILostPetSightingEmailDispatcher
{
    void Queue(int petId, string? recipientEmail, string petName, DateTime sightingTime, string message, string? finderContact, string mapUrl);
}
