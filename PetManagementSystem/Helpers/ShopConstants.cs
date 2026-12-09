namespace PetManagementSystem.Helpers;

public static class ProductSorts
{
    public const string Newest = "newest";
    public const string PriceAsc = "price_asc";
    public const string PriceDesc = "price_desc";
    public const string Name = "name";

    public static readonly string[] All = [Newest, PriceAsc, PriceDesc, Name];

    public static string Label(string? sort) => sort switch
    {
        PriceAsc => "Giá tăng dần",
        PriceDesc => "Giá giảm dần",
        Name => "Tên A-Z",
        _ => "Mới nhất"
    };
}

/// <summary>Các phương thức thanh toán khách hàng thực sự dùng được khi đặt hàng.</summary>
public static class ClientPaymentMethods
{
    // Khách chọn Tiền mặt (COD) hoặc thanh toán trực tuyến qua VNPay (lưu là "e_wallet").
    // Đơn cũ đã chọn chuyển khoản vẫn hiển thị bình thường.
    public static readonly string[] Supported = [PaymentMethods.Cash, PaymentMethods.EWallet];

    public static string Description(string method) => method switch
    {
        PaymentMethods.Cash => "Thanh toán bằng tiền mặt khi nhận hàng (COD).",
        PaymentMethods.BankTransfer => "Chuyển khoản ngân hàng. Thông tin tài khoản và nội dung chuyển khoản hiển thị sau khi đặt hàng.",
        PaymentMethods.EWallet => "Thanh toán trực tuyến qua VNPay (thẻ ATM nội địa, QR, thẻ quốc tế). Bạn sẽ được chuyển sang cổng VNPay sau khi đặt hàng.",
        _ => string.Empty
    };
}
