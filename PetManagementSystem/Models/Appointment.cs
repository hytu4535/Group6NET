using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PetManagementSystem.Models;

public class Appointment
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn thú cưng.")]
    public int PetId { get; set; }

    public int UserId { get; set; }

    public int? VetId { get; set; }

    [NotMapped]
    public int? ServicePackageId { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn ngày hẹn.")]
    public DateTime AppointmentDate { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn giờ hẹn.")]
    public TimeSpan AppointmentTime { get; set; }

    public int DurationMinutes { get; set; } = 60;

    [NotMapped]
    public TimeSpan EndTime => AppointmentTime.Add(TimeSpan.FromMinutes(DurationMinutes));

    public string? Reason { get; set; }

    public byte Status { get; set; } = AppointmentStatus.Pending;

    [NotMapped]
    public string? CancelledBy { get; set; }

    [NotMapped]
    public string? CancelReason { get; set; }

    public Pet? Pet { get; set; }
    public User? User { get; set; }
    public Veterinarian? Veterinarian { get; set; }

    [NotMapped]
    public Veterinarian? Vet { get => Veterinarian; set => Veterinarian = value; }

    public ICollection<AppointmentService> AppointmentServices { get; set; } = new List<AppointmentService>();
}

public static class AppointmentStatus
{
    public const byte Pending = 0;
    public const byte Confirmed = 1;
    public const byte Completed = 2;
    public const byte Cancelled = 3;

    public static bool CanTransition(byte currentStatus, byte newStatus) =>
        currentStatus == Pending && (newStatus == Confirmed || newStatus == Cancelled) ||
        currentStatus == Confirmed && newStatus == Completed;

    public static bool IsAppointmentTimeReached(DateTime appointmentDate, TimeSpan appointmentTime, DateTime now)
    {
        return appointmentDate.Date.Add(appointmentTime) <= now;
    }
}
