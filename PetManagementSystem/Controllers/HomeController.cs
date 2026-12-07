using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PetManagementSystem.Data;
using PetManagementSystem.Models;
using PetManagementSystem.ViewModels;
using System.Security.Claims;

namespace PetManagementSystem.Controllers;

public class HomeController : Controller
{
    private readonly AppDbContext _dbContext;

    public HomeController(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public IActionResult Index()
    {
        return View();
    }

    public async Task<IActionResult> Services()
    {
        var services = await _dbContext.Services
            .Where(s => s.Status == 1)
            .AsNoTracking()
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
            Packages = packages
        };

        return View("~/Views/Service/Index.cshtml", viewModel);
    }

    public IActionResult Booking(int? serviceId, int? packageId, int? servicePackageId)
    {
        return RedirectToAction("Book", "Appointment", new { serviceId, packageId, servicePackageId });
    }

    public IActionResult Contact()
    {
        return View();
    }

    public async Task<IActionResult> Doctors(
        string? search,
        string? specialty,
        int? minExperience,
        int? maxExperience,
        string sort = "experience_desc")
    {
        search = search?.Trim();
        specialty = specialty?.Trim();
        minExperience = minExperience < 0 ? null : minExperience;
        maxExperience = maxExperience < 0 ? null : maxExperience;

        if (minExperience.HasValue && maxExperience.HasValue && minExperience > maxExperience)
        {
            (minExperience, maxExperience) = (maxExperience, minExperience);
        }

        var query = _dbContext.Veterinarians
            .Include(veterinarian => veterinarian.User)
                .ThenInclude(user => user!.Role)
            .Where(veterinarian => veterinarian.Status == "active"
                && veterinarian.User != null
                && veterinarian.User.Status == "active");

        if (!string.IsNullOrWhiteSpace(search))
        {
            query = query.Where(veterinarian =>
                (veterinarian.User!.FullName != null && veterinarian.User.FullName.Contains(search))
                || veterinarian.User.Username.Contains(search)
                || (veterinarian.Specialty != null && veterinarian.Specialty.Contains(search)));
        }

        if (!string.IsNullOrWhiteSpace(specialty))
        {
            query = query.Where(veterinarian => veterinarian.Specialty == specialty);
        }

        if (minExperience.HasValue)
        {
            query = query.Where(veterinarian => veterinarian.YearsOfExperience >= minExperience);
        }

        if (maxExperience.HasValue)
        {
            query = query.Where(veterinarian => veterinarian.YearsOfExperience <= maxExperience);
        }

        query = sort switch
        {
            "experience_asc" => query.OrderBy(veterinarian => veterinarian.YearsOfExperience ?? int.MaxValue)
                .ThenBy(veterinarian => veterinarian.User!.FullName),
            "name_asc" => query.OrderBy(veterinarian => veterinarian.User!.FullName)
                .ThenByDescending(veterinarian => veterinarian.YearsOfExperience),
            _ => query.OrderByDescending(veterinarian => veterinarian.YearsOfExperience)
                .ThenBy(veterinarian => veterinarian.User!.FullName)
        };

        var veterinarians = await query.AsNoTracking().ToListAsync();
        var specialtyOptions = await _dbContext.Veterinarians
            .Where(veterinarian => veterinarian.Status == "active"
                && veterinarian.User != null
                && veterinarian.User.Status == "active"
                && veterinarian.Specialty != null
                && veterinarian.Specialty != "")
            .Select(veterinarian => veterinarian.Specialty!)
            .Distinct()
            .OrderBy(value => value)
            .AsNoTracking()
            .ToListAsync();

        ViewData["Search"] = search;
        ViewData["Specialty"] = specialty;
        ViewData["MinExperience"] = minExperience;
        ViewData["MaxExperience"] = maxExperience;
        ViewData["Sort"] = sort;
        ViewData["SpecialtyOptions"] = specialtyOptions;

        return View(veterinarians);
    }

    public IActionResult Blog()
    {
        // For now, return empty view; later can fetch from BlogPosts table if exists
        return View();
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
