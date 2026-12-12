namespace PetManagementSystem.Models;

public class AppointmentDeposit
{
    public const decimal Rate = 0.30m;
    public const int RoundTo = 1000;
    public const int PaymentWindowMinutes = 30;

    public static decimal Calculate(IEnumerable<decimal> prices) =>
        decimal.Ceiling(prices.Where(price => price > 0).Sum() * Rate / RoundTo) * RoundTo;

    public int Id { get; set; }
    public int AppointmentId { get; set; }
    public decimal Amount { get; set; }
    public string Method { get; set; } = string.Empty;
    public string Status { get; set; } = DepositTransactionStatus.Pending;
    public string Kind { get; set; } = DepositKind.Main;
    public string? TransactionCode { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UrlIssuedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public int? ReceivedBy { get; set; }
    public string? Note { get; set; }
    public string RefundStatus { get; set; } = DepositRefundStatus.None;
    public decimal RefundAmount { get; set; }
    public int? RefundedBy { get; set; }
    public DateTime? RefundedAt { get; set; }
    public string? RefundReference { get; set; }
    public Appointment Appointment { get; set; } = null!;
}

public static class DepositStatus
{
    public const byte NotRequired = 0;
    public const byte Pending = 1;
    public const byte Paid = 2;
    public const byte Refunded = 3;
    public const byte Forfeited = 4;
    public const byte Applied = 5;
    public const byte RefundPending = 6;

    public static string Label(byte status) => status switch
    {
        NotRequired => "Không cần cọc",
        Pending => "Chờ cọc",
        Paid => "Đã cọc",
        Refunded => "Đã hoàn cọc",
        Forfeited => "Mất cọc",
        Applied => "Đã trừ vào thanh toán",
        RefundPending => "Chờ hoàn cọc",
        _ => "Không xác định"
    };
}

public static class DepositTransactionStatus
{
    public const string Pending = "pending";
    public const string Superseded = "superseded";
    public const string Completed = "completed";
    public const string Failed = "failed";
    public const string Refunded = "refunded";
}

public static class DepositKind
{
    public const string Main = "main";
    public const string Excess = "excess";
    public const string Late = "late";
}

public static class DepositRefundStatus
{
    public const string None = "none";
    public const string Pending = "pending";
    public const string Refunded = "refunded";
}
