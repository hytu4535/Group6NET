using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PetManagementSystem.Data;
using PetManagementSystem.Models;
using PetManagementSystem.ViewModels;
using System.Security.Claims;
using PetManagementSystem.Helpers;
using PetManagementSystem.Services;

namespace PetManagementSystem.Controllers;

public class ServiceController : Controller
{
    private readonly AppDbContext _dbContext;
    private readonly IClientCartService _clientCartService;

    public ServiceController(AppDbContext dbContext, IClientCartService clientCartService)
    {
        _dbContext = dbContext;
        _clientCartService = clientCartService;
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
            .Where(s => s.Status == 1 && !s.IsUnavailable)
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
            .Where(sp => sp.ServicePackageServices.Any()
                && sp.ServicePackageServices.All(mapping => mapping.Service != null
                    && mapping.Service.Status == 1 && !mapping.Service.IsUnavailable))
            .Include(sp => sp.ServicePackageServices)
                .ThenInclude(sps => sps.Service)
            .AsNoTracking()
            .ToListAsync();

        List<Pet> userPets = new();
        var activePackageEndDatesByPet = new Dictionary<int, Dictionary<int, DateTime>>();
        var unverifiedPackageIdsByPet = new Dictionary<int, HashSet<int>>();
        if (User.Identity?.IsAuthenticated == true)
        {
            var userIdStr = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (int.TryParse(userIdStr, out int userId))
            {
                userPets = await _dbContext.Pets.Where(p => p.UserId == userId).AsNoTracking().ToListAsync();
                var activePackages = await _dbContext.PetPackages
                    .Where(pp => userPets.Select(p => p.Id).Contains(pp.PetId)
                        && pp.Status == 1 && pp.EndDate >= DateTime.Today)
                    .AsNoTracking()
                    .ToListAsync();
                activePackageEndDatesByPet = activePackages
                    .GroupBy(pp => pp.PetId)
                    .ToDictionary(group => group.Key, group => group
                        .GroupBy(pp => pp.PackageId)
                        .ToDictionary(packageGroup => packageGroup.Key, packageGroup => packageGroup.Max(pp => pp.EndDate)));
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
            ServicesTabActive = string.Equals(tab, "services", StringComparison.OrdinalIgnoreCase),
            ActivePackageEndDatesByPet = activePackageEndDatesByPet,
            UnverifiedPackageIdsByPet = unverifiedPackageIdsByPet
        };

        return View(viewModel);
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddPackageToCart(int packageId, int petId)
    {
        var userId = User.GetUserId();
        if (userId is null) return Challenge();
        var result = await _clientCartService.AddCatalogItemAsync(userId.Value, "package", packageId, petId);
        TempData[result.Success ? "SuccessMessage" : "ErrorMessage"] = result.Success
            ? "Đã thêm gói Combo vào giỏ hàng."
            : result.Error;
        return RedirectToAction(nameof(Index));
    }

}
