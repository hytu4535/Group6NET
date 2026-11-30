using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PetManagementSystem.Data;
using PetManagementSystem.Models;
using PetManagementSystem.ViewModels;
using System.Security.Claims;

namespace PetManagementSystem.Controllers;

public class ServiceController : Controller
{
    private readonly AppDbContext _dbContext;

    public ServiceController(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IActionResult> Index(
        string? search,
        decimal? minPrice,
        decimal? maxPrice,
        int? minDuration,
        int? maxDuration,
        string? tab)
    {
        var servicesQuery = _dbContext.Services
            .Where(s => s.Status == 1)
            .AsNoTracking()
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var keyword = search.Trim();
            servicesQuery = servicesQuery.Where(s =>
                s.Name.Contains(keyword) ||
                (s.Description != null && s.Description.Contains(keyword)));
        }
        if (minPrice.HasValue)
        {
            servicesQuery = servicesQuery.Where(s => s.Price >= minPrice.Value);
        }
        if (maxPrice.HasValue)
        {
            servicesQuery = servicesQuery.Where(s => s.Price <= maxPrice.Value);
        }
        if (minDuration.HasValue)
        {
            servicesQuery = servicesQuery.Where(s => s.DurationMinutes >= minDuration.Value);
        }
        if (maxDuration.HasValue)
        {
            servicesQuery = servicesQuery.Where(s => s.DurationMinutes <= maxDuration.Value);
        }

        var services = await servicesQuery
            .OrderBy(s => s.Name)
            .ToListAsync();

        var packages = await _dbContext.ServicePackages
            .Where(sp => sp.Status == 1)
            .Include(sp => sp.ServicePackageServices)
                .ThenInclude(sps => sps.Service)
            .AsNoTracking()
            .ToListAsync();

        List<Pet> userPets = new();
        if (User.Identity?.IsAuthenticated == true)
        {
            var userIdStr = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (int.TryParse(userIdStr, out int userId))
            {
                userPets = await _dbContext.Pets.Where(p => p.UserId == userId).AsNoTracking().ToListAsync();
            }
        }
        ViewBag.UserPets = userPets;

        var viewModel = new ServiceIndexViewModel
        {
            Services = services,
            Packages = packages,
            Search = search,
            MinPrice = minPrice,
            MaxPrice = maxPrice,
            MinDuration = minDuration,
            MaxDuration = maxDuration,
            ServicesTabActive = string.Equals(tab, "services", StringComparison.OrdinalIgnoreCase)
        };

        return View(viewModel);
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> BuyPackage(int packageId, int petId, string paymentMethod)
    {
        var userId = int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        var pet = await _dbContext.Pets.FirstOrDefaultAsync(p => p.Id == petId && p.UserId == userId);
        if (pet == null)
        {
            TempData["ErrorMessage"] = "Thú cưng không tồn tại hoặc không thuộc sở hữu của bạn.";
            return RedirectToAction(nameof(Index));
        }

        var package = await _dbContext.ServicePackages.FindAsync(packageId);
        if (package == null || package.Status != 1)
        {
            TempData["ErrorMessage"] = "Gói dịch vụ không tồn tại hoặc không khả dụng.";
            return RedirectToAction(nameof(Index));
        }

        var activePp = await _dbContext.PetPackages
            .FirstOrDefaultAsync(pp => pp.PetId == petId && pp.Status == 1 && pp.EndDate >= DateTime.Now);
        if (activePp != null)
        {
            TempData["ErrorMessage"] = $"Thú cưng {pet.Name} đang sở hữu một gói dịch vụ active khác!";
            return RedirectToAction(nameof(Index));
        }

        byte initialStatus = (paymentMethod?.Equals("Cash", StringComparison.OrdinalIgnoreCase) == true) ? (byte)0 : (byte)1;

        var petPackage = new PetPackage
        {
            PetId = petId,
            PackageId = packageId,
            StartDate = DateTime.Now,
            EndDate = DateTime.Now.AddDays(package.ValidityDays),
            Status = initialStatus
        };

        _dbContext.PetPackages.Add(petPackage);
        await _dbContext.SaveChangesAsync();

        if (initialStatus == 0)
        {
            TempData["SuccessMessage"] = $"Đăng ký gói dịch vụ '{package.Name}' thành công cho thú cưng {pet.Name}! Vui lòng thanh toán tiền mặt tại cửa hàng (Trạng thái: Chờ nhân viên xác nhận).";
        }
        else
        {
            TempData["SuccessMessage"] = $"Đăng ký gói dịch vụ '{package.Name}' thành công cho thú cưng {pet.Name}!";
        }
        return RedirectToAction("Details", "Pets", new { id = petId });
    }
}
