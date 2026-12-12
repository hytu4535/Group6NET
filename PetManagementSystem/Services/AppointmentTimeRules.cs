using PetManagementSystem.Models;

namespace PetManagementSystem.Services;

public static class AppointmentTimeRules
{
    public static bool Overlaps(TimeSpan start1, TimeSpan end1, TimeSpan start2, TimeSpan end2) =>
        start1 < end2 && start2 < end1;

    public static bool FitsInShift(TimeSpan start, int durationMinutes)
    {
        if (durationMinutes <= 0) return false;
        var end = start.Add(TimeSpan.FromMinutes(durationMinutes));
        return AppointmentSlotCatalog.Shifts.Any(shift => start >= shift.Start && end <= shift.End);
    }

    public static int TotalDuration(IEnumerable<Service> services) => services.Sum(service => service.DurationMinutes);

    public static bool Overlaps(Appointment first, Appointment second) =>
        Overlaps(first.AppointmentTime, first.EndTime, second.AppointmentTime, second.EndTime);

    public static bool IsHoldingSlot(Appointment appointment, DateTime now) =>
        appointment.Status == AppointmentStatus.Confirmed ||
        appointment.Status == AppointmentStatus.Pending &&
        (appointment.DepositStatus == DepositStatus.Paid ||
         appointment.DepositStatus == DepositStatus.Pending && appointment.DepositDueAt > now);
}
