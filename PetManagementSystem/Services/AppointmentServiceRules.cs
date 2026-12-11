using PetManagementSystem.Models;

namespace PetManagementSystem.Services;

public static class AppointmentServiceRules
{
    public static bool RequiresVet(IEnumerable<Service> services) =>
        services.Any(service => service.ServiceType == ServiceTypes.Medical);
}
