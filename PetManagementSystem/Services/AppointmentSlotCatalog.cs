namespace PetManagementSystem.Services;

public sealed record AppointmentSlot(TimeSpan Start, TimeSpan End, string Label);

public static class AppointmentSlotCatalog
{
    public static IReadOnlyList<AppointmentSlot> All { get; } =
    [
        new(new TimeSpan(8, 0, 0), new TimeSpan(9, 0, 0), "08:00 - 09:00"),
        new(new TimeSpan(9, 0, 0), new TimeSpan(10, 0, 0), "09:00 - 10:00"),
        new(new TimeSpan(10, 0, 0), new TimeSpan(11, 0, 0), "10:00 - 11:00"),
        new(new TimeSpan(14, 0, 0), new TimeSpan(15, 0, 0), "14:00 - 15:00"),
        new(new TimeSpan(15, 0, 0), new TimeSpan(16, 0, 0), "15:00 - 16:00"),
        new(new TimeSpan(16, 0, 0), new TimeSpan(17, 0, 0), "16:00 - 17:00")
    ];

    public static bool IsValid(TimeSpan time) => All.Any(slot => slot.Start == time);

    public static string GetLabel(TimeSpan time) =>
        All.FirstOrDefault(slot => slot.Start == time)?.Label ?? time.ToString(@"hh\:mm");
}
