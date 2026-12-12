using System.ComponentModel.DataAnnotations;

namespace PetManagementSystem.Models;

public class PetPackage
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn thú cưng.")]
    [Range(1, int.MaxValue, ErrorMessage = "Vui lòng chọn thú cưng hợp lệ.")]
    public int PetId { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn gói dịch vụ.")]
    [Range(1, int.MaxValue, ErrorMessage = "Vui lòng chọn gói dịch vụ hợp lệ.")]
    public int PackageId { get; set; }

    public DateTime? PurchasedAt { get; set; }
    public DateTime? VerifiedPurchaseDate { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn ngày bắt đầu.")]
    public DateTime StartDate { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn ngày kết thúc.")]
    public DateTime EndDate { get; set; }

    public byte Status { get; set; } = 1;

    /// <summary>Giới hạn lượt được chụp từ gói Combo lúc mua; null là không giới hạn.</summary>
    public int? TotalUses { get; set; }

    public int UsedUses { get; set; }

    /// <summary>Đơn hàng đã tạo bản ghi gói này; null với gói tạo thủ công/lịch sử cũ.</summary>
    public int? OrderItemId { get; set; }

    /// <summary>Null là quyền lợi lịch sử chưa được xác minh; không suy ra từ cấu hình Combo hiện tại.</summary>
    public string? EntitlementSnapshotJson { get; set; }

    /// <summary>0 = legacy/chưa xác minh, 1 = snapshot đã xác minh.</summary>
    public byte EntitlementStatus { get; set; }

    public string? EntitlementVerificationNote { get; set; }
    public DateTime? EntitlementVerifiedAt { get; set; }
    public int? EntitlementVerifiedByUserId { get; set; }

    public Pet? Pet { get; set; }
    public ServicePackage? ServicePackage { get; set; }
    public OrderItem? OrderItem { get; set; }
}
