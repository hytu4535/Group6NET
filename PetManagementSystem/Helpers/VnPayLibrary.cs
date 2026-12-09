using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace PetManagementSystem.Helpers;

/// <summary>Cấu hình cổng VNPay (mục "VnPay" trong appsettings).</summary>
public class VnPayOptions
{
    public string TmnCode { get; set; } = string.Empty;
    public string HashSecret { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = "https://sandbox.vnpaytest.vn/paymentv2/vpcpay.html";
    public string Version { get; set; } = "2.1.0";
    public string Locale { get; set; } = "vn";
    /// <summary>VNBANK = thẻ ATM nội địa (dùng thẻ test NCB), VNPAYQR = quét QR, INTCARD = thẻ quốc tế. Để trống = cho khách chọn tại VNPay.</summary>
    public string BankCode { get; set; } = "VNBANK";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(TmnCode) && !string.IsNullOrWhiteSpace(HashSecret);
}

/// <summary>Tạo URL thanh toán và kiểm tra chữ ký (HMAC-SHA512) theo tài liệu VNPay 2.1.0.</summary>
public static class VnPayLibrary
{
    public static string BuildSignedUrl(string baseUrl, IDictionary<string, string> data, string secret)
    {
        var query = BuildQuery(data);
        return $"{baseUrl}?{query}&vnp_SecureHash={Sign(query, secret)}";
    }

    public static bool ValidateSignature(IDictionary<string, string> data, string receivedHash, string secret)
    {
        if (string.IsNullOrWhiteSpace(receivedHash))
        {
            return false;
        }

        var expected = Sign(BuildQuery(data), secret);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected),
            Encoding.UTF8.GetBytes(receivedHash.ToLowerInvariant()));
    }

    private static string BuildQuery(IDictionary<string, string> data) =>
        string.Join("&", data
            .Where(kv => !string.IsNullOrEmpty(kv.Value) && kv.Key.StartsWith("vnp_", StringComparison.Ordinal)
                         && kv.Key is not ("vnp_SecureHash" or "vnp_SecureHashType"))
            .OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => $"{WebUtility.UrlEncode(kv.Key)}={WebUtility.UrlEncode(kv.Value)}"));

    private static string Sign(string data, string secret)
    {
        using var hmac = new HMACSHA512(Encoding.UTF8.GetBytes(secret));
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(data))).ToLowerInvariant();
    }
}
