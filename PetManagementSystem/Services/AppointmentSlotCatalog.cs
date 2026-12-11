namespace PetManagementSystem.Services;

public sealed record AppointmentSlot(TimeSpan Start, TimeSpan End, string Label);

public static class AppointmentSlotCatalog
{
    public const int CareSlotCapacity = 3;

    public static IReadOnlyList<(TimeSpan Start, TimeSpan End)> Shifts { get; } = new[]
    {
        (new TimeSpan(8, 0, 0), new TimeSpan(11, 0, 0)),
        (new TimeSpan(14, 0, 0), new TimeSpan(17, 0, 0))
    };

    public static IReadOnlyList<AppointmentSlot> All { get; } = Shifts
        .SelectMany(shift => Enumerable.Range((int)shift.Start.TotalHours, (int)(shift.End - shift.Start).TotalHours))
        .Select(hour =>
        {
            var start = TimeSpan.FromHours(hour);
            var end = start.Add(TimeSpan.FromHours(1));
            return new AppointmentSlot(start, end, $"{start:hh\\:mm} - {end:hh\\:mm}");
        })
        .ToArray();

    public static bool IsValid(TimeSpan time) => All.Any(slot => slot.Start == time);

    public static string GetLabel(TimeSpan time) =>
        All.FirstOrDefault(slot => slot.Start == time)?.Label ?? time.ToString(@"hh\:mm");
}
