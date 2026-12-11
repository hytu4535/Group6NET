namespace PetManagementSystem.Models;

public static class AppointmentKinds
{
    public const int Medical = 1;
    public const int Care = 2;
    public const int Mixed = 3;

    public static string Label(int kind) => kind switch
    {
        Medical => "Khám & điều trị",
        Care => "Chăm sóc",
        Mixed => "Kết hợp",
        _ => "Không xác định"
    };

    public static string Badge(int kind) => kind switch
    {
        Medical => "text-bg-primary",
        Care => "text-bg-success",
        Mixed => "text-bg-info",
        _ => "text-bg-secondary"
    };

    public static int From(IEnumerable<Service> services)
    {
        ArgumentNullException.ThrowIfNull(services);

        var serviceTypes = services.Select(service => service.ServiceType).ToHashSet();
        if (serviceTypes.Contains(ServiceTypes.Medical) && serviceTypes.Contains(ServiceTypes.Care))
        {
            return Mixed;
        }

        return serviceTypes.Count > 0 && serviceTypes.All(serviceType => serviceType == ServiceTypes.Care)
            ? Care
            : Medical;
    }
}

public static class AppointmentKindExtensions
{
    public static int GetKind(this Appointment appointment)
    {
        ArgumentNullException.ThrowIfNull(appointment);

        var services = appointment.AppointmentServices?
            .Where(appointmentService => appointmentService.Service != null)
            .Select(appointmentService => appointmentService.Service!);

        return AppointmentKinds.From(services ?? Enumerable.Empty<Service>());
    }
}
