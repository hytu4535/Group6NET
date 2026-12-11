namespace PetManagementSystem.Models;

public static class ServiceTypes
{
    public const byte Medical = 1;
    public const byte Care = 2;

    public static string Label(byte serviceType) => serviceType switch
    {
        Medical => "Khám & điều trị",
        Care => "Chăm sóc",
        _ => "Không xác định"
    };

    public static string Badge(byte serviceType) => serviceType switch
    {
        Medical => "text-bg-primary",
        Care => "text-bg-success",
        _ => "text-bg-secondary"
    };
}
