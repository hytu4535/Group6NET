using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace PetManagementSystem.ViewModels;

public sealed class ConfirmRecognitionRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "Mã thú cưng không hợp lệ.")]
    public int PetId { get; init; }

    [Range(0d, 1d, ErrorMessage = "Độ tương đồng phải nằm trong khoảng từ 0 đến 1.")]
    [FiniteNumber(ErrorMessage = "Độ tương đồng không hợp lệ.")]
    public double? Similarity { get; init; }

    [MaxLength(40)]
    public string? ImageKey { get; init; }

    [Required(ErrorMessage = "Vui lòng gửi ảnh quét để lưu vào lịch sử.")]
    [RecognitionImageFile]
    public IFormFile? ImageFile { get; init; }
}
