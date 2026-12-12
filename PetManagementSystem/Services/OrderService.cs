using Microsoft.EntityFrameworkCore;
using PetManagementSystem.Data;
using PetManagementSystem.Helpers;
using PetManagementSystem.Models;
using PetManagementSystem.Repositories;
using PetManagementSystem.ViewModels.Commerce;

namespace PetManagementSystem.Services;

public class OrderService(
    AppDbContext dbContext,
    IOrderRepository orderRepository,
    IProductRepository productRepository,
    IUserRepository userRepository,
    IOrderBillingService billingService,
    IEmailService emailService) : IOrderService

{
    public async Task<OrderListViewModel> GetListAsync(string? search, string? status, DateTime? from, DateTime? to, int page)
    {
        var normalizedStatus = CommerceMapping.NormalizeOption(status, OrderStatuses.All);
        var result = await orderRepository.SearchAsync(
            search,
            string.IsNullOrEmpty(normalizedStatus) ? null : normalizedStatus,
            from,
            to,
            page,
            Paging.DefaultPageSize);

        return new OrderListViewModel
        {
            Search = search?.Trim(),
            Status = string.IsNullOrEmpty(normalizedStatus) ? null : normalizedStatus,
            From = from,
            To = to,
            Page = result.Page,
            PageSize = result.PageSize,
            TotalCount = result.TotalCount,
            Items = result.Items.Select(x => new OrderRowViewModel
            {
                Id = x.Id,
                CustomerName = CommerceFormat.DisplayName(x.User),
                Phone = x.Phone,
                OrderDate = x.OrderDate,
                TotalAmount = x.TotalAmount,
                Status = x.Status,
                ItemCount = x.Items.Count
            }).ToList()
        };
    }

    public async Task<OrderItemListViewModel> GetItemsAsync(int? orderId, string? search, int page)
    {
        var result = await orderRepository.SearchItemsAsync(orderId, search, page, Paging.DefaultPageSize);

        return new OrderItemListViewModel
        {
            OrderId = orderId,
            Search = search?.Trim(),
            Page = result.Page,
            PageSize = result.PageSize,
            TotalCount = result.TotalCount,
            Items = result.Items.Select(x => x.ToRow()).ToList()
        };
    }

    public async Task<OrderDetailsViewModel?> GetDetailsAsync(int id)
    {
        var order = await orderRepository.GetByIdWithDetailsAsync(id);
        if (order is null)
        {
            return null;
        }

        // Truy vấn có theo dõi thay đổi nên item.Order / payment.Order đã được EF tự gắn.
        return new OrderDetailsViewModel
        {
            Id = order.Id,
            CustomerName = CommerceFormat.DisplayName(order.User),
            Username = order.User?.Username,
            Email = order.User?.Email,
            ReceiverName = order.ReceiverName,
            ReceiverEmail = order.ReceiverEmail,
            Phone = order.Phone,
            ShippingAddress = order.ShippingAddress,
            OrderDate = order.OrderDate,
            TotalAmount = order.TotalAmount,
            Status = order.Status,
            Note = order.Note,
            PaidAmount = order.Payments.Where(p => p.Status == PaymentStatuses.Completed).Sum(p => p.Amount),
            CanEdit = OrderStatuses.CanEdit(order.Status),
            NextStatuses = OrderStatuses.NextStatuses(order.Status).ToList(),
            InvoiceId = order.Invoice?.Id,
            Items = order.Items.OrderBy(x => x.Id).Select(x => x.ToRow()).ToList(),
            Payments = order.Payments.OrderByDescending(x => x.PaymentDate).Select(x => x.ToRow()).ToList()
        };
    }

    public async Task<OrderCreateViewModel> BuildCreateModelAsync(OrderCreateViewModel? model = null)
    {
        model ??= new OrderCreateViewModel();

        var users = await userRepository.GetAllWithRoleAsync();
        model.UserOptions = users
            .OrderBy(x => CommerceFormat.DisplayName(x))
            .Select(x => new UserOptionViewModel
            {
                Id = x.Id,
                Text = string.IsNullOrWhiteSpace(x.FullName) ? x.Username : $"{x.FullName} ({x.Username})",
                Phone = x.PhoneNumber,
                Address = x.Address
            }).ToList();

        var products = await productRepository.GetOptionsAsync(onlyActive: true);
        model.ProductOptions = products
            .Where(x => x.StockQuantity > 0)
            .Select(x => x.ToOption())
            .ToList();

        return model;
    }

    public async Task<ServiceResult<int>> CreateAsync(OrderCreateViewModel model)
    {
        if (model.Lines.Count == 0)
        {
            return ServiceResult<int>.Fail("Đơn hàng cần có ít nhất một sản phẩm");
        }

        var user = await userRepository.GetByIdAsync(model.UserId);
        if (user is null || !string.Equals(user.Status, "active", StringComparison.OrdinalIgnoreCase))
        {
            return ServiceResult<int>.Fail("Khách hàng không tồn tại hoặc đã bị khóa", nameof(model.UserId));
        }

        if (model.Lines.GroupBy(x => x.ProductId).Any(g => g.Count() > 1))
        {
            return ServiceResult<int>.Fail("Mỗi sản phẩm chỉ được xuất hiện một lần trong đơn hàng. Hãy gộp số lượng vào cùng một dòng.");
        }

        var products = (await productRepository.GetByIdsAsync(model.Lines.Select(x => x.ProductId)))
            .ToDictionary(x => x.Id);

        var order = new Order
        {
            UserId = user.Id,
            OrderDate = DateTime.Now,
            ShippingAddress = model.ShippingAddress.Trim(),
            Phone = model.Phone.Trim(),
            Status = OrderStatuses.Pending,
            Note = model.Note.TrimToNull()
        };

        foreach (var line in model.Lines)
        {
            if (!products.TryGetValue(line.ProductId, out var product))
            {
                return ServiceResult<int>.Fail("Có sản phẩm trong đơn không còn tồn tại");
            }

            if (product.Status != ProductStatuses.Active)
            {
                return ServiceResult<int>.Fail($"Sản phẩm \"{product.ProductName}\" đã ngừng bán");
            }

            if (product.StockQuantity < line.Quantity)
            {
                return ServiceResult<int>.Fail($"Sản phẩm \"{product.ProductName}\" chỉ còn {product.StockQuantity} trong kho");
            }

            order.Items.Add(new OrderItem
            {
                ProductId = product.Id,
                ItemName = product.ProductName,
                Quantity = line.Quantity,
                Price = product.SellPrice,
                Subtotal = product.SellPrice * line.Quantity
            });
        }

        order.TotalAmount = order.Items.Sum(x => x.Subtotal);
        if (order.TotalAmount > CommerceMapping.MaxMoney)
        {
            return ServiceResult<int>.Fail("Tổng giá trị đơn hàng vượt quá giới hạn cho phép");
        }

        // Trừ tồn kho; các thay đổi này được lưu cùng một lần SaveChanges với đơn hàng.
        foreach (var line in model.Lines)
        {
            var product = products[line.ProductId];
            product.StockQuantity -= line.Quantity;
            product.UpdatedAt = DateTime.Now;
        }

        await orderRepository.AddAsync(order);
        await emailService.SendOrderCreatedAsync(order.Id);
        return ServiceResult<int>.Ok(order.Id);
    }

    public async Task<OrderEditViewModel?> GetForEditAsync(int id)
    {
        var order = await orderRepository.GetByIdWithDetailsAsync(id);
        if (order is null)
        {
            return null;
        }

        return new OrderEditViewModel
        {
            Id = order.Id,
            CustomerName = CommerceFormat.DisplayName(order.User),
            ReceiverName = order.ReceiverName ?? CommerceFormat.DisplayName(order.User),
            ShippingAddress = order.ShippingAddress,
            RequiresShipping = order.Items.Any(item => item.ProductId.HasValue),
            Phone = order.Phone,
            Note = order.Note
        };
    }

    public async Task<bool> CanEditAsync(int id)
    {
        var order = await orderRepository.GetByIdWithDetailsAsync(id);
        return order is not null && OrderStatuses.CanEdit(order.Status);
    }

    public async Task<ServiceResult> UpdateAsync(OrderEditViewModel model)
    {
        if (!model.Id.HasValue)
        {
            return ServiceResult.Fail("Không xác định được đơn hàng cần cập nhật");
        }

        var order = await orderRepository.GetByIdWithDetailsAsync(model.Id.Value);
        if (order is null)
        {
            return ServiceResult.Fail("Không tìm thấy đơn hàng");
        }

        if (!OrderStatuses.CanEdit(order.Status))
        {
            return ServiceResult.Fail("Chỉ được sửa thông tin giao hàng khi đơn đang chờ xác nhận hoặc đã xác nhận");
        }

        var requiresShipping = order.Items.Any(item => item.ProductId.HasValue);
        var address = model.ShippingAddress.TrimToNull();
        if (requiresShipping && (address is null || address.Length > 255 ||
            string.Equals(address, Order.LegacyNonShippingAddress, StringComparison.OrdinalIgnoreCase)))
            return ServiceResult.Fail("Vui lòng nhập địa chỉ giao hàng hợp lệ.", nameof(model.ShippingAddress));

        order.ReceiverName = model.ReceiverName.Trim();
        if (requiresShipping)
            order.ShippingAddress = address!;
        order.Phone = model.Phone.Trim();
        order.Note = model.Note.TrimToNull();

        await orderRepository.UpdateAsync(order);
        await emailService.SendOrderStatusChangedAsync(order.Id);
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> ChangeStatusAsync(int id, string newStatus)
    {
        var order = await orderRepository.GetByIdWithDetailsAsync(id);
        if (order is null)
        {
            return ServiceResult.Fail("Không tìm thấy đơn hàng");
        }

        var comboOnly = order.Items.Count > 0 && order.Items.All(item => item.ServicePackageId.HasValue);
        if (comboOnly && newStatus != OrderStatuses.Cancelled)
        {
            return ServiceResult.Fail("Đơn chỉ mua Combo được hoàn tất tự động sau khi thanh toán thành công; không áp dụng trạng thái giao hàng.");
        }

        if (!OrderStatuses.CanTransition(order.Status, newStatus))
        {
            return ServiceResult.Fail(
                $"Không thể chuyển đơn từ \"{OrderStatuses.Label(order.Status)}\" sang \"{OrderStatuses.Label(newStatus)}\"");
        }

        if (newStatus == OrderStatuses.Cancelled)
        {
            if (order.Payments.Any(p => p.Status == PaymentStatuses.Completed))
            {
                return ServiceResult.Fail("Đơn hàng đã có thanh toán thành công. Hãy chuyển giao dịch sang \"Đã hoàn tiền\" trước khi hủy đơn.");
            }

            // Hoàn lại tồn kho cho các sản phẩm trong đơn.
            var productIds = order.Items.Where(x => x.ProductId.HasValue).Select(x => x.ProductId!.Value);
            var products = (await productRepository.GetByIdsAsync(productIds))
                .ToDictionary(x => x.Id);

            foreach (var item in order.Items)
            {
                if (item.ProductId.HasValue && products.TryGetValue(item.ProductId.Value, out var product))
                {
                    product.StockQuantity += item.Quantity;
                    product.UpdatedAt = DateTime.Now;
                }
            }


            // Đơn đã hủy thì không còn thu tiền: các giao dịch đang chờ chuyển sang "Thất bại" (giống khi khách tự hủy).
            foreach (var payment in order.Payments.Where(p => p.Status == PaymentStatuses.Pending))
            {
                payment.Status = PaymentStatuses.Failed;
            }

            var comboOrderItemIds = order.Items
                .Where(item => item.ServicePackageId.HasValue)
                .Select(item => item.Id)
                .ToList();
            if (comboOrderItemIds.Count > 0)
            {
                var activatedPackages = await dbContext.PetPackages
                    .Where(package => package.OrderItemId.HasValue
                        && comboOrderItemIds.Contains(package.OrderItemId.Value))
                    .ToListAsync();
                foreach (var package in activatedPackages)
                {
                    package.Status = 0;
                }
            }
        }

        if (newStatus == OrderStatuses.Completed)
        {
            var paid = order.Payments.Where(p => p.Status == PaymentStatuses.Completed).Sum(p => p.Amount);
            var containsCombo = order.Items.Any(item => item.ServicePackageId.HasValue);

            // Tiền mặt (COD) được thu khi giao hàng: đơn hoàn thành thì giao dịch tiền mặt đang chờ tự chuyển thành "Đã thanh toán".
            // Với đơn Combo, yêu cầu nhân viên xác nhận giao dịch thu tiền tại mục Thanh toán trước khi hoàn tất đơn.
            var cashToCollect = new List<Payment>();
            foreach (var payment in order.Payments
                         .Where(_ => !containsCombo)
                         .Where(p => p.Status == PaymentStatuses.Pending && p.PaymentMethod == PaymentMethods.Cash)
                         .OrderBy(p => p.Id))
            {
                if (paid + payment.Amount <= order.TotalAmount)
                {
                    cashToCollect.Add(payment);
                    paid += payment.Amount;
                }
            }

            // Chuyển khoản / ví điện tử chưa được xác nhận nhận tiền thì chưa thể hoàn thành đơn.
            if (paid < order.TotalAmount
                && (order.Payments.Any(p => p.Status == PaymentStatuses.Pending && p.PaymentMethod != PaymentMethods.Cash)
                    || (containsCombo && order.Payments.Any(p => p.Status == PaymentStatuses.Pending && p.PaymentMethod == PaymentMethods.Cash))))
            {
                return ServiceResult.Fail(containsCombo
                    ? "Đơn Combo chưa được xác nhận đã nhận đủ tiền. Hãy cập nhật giao dịch sang \"Đã thanh toán\" ở mục Thanh toán trước khi hoàn thành đơn."
                    : "Đơn hàng thanh toán bằng chuyển khoản/ví điện tử chưa được xác nhận đã nhận tiền. Hãy cập nhật giao dịch sang \"Đã thanh toán\" ở mục Thanh toán trước khi hoàn thành đơn.");
            }

            foreach (var payment in cashToCollect)
            {
                payment.Status = PaymentStatuses.Completed;
                payment.PaymentDate = DateTime.Now;
            }

        }

        order.Status = newStatus;
        await orderRepository.UpdateAsync(order);
        await emailService.SendOrderStatusChangedAsync(order.Id);


        if (newStatus == OrderStatuses.Completed)
        {
            // Đơn đã thu đủ tiền thì hóa đơn được lập tự động, không cần lập thủ công.
            await billingService.EnsureInvoiceAsync(order.Id);
        }


        return ServiceResult.Ok();
    }
}
