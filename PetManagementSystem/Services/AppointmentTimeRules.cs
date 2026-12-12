using PetManagementSystem.Models;

namespace PetManagementSystem.Services;

public static class AppointmentTimeRules
{
    public static bool Overlaps(TimeSpan start1, TimeSpan end1, TimeSpan start2, TimeSpan end2) =>
        start1 < end2 && start2 < end1;

    public static bool FitsWorkingHours(TimeSpan start, int durationMinutes)
    {
        if (durationMinutes <= 0) return false;
        var end = start.Add(TimeSpan.FromMinutes(durationMinutes));
        return AppointmentSlotCatalog.WorkingHours.Any(period => start >= period.Start && end <= period.End);
    }

    public static string? WorkingHoursError(TimeSpan start, int durationMinutes)
    {
        if (FitsWorkingHours(start, durationMinutes)) return null;
        if (durationMinutes <= 0) return "Thời lượng dịch vụ không hợp lệ";
        var periods = AppointmentSlotCatalog.WorkingHours;
        if (start >= periods[0].Start && start < periods[0].End)
            return "Vướng giờ nghỉ trưa";
        if (start >= periods[1].Start && start < periods[1].End)
            return "Vượt giờ đóng cửa";
        return "Ngoài giờ làm việc";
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
