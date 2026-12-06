using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PetManagementSystem.Models;
using PetManagementSystem.Repositories;

namespace PetManagementSystem.Services;

public class ClientAiChatService(
    IChatConversationRepository chatConversationRepository) : IClientAiChatService
{
    private const string FallbackReply =
        "Xin lỗi, hiện hệ thống chưa có mục FAQ phù hợp với câu hỏi này nên mình không muốn suy đoán giá, chính sách hoặc thông tin riêng của bạn. Bạn có thể chọn câu hỏi gợi ý bên trên về quản lý hồ sơ thú cưng, dịch vụ/đặt lịch, ảnh nhận diện, kết quả hoặc lịch sử nhận diện. Các chức năng tương ứng nằm trong Tài khoản > Thú cưng của tôi, Dịch vụ và trang Nhận diện/Lịch sử nhận diện nếu tài khoản được cấp quyền. Nếu vẫn cần trợ giúp, hãy vào mục Liên hệ.";

    public Task<PagedResult<ChatConversation>> GetHistoryAsync(int userId, int page, int pageSize)
    {
        return chatConversationRepository.GetByUserIdPagedAsync(userId, page, pageSize);
    }

    public async Task<ServiceResult<string>> SendMessageAsync(int userId, string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return ServiceResult<string>.Fail("Vui lòng nhập nội dung tin nhắn.", "message");
        }

        var question = message.Trim();
        if (question.Length > 2000)
        {
            return ServiceResult<string>.Fail("Tin nhắn không được vượt quá 2.000 ký tự.", "message");
        }

        var reply = GetFaqReply(question) ?? FallbackReply;
        await chatConversationRepository.AddAsync(new ChatConversation
        {
            UserId = userId,
            Title = question[..Math.Min(question.Length, 255)],
            UserRequest = question,
            AiResponse = reply,
            CreatedAt = DateTime.UtcNow
        });

        return ServiceResult<string>.Ok(reply);
    }

    private static string? GetFaqReply(string question)
    {
        var normalized = Normalize(question);
        if (ContainsAny(normalized, "benh", "benh ly", "trieu chung", "dau bung", "bi dau",
                "bo an", "khong an", "non", "tieu chay", "chay mau", "kho tho", "co giat",
                "thuoc", "uong thuoc", "lieu dung", "dieu tri", "so cuu", "chan thuong",
                "bi thuong", "vet thuong", "gay xuong", "gay chan", "dau rang", "dau chan",
                "dau lung", "ngo doc", "an phai", "sot", "ho", "di ung", "viem", "sung",
                "tiem phong", "vaccin", "vaccine", "injury", "injured", "wound", "bleeding",
                "illness", "sick", "symptom", "medicine", "medication", "poison", "poisoned",
                "fever", "veterinary"))
        {
            return "Trợ lý FAQ không thể chẩn đoán, hướng dẫn dùng thuốc hoặc thay thế tư vấn thú y. Nếu thú cưng có dấu hiệu bất thường hay bị chấn thương, hãy liên hệ hoặc đưa bé đến cơ sở thú y gần nhất để được kiểm tra trực tiếp; trường hợp khẩn cấp, hãy đi cấp cứu thú y ngay.";
        }

        if (ContainsAny(normalized, "xin chao", "chao petcare", "hello", "ban la ai", "tro giup"))
        {
            return "Xin chào! Mình là Trợ lý FAQ PetCare. Mình có thể hướng dẫn bạn quản lý hồ sơ thú cưng, sử dụng dịch vụ/đặt lịch, chuẩn bị ảnh nhận diện và tìm các chức năng trong hệ thống.";
        }

        if (ContainsAny(normalized, "lich su nhan dien", "ket qua nhan dien cua toi", "lich su ai"))
        {
            return "Mình không truy cập được lịch sử nhận diện cá nhân. Nếu tài khoản của bạn được cấp quyền, hãy mở mục Lịch sử nhận diện; nếu không thấy mục này, vui lòng liên hệ PetCare để được hỗ trợ.";
        }

        if (ContainsAny(normalized, "match", "maybe", "not recognized", "do tin cay", "do tuong dong",
                "ket qua nhan dien", "y nghia ket qua"))
        {
            return "Kết quả nhận diện là gợi ý so khớp, không phải xác nhận tuyệt đối: MATCH cho biết có ứng viên đạt ngưỡng so khớp; MAYBE cần được kiểm tra thêm; NOT_RECOGNIZED nghĩa là chưa tìm thấy ứng viên đủ tin cậy. Hãy đối chiếu ảnh và thông tin thú cưng trước khi kết luận.";
        }

        if (ContainsAny(normalized, "nhan dien", "chup anh", "anh nhan dien", "tai anh", "upload anh"))
        {
            return "Để ảnh hỗ trợ nhận diện tốt hơn, hãy chụp ảnh rõ nét, đủ sáng, không bị rung hoặc che khuất đặc điểm của thú cưng; tránh bộ lọc làm thay đổi ảnh và tải ảnh gốc nếu có thể. Kết quả vẫn có thể chưa xác định được cá thể nếu ảnh hoặc dữ liệu tham chiếu chưa phù hợp.";
        }

        if (ContainsAny(normalized, "dang ky thu cung", "them thu cung", "ho so thu cung",
                "quan ly thu cung", "thu cung cua toi", "thong tin thu cung", "cap nhat thu cung"))
        {
            return "Bạn có thể mở Tài khoản > Thú cưng của tôi để xem và quản lý hồ sơ thú cưng. Hãy kiểm tra thông tin trước khi lưu; nếu không thấy chức năng cần dùng, vui lòng liên hệ PetCare.";
        }

        if (ContainsAny(normalized, "dat lich", "lich hen", "hen kham", "dat hen"))
        {
            return "Bạn có thể xem các dịch vụ tại mục Dịch vụ và làm theo hướng dẫn đặt lịch trên hệ thống. Lịch hẹn của bạn có thể xem trong mục Tài khoản > Lịch hẹn của tôi. Nếu cần hỗ trợ, hãy vào trang Liên hệ.";
        }

        if (ContainsAny(normalized, "don hang", "tinh trang don", "theo doi don", "lich su mua"))
        {
            return "Bạn có thể xem thông tin đơn hàng trong mục Tài khoản > Đơn hàng của tôi. Mình không truy cập được trạng thái của đơn hàng cụ thể; nếu cần hỗ trợ thêm, vui lòng liên hệ PetCare.";
        }

        if (ContainsAny(normalized, "san pham", "mua hang", "mua do", "thuc an", "do choi"))
        {
            return "Bạn có thể xem sản phẩm và thông tin đang được niêm yết tại mục Sản phẩm trên thanh điều hướng.";
        }

        if (ContainsAny(normalized, "dich vu", "goi dich vu", "spa", "kham"))
        {
            return "Bạn có thể xem các dịch vụ hiện có tại mục Dịch vụ trên thanh điều hướng. Để đặt lịch, hãy chọn dịch vụ và làm theo hướng dẫn trên trang.";
        }

        if (ContainsAny(normalized, "lien he", "so dien thoai", "gio mo cua", "dia chi",
                "nhan vien", "tu van", "chinh sach", "gia ca", "gia tien"))
        {
            return "Mình không có dữ liệu đã xác minh về giá, giờ hoạt động hoặc chính sách cụ thể. Bạn hãy mở mục Liên hệ trên thanh điều hướng để xem kênh hỗ trợ chính thức của PetCare.";
        }

        return null;
    }

    private static bool ContainsAny(string text, params string[] phrases)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return phrases.Any(phrase => phrase.Contains(' ')
            ? text.Contains(phrase, StringComparison.Ordinal)
            : words.Contains(phrase, StringComparer.Ordinal));
    }

    private static string Normalize(string value)
    {
        var decomposed = value.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var withoutDiacritics = new string(decomposed
            .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            .ToArray())
            .Replace('đ', 'd');
        var normalized = Regex.Replace(withoutDiacritics, @"[^a-z0-9\s]", " ")
            .ReplaceLineEndings(" ");
        return Regex.Replace(normalized, @"\s+", " ").Trim();
    }
}
