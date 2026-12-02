using QRCoder;

namespace PetManagementSystem.Helpers;

public static class QrCodeGenerator
{
    public static byte[] GeneratePng(string url)
    {
        using var qrGenerator = new QRCodeGenerator();
        using var qrCodeData = qrGenerator.CreateQrCode(url, QRCodeGenerator.ECCLevel.Q);
        var qrCode = new PngByteQRCode(qrCodeData);
        return qrCode.GetGraphic(20);
    }
}
