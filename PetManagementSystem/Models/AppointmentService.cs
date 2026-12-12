using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PetManagementSystem.Models;

public class AppointmentService
{
    [Range(1, int.MaxValue, ErrorMessage = "Vui lòng chọn lịch hẹn hợp lệ.")]
    public int AppointmentId { get; set; }
    [ForeignKey("AppointmentId")]
    public virtual Appointment Appointment { get; set; } = null!;

    [Range(1, int.MaxValue, ErrorMessage = "Vui lòng chọn dịch vụ hợp lệ.")]
    public int ServiceId { get; set; }
    [ForeignKey("ServiceId")]
    public virtual Service Service { get; set; } = null!;

    /// <summary>Gói thú cưng cụ thể đã cấp quyền lợi cho dịch vụ này (null nếu trả phí riêng).</summary>
    public int? PetPackageId { get; set; }
    public virtual PetPackage? PetPackage { get; set; }

    [Range(typeof(decimal), "0", "999999999999", ErrorMessage = "Giá dịch vụ phải lớn hơn hoặc bằng 0.")]
    public decimal PriceAtBooking { get; set; }
}
