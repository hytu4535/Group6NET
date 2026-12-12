using PetManagementSystem.Helpers;
using PetManagementSystem.Models;
using PetManagementSystem.Repositories;
using PetManagementSystem.ViewModels.Shop;
using PetManagementSystem.Data;
using Microsoft.EntityFrameworkCore;

namespace PetManagementSystem.Services;

public class ClientCartService(
    IClientCartRepository cartRepository,
    AppDbContext dbContext,
    PetPackageRules petPackageRules) : IClientCartService
{
    private const string SaveFailedMessage = "Không thể cập nhật giỏ hàng lúc này, vui lòng thử lại.";

    public async Task<CartViewModel> GetCartAsync(int userId)
    {
        var cart = await cartRepository.GetActiveCartAsync(userId, includeItems: true);
        return ToViewModel(cart);
    }

    public async Task<ServiceResult<CartChangeResult>> AddItemAsync(int userId, int productId, int quantity)
    {
        if (quantity < 1)
        {
            return ServiceResult<CartChangeResult>.Fail("Số lượng phải lớn hơn 0");
        }

        var product = await cartRepository.GetProductAsync(productId);
        if (product is null || product.Status != ProductStatuses.Active)
        {
            return ServiceResult<CartChangeResult>.Fail("Sản phẩm không tồn tại hoặc đã ngừng bán");
        }

        if (product.StockQuantity <= 0)
        {
            return ServiceResult<CartChangeResult>.Fail($"Sản phẩm \"{product.ProductName}\" đã hết hàng");
        }

        var cart = await cartRepository.GetActiveCartAsync(userId, includeItems: true)
                   ?? await cartRepository.CreateActiveCartAsync(userId);

        var existing = cart.Items.FirstOrDefault(i => i.ProductId == productId);
        var newQuantity = (existing?.Quantity ?? 0) + quantity;
        if (newQuantity > product.StockQuantity)
        {
            var inCart = existing?.Quantity ?? 0;
            var message = inCart > 0
                ? $"Sản phẩm \"{product.ProductName}\" chỉ còn {product.StockQuantity} trong kho (bạn đã có {inCart} trong giỏ)"
                : $"Sản phẩm \"{product.ProductName}\" chỉ còn {product.StockQuantity} trong kho";
            return ServiceResult<CartChangeResult>.Fail(message, nameof(AddToCartRequest.Quantity));
        }

        if (existing is null)
        {
            existing = new CartItem
            {
                CartId = cart.Id,
                ProductId = product.Id,
                Quantity = newQuantity,
                Price = product.SellPrice
            };
            cartRepository.AddItem(existing);
        }
        else
        {
            existing.Quantity = newQuantity;
            existing.Price = product.SellPrice;
        }

        cart.UpdatedAt = DateTime.Now;
        if (!await cartRepository.TrySaveAsync())
        {
            return ServiceResult<CartChangeResult>.Fail(SaveFailedMessage);
        }

        return await SummarizeAsync(userId, existing.Id, product.SellPrice);
    }

    public async Task<ServiceResult<CartChangeResult>> AddCatalogItemAsync(int userId, string kind, int itemId, int? petId = null)
    {
        var item = new CartItem { Quantity = 1 };
        decimal price;
        if (string.Equals(kind, "service", StringComparison.OrdinalIgnoreCase))
        {
            return ServiceResult<CartChangeResult>.Fail("Dịch vụ lẻ được thanh toán khi đặt lịch hẹn, vui lòng chọn Đặt lịch.");
        }
        else if (string.Equals(kind, "package", StringComparison.OrdinalIgnoreCase))
        {
            if (petId is null || !await dbContext.Pets.AnyAsync(x => x.Id == petId && x.UserId == userId))
                return ServiceResult<CartChangeResult>.Fail("Vui lòng chọn thú cưng thuộc tài khoản của bạn.");
            var package = await dbContext.ServicePackages
                .Include(x => x.ServicePackageServices).ThenInclude(mapping => mapping.Service)
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == itemId && x.Status == 1);
            if (package is null || !HasAvailableServices(package))
                return ServiceResult<CartChangeResult>.Fail("Combo không còn khả dụng do có dịch vụ thành phần đã ngừng bán hoặc không thể cung cấp.");
            var conflictMessage = await petPackageRules.GetSamePackageConflictMessageAsync(petId.Value, package.Id);
            if (conflictMessage is not null) return ServiceResult<CartChangeResult>.Fail(conflictMessage);
            item.ServicePackageId = package.Id;
            item.PetId = petId;
            item.Price = price = package.Price;
        }
        else return ServiceResult<CartChangeResult>.Fail("Loại dịch vụ không hợp lệ.");

        var cart = await cartRepository.GetActiveCartAsync(userId, includeItems: true);
        var duplicate = cart?.Items.FirstOrDefault(x => x.ServiceId == item.ServiceId &&
            x.ServicePackageId == item.ServicePackageId && x.PetId == item.PetId);
        if (duplicate is not null) return ServiceResult<CartChangeResult>.Fail("Mặt hàng này đã có trong giỏ.");

        cart ??= await cartRepository.CreateActiveCartAsync(userId);
        item.CartId = cart.Id;

        cartRepository.AddItem(item);
        cart.UpdatedAt = DateTime.Now;
        if (!await cartRepository.TrySaveAsync()) return ServiceResult<CartChangeResult>.Fail(SaveFailedMessage);
        return await SummarizeAsync(userId, item.Id, price);
    }

    public async Task<ServiceResult<CartChangeResult>> UpdateQuantityAsync(int userId, int itemId, int quantity)
    {
        if (quantity < 1)
        {
            return ServiceResult<CartChangeResult>.Fail("Số lượng phải lớn hơn 0", nameof(UpdateCartItemRequest.Quantity));
        }

        var item = await cartRepository.GetActiveItemAsync(userId, itemId);
        if (item is null)
        {
            return ServiceResult<CartChangeResult>.Fail("Không tìm thấy sản phẩm trong giỏ hàng");
        }

        var product = item.Product;
        if (item.ProductId is null)
        {
            if (quantity != 1) return ServiceResult<CartChangeResult>.Fail("Dịch vụ và gói Combo chỉ có số lượng 1.");
            return ServiceResult<CartChangeResult>.Fail("Không hỗ trợ cập nhật số lượng cho mặt hàng dịch vụ.");
        }
        if (product is null || product.Status != ProductStatuses.Active)
        {
            return ServiceResult<CartChangeResult>.Fail("Sản phẩm đã ngừng bán, vui lòng xóa khỏi giỏ hàng");
        }

        if (quantity > product.StockQuantity)
        {
            return ServiceResult<CartChangeResult>.Fail(
                $"Sản phẩm \"{product.ProductName}\" chỉ còn {product.StockQuantity} trong kho",
                nameof(UpdateCartItemRequest.Quantity));
        }

        item.Quantity = quantity;
        item.Price = product.SellPrice;
        item.Cart!.UpdatedAt = DateTime.Now;

        if (!await cartRepository.TrySaveAsync())
        {
            return ServiceResult<CartChangeResult>.Fail(SaveFailedMessage);
        }

        return await SummarizeAsync(userId, item.Id, product.SellPrice);
    }

    public async Task<ServiceResult<CartChangeResult>> RemoveItemAsync(int userId, int itemId)
    {
        var item = await cartRepository.GetActiveItemAsync(userId, itemId);
        if (item is null)
        {
            return ServiceResult<CartChangeResult>.Fail("Không tìm thấy sản phẩm trong giỏ hàng");
        }

        item.Cart!.UpdatedAt = DateTime.Now;
        cartRepository.RemoveItem(item);

        if (!await cartRepository.TrySaveAsync())
        {
            return ServiceResult<CartChangeResult>.Fail(SaveFailedMessage);
        }

        return await SummarizeAsync(userId, null, 0);
    }

    private async Task<ServiceResult<CartChangeResult>> SummarizeAsync(int userId, int? itemId, decimal unitPrice)
    {
        var cart = await cartRepository.GetActiveCartAsync(userId, includeItems: true);
        var view = ToViewModel(cart);
        var line = itemId.HasValue ? view.Items.FirstOrDefault(x => x.ItemId == itemId.Value) : null;

        return ServiceResult<CartChangeResult>.Ok(new CartChangeResult
        {
            ItemId = itemId,
            Quantity = line?.Quantity ?? 0,
            LineTotal = line?.LineTotal ?? (itemId.HasValue ? unitPrice : 0),
            CartTotal = view.TotalAmount,
            CartQuantity = view.TotalQuantity,
            LineCount = view.Items.Count
        });
    }

    /// <summary>Đơn giá luôn lấy từ products.sell_price hiện hành; cart_items.price chỉ là giá ghi nhận ở lần cập nhật gần nhất.</summary>
    internal static CartViewModel ToViewModel(Cart? cart)
    {
        var model = new CartViewModel();
        if (cart is null)
        {
            return model;
        }

        foreach (var item in cart.Items.OrderBy(i => i.Id))
        {
            var product = item.Product;
            var line = new CartLineViewModel
            {
                ItemId = item.Id,
                ProductId = item.ProductId,
                ServiceId = item.ServiceId,
                ServicePackageId = item.ServicePackageId,
                PetId = item.PetId,
                PetName = item.Pet?.Name,
                Kind = item.ServicePackageId.HasValue ? "Combo" : item.ServiceId.HasValue ? "Dịch vụ" : "Sản phẩm",
                ProductName = product?.ProductName ?? item.ServicePackage?.Name ?? item.Service?.Name ?? $"#{item.ProductId}",
                ImageUrl = product?.ImageUrl,
                Unit = product?.Unit,
                UnitPrice = product?.SellPrice ?? (item.ServiceId.HasValue ? item.Service?.Price : item.ServicePackage?.Price) ?? item.Price,
                Quantity = item.Quantity,
                StockQuantity = product?.StockQuantity ?? 1,
                PriceChanged = product is not null && product.SellPrice != item.Price
            };

            if (item.ProductId.HasValue && (product is null || product.Status != ProductStatuses.Active))
            {
                line.Issue = "Sản phẩm đã ngừng bán";
            }
            else if (item.ServiceId.HasValue)
            {
                line.Issue = "Vui lòng xóa dịch vụ lẻ khỏi giỏ hàng và đặt lịch hẹn.";
            }
            else if (item.ServicePackageId.HasValue && (item.ServicePackage is null || item.ServicePackage.Status != 1
                || !HasAvailableServices(item.ServicePackage)))
            {
                line.Issue = "Combo không còn khả dụng do có dịch vụ thành phần đã ngừng bán hoặc không thể cung cấp.";
            }
            else if (product is not null && product.StockQuantity <= 0)
            {
                line.Issue = "Sản phẩm đã hết hàng";
            }
            else if (product is not null && item.Quantity > product.StockQuantity)
            {
                line.Issue = $"Chỉ còn {product.StockQuantity} sản phẩm trong kho";
            }

            model.Items.Add(line);
        }

        return model;
    }

    private static bool HasAvailableServices(ServicePackage package) =>
        package.ServicePackageServices.Count > 0
        && package.ServicePackageServices.All(mapping => mapping.Service is { Status: 1, IsUnavailable: false });
}
