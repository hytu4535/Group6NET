using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PetManagementSystem.Helpers;
using PetManagementSystem.Models;
using PetManagementSystem.Repositories;
using PetManagementSystem.ViewModels.Shop;

namespace PetManagementSystem.Services;

public class CheckoutService(
    IClientCartService cartService,
    IClientCartRepository cartRepository,
    IClientOrderRepository orderRepository,
    IUserRepository userRepository,
    ILogger<CheckoutService> logger,
    IEmailService emailService,
    PetPackageRules petPackageRules) : ICheckoutService
{
    private static readonly Regex PhoneRegex = new(CheckoutInputModel.PhonePattern, RegexOptions.Compiled);
    private static readonly EmailAddressAttribute EmailValidator = new();

    public async Task<CheckoutViewModel> BuildAsync(int userId, CheckoutInputModel? input = null)
    {
        var user = await userRepository.GetByIdAsync(userId);

        // Lần đầu vào trang: tự điền sẵn họ tên, email, số điện thoại, địa chỉ từ hồ sơ cá nhân để khách không phải gõ lại.
        if (input is null)
        {
            var profileAddress = user?.Address.TrimToNull();
            input = new CheckoutInputModel
            {
                FullName = user?.FullName?.Trim() ?? string.Empty,
                Email = user?.Email?.Trim() ?? string.Empty,
                Phone = user?.PhoneNumber ?? string.Empty,
                ShippingAddress = string.Equals(profileAddress, Order.LegacyNonShippingAddress, StringComparison.OrdinalIgnoreCase)
                    ? null : profileAddress
            };
        }

        if (string.IsNullOrEmpty(input.PaymentMethod) || !ClientPaymentMethods.Supported.Contains(input.PaymentMethod))
        {
            input.PaymentMethod = ClientPaymentMethods.Supported[0];
        }

        var cart = await cartService.GetCartAsync(userId);
        var paymentMethods = ClientPaymentMethods.Supported;
        return new CheckoutViewModel
        {
            Cart = cart,
            Input = input,
            SavedAddresses = await BuildSavedAddressesAsync(userId, user?.Address),
            PaymentOptions = paymentMethods.Select(m => new PaymentOptionViewModel
            {
                Value = m,
                Label = m == PaymentMethods.EWallet ? "VNPay" : PaymentMethods.Label(m),
                Description = m == PaymentMethods.Cash && cart.HasNonProductItems
                    ? "Thanh toán tiền mặt tại cửa hàng. Combo chỉ được kích hoạt sau khi nhân viên xác nhận đã thu tiền."
                    : ClientPaymentMethods.Description(m)
            }).ToList()
        };
    }

    /// <summary>Địa chỉ trong hồ sơ (nếu có) + tối đa 4 địa chỉ đã giao gần đây, không trùng nhau.</summary>
    private async Task<List<SavedAddressViewModel>> BuildSavedAddressesAsync(int userId, string? profileAddress)
    {
        var result = new List<SavedAddressViewModel>();

        var profile = profileAddress.TrimToNull();
        if (profile is not null && !string.Equals(profile, Order.LegacyNonShippingAddress, StringComparison.OrdinalIgnoreCase))
        {
            result.Add(new SavedAddressViewModel { Address = profile, Source = "Hồ sơ" });
        }

        foreach (var address in await orderRepository.GetRecentShippingAddressesAsync(userId, 5))
        {
            if (result.Count >= 5)
            {
                break;
            }

            if (!string.Equals(address.Trim(), Order.LegacyNonShippingAddress, StringComparison.OrdinalIgnoreCase)
                && !result.Any(x => string.Equals(x.Address, address, StringComparison.OrdinalIgnoreCase)))
            {
                result.Add(new SavedAddressViewModel { Address = address, Source = "Đã dùng" });
            }
        }

        return result;
    }

    public async Task<ServiceResult<int>> PlaceOrderAsync(int userId, CheckoutInputModel input)
    {
        var fullName = input.FullName.TrimToNull();
        if (fullName is null || fullName.Length > 150)
        {
            return ServiceResult<int>.Fail("Họ tên người nhận là bắt buộc (tối đa 150 ký tự)", nameof(input.FullName));
        }

        var email = input.Email.TrimToNull();
        if (email is null || email.Length > 150 || !EmailValidator.IsValid(email))
        {
            return ServiceResult<int>.Fail("Email không hợp lệ", nameof(input.Email));
        }

        var phone = input.Phone.NormalizePhone();
        if (!PhoneRegex.IsMatch(phone))
        {
            return ServiceResult<int>.Fail(CheckoutInputModel.PhoneError, nameof(input.Phone));
        }

        var address = input.ShippingAddress.TrimToNull();
        var note = input.Note.TrimToNull();
        if (note is not null && note.Length > 255)
        {
            return ServiceResult<int>.Fail("Ghi chú tối đa 255 ký tự", nameof(input.Note));
        }

        var user = await userRepository.GetByIdAsync(userId);
        if (user is null || !string.Equals(user.Status, "active", StringComparison.OrdinalIgnoreCase))
        {
            return ServiceResult<int>.Fail("Tài khoản không tồn tại hoặc đã bị khóa");
        }

        var multipleCombos = false;
        try
        {
            await using var transaction = await orderRepository.BeginTransactionAsync();

            var cart = await cartRepository.GetActiveCartAsync(userId, includeItems: true);
            if (cart is null || cart.Items.Count == 0)
            {
                return ServiceResult<int>.Fail("Giỏ hàng của bạn đang trống");
            }

            // Kiểm tra lại mặt hàng, giá và tồn kho từ database.
            if (!ClientPaymentMethods.Supported.Contains(input.PaymentMethod))
            {
                return ServiceResult<int>.Fail("Vui lòng chọn Tiền mặt tại cửa hàng hoặc VNPay.", nameof(input.PaymentMethod));
            }

            var lines = cart.Items.OrderBy(i => i.Id).ToList();
            if (lines.Any(item => item.ServiceId.HasValue))
            {
                return ServiceResult<int>.Fail("Vui lòng xóa dịch vụ lẻ khỏi giỏ hàng và đặt lịch hẹn.");
            }

            var hasProducts = lines.Any(item => item.ProductId.HasValue);
            if (hasProducts && (address is null || address.Length > 255 ||
                string.Equals(address, Order.LegacyNonShippingAddress, StringComparison.OrdinalIgnoreCase)))
            {
                return ServiceResult<int>.Fail("Vui lòng nhập địa chỉ nhận hàng hợp lệ (tối đa 255 ký tự).", nameof(input.ShippingAddress));
            }

            var comboLines = lines.Where(item => item.ServicePackageId.HasValue).ToList();
            multipleCombos = comboLines.Count > 1;
            if (comboLines
                .GroupBy(item => new { item.PetId, item.ServicePackageId })
                .Any(group => group.Count() > 1))
            {
                return ServiceResult<int>.Fail("Giỏ hàng không thể có hai dòng cùng Combo cho cùng một thú cưng.");
            }

            foreach (var comboLine in comboLines)
            {
                if (!comboLine.PetId.HasValue || !comboLine.ServicePackageId.HasValue)
                {
                    continue;
                }

                var conflictMessage = await petPackageRules.GetSamePackageConflictMessageAsync(
                    comboLine.PetId.Value,
                    comboLine.ServicePackageId.Value);
                if (conflictMessage is not null)
                {
                    return ServiceResult<int>.Fail(conflictMessage);
                }
            }

            foreach (var item in lines)
            {
                if (item.Quantity < 1)
                {
                    return ServiceResult<int>.Fail("Giỏ hàng có số lượng không hợp lệ");
                }

                if (item.ProductId.HasValue && (item.Product is null || item.Product.Status != ProductStatuses.Active))
                {
                    return ServiceResult<int>.Fail($"Sản phẩm \"{item.Product?.ProductName ?? "#" + item.ProductId}\" đã ngừng bán, vui lòng xóa khỏi giỏ hàng");
                }

                if (item.Product is not null && item.Product.StockQuantity < item.Quantity)
                {
                    return ServiceResult<int>.Fail($"Sản phẩm \"{item.Product.ProductName}\" chỉ còn {item.Product.StockQuantity} trong kho");
                }

                if (item.ServicePackageId.HasValue && (item.ServicePackage is null || item.ServicePackage.Status != 1
                    || item.ServicePackage.ServicePackageServices.Count == 0
                    || item.ServicePackage.ServicePackageServices.Any(mapping =>
                        mapping.Service is not { Status: 1, IsUnavailable: false })
                    || item.Pet is null || item.Pet.UserId != userId))
                {
                    return ServiceResult<int>.Fail("Combo không còn khả dụng hoặc thú cưng đã chọn không hợp lệ.");
                }

            }

            var order = new Order
            {
                UserId = userId,
                OrderDate = DateTime.Now,
                ReceiverName = fullName,
                ReceiverEmail = email,
                ShippingAddress = hasProducts ? address! : string.Empty,
                Phone = phone,
                Status = OrderStatuses.Pending,
                Note = note
            };

            foreach (var item in lines)
            {
                var price = item.Product?.SellPrice ?? item.Service?.Price ?? item.ServicePackage?.Price ?? 0m;
                var itemName = item.Product?.ProductName ?? item.Service?.Name ?? item.ServicePackage?.Name ?? "Mặt hàng";
                var orderItem = new OrderItem
                {
                    ProductId = item.ProductId,
                    ServiceId = item.ServiceId,
                    ServicePackageId = item.ServicePackageId,
                    PetId = item.ServicePackageId.HasValue ? item.PetId : null,
                    ItemName = itemName,
                    Quantity = item.ProductId.HasValue ? item.Quantity : 1,
                    Price = price,
                    Subtotal = price * (item.ProductId.HasValue ? item.Quantity : 1)
                };
                if (item.ServicePackage is not null)
                {
                    var snapshot = PackageEntitlementSnapshots.CreateForPurchase(
                        item.ServicePackage,
                        item.ServicePackage.ServicePackageServices
                            .Where(mapping => mapping.Service is not null)
                            .Select(mapping => mapping.Service!),
                        DateTime.Now,
                        price);
                    orderItem.EntitlementSnapshotJson = PackageEntitlementSnapshots.Serialize(snapshot);
                }

                order.Items.Add(orderItem);
            }

            order.TotalAmount = order.Items.Sum(x => x.Subtotal);
            if (order.TotalAmount > CommerceMapping.MaxMoney)
            {
                return ServiceResult<int>.Fail("Tổng giá trị đơn hàng vượt quá giới hạn cho phép");
            }

            // Chốt giỏ nguyên tử: nếu bấm đặt hàng nhiều lần, chỉ yêu cầu đầu tiên giành được giỏ.
            if (!await cartRepository.TryMarkCheckedOutAsync(cart.Id, userId))
            {
                return ServiceResult<int>.Fail("Giỏ hàng đã được đặt hoặc đã thay đổi. Vui lòng kiểm tra lại đơn hàng của bạn");
            }

            // Trừ kho nguyên tử theo từng sản phẩm; thiếu hàng ở bất kỳ dòng nào thì rollback toàn bộ.
            foreach (var item in lines)
            {
                if (item.ProductId.HasValue && !await orderRepository.TryReserveStockAsync(item.ProductId.Value, item.Quantity))
                {
                    return ServiceResult<int>.Fail($"Sản phẩm \"{item.Product!.ProductName}\" không còn đủ hàng để đặt");
                }
            }

            await orderRepository.AddOrderAsync(order);

            await orderRepository.AddPaymentAsync(new Payment
            {
                OrderId = order.Id,
                PaymentMethod = input.PaymentMethod,
                Amount = order.TotalAmount,
                PaymentDate = order.OrderDate,
                Status = PaymentStatuses.Pending,
                TransactionCode = $"PAY-{order.Id}-{DateTime.Now:yyyyMMddHHmmssfff}"
            });

            // Ghi lại đơn giá đã dùng để đặt hàng vào cart_items.price của giỏ vừa chốt.
            foreach (var item in lines)
            {
                item.Price = item.Product?.SellPrice ?? item.Service?.Price ?? item.ServicePackage?.Price ?? 0m;
            }

            if (!await cartRepository.TrySaveAsync())
            {
                return ServiceResult<int>.Fail("Không thể lưu giỏ hàng, vui lòng thử lại.");
            }

            await transaction.CommitAsync();
            await emailService.SendOrderCreatedAsync(order.Id);
            return ServiceResult<int>.Ok(order.Id);
        }
        catch (DbUpdateException ex) when (multipleCombos && ex.InnerException is SqlException sqlException &&
            sqlException.Number is 2601 or 2627 &&
            sqlException.Message.Contains("order_items", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogError(ex, "Không thể lưu nhiều Combo cho user {UserId}; kiểm tra ràng buộc dòng đơn hàng", userId);
            return ServiceResult<int>.Fail("Chưa thể đặt nhiều Combo trong cùng một đơn do cấu hình dữ liệu. Vui lòng liên hệ cửa hàng.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Đặt hàng thất bại cho user {UserId}", userId);
            return ServiceResult<int>.Fail("Không thể đặt hàng lúc này, vui lòng thử lại sau");
        }
    }
}
