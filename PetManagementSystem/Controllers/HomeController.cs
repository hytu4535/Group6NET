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
            .Where(s => s.Status == 1 && !s.IsUnavailable)
            .AsNoTracking()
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
        string? sort)
    {
        search = search?.Trim();
        specialty = specialty?.Trim();
        minExperience = minExperience.HasValue && minExperience.Value < 0 ? null : minExperience;
        maxExperience = maxExperience.HasValue && maxExperience.Value < 0 ? null : maxExperience;

        if (minExperience.HasValue && maxExperience.HasValue && minExperience > maxExperience)
        {
            (minExperience, maxExperience) = (maxExperience, minExperience);
        }

        var activeVeterinarians = _dbContext.Veterinarians
            .Where(veterinarian => veterinarian.Status == "active"
                && veterinarian.User != null
                && veterinarian.User.Status == "active");

        var specialties = await activeVeterinarians
            .Where(veterinarian => veterinarian.Specialty != null && veterinarian.Specialty != "")
            .Select(veterinarian => veterinarian.Specialty!)
            .Distinct()
            .OrderBy(value => value)
            .AsNoTracking()
            .ToListAsync();
        var activeDoctorCount = await activeVeterinarians.CountAsync();
        var experiencedDoctorCount = await activeVeterinarians
            .CountAsync(veterinarian => veterinarian.YearsOfExperience >= 5);

        var query = activeVeterinarians
            .Include(veterinarian => veterinarian.User)
                .ThenInclude(user => user!.Role)
            .AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            query = query.Where(veterinarian =>
                (veterinarian.User!.FullName ?? "").Contains(search) ||
                veterinarian.User.Username.Contains(search) ||
                (veterinarian.Specialty ?? "").Contains(search) ||
                (veterinarian.LicenseNo ?? "").Contains(search) ||
                (veterinarian.User.Address ?? "").Contains(search) ||
                (veterinarian.User.Email ?? "").Contains(search));
        }

        if (!string.IsNullOrWhiteSpace(specialty))
        {
            specialty = specialty.Trim();
            query = query.Where(veterinarian => veterinarian.Specialty == specialty);
        }

        if (minExperience.HasValue)
        {
            query = query.Where(veterinarian => veterinarian.YearsOfExperience >= minExperience.Value);
        }

        if (maxExperience.HasValue)
        {
            query = query.Where(veterinarian => veterinarian.YearsOfExperience <= maxExperience.Value);
        }

        sort = sort switch
        {
            DoctorDirectorySorts.ExperienceAsc => DoctorDirectorySorts.ExperienceAsc,
            DoctorDirectorySorts.NameAsc => DoctorDirectorySorts.NameAsc,
            DoctorDirectorySorts.NameDesc => DoctorDirectorySorts.NameDesc,
            _ => DoctorDirectorySorts.ExperienceDesc
        };

        query = sort switch
        {
            DoctorDirectorySorts.ExperienceAsc => query
                .OrderBy(veterinarian => veterinarian.YearsOfExperience ?? int.MaxValue)
                .ThenBy(veterinarian => veterinarian.User!.FullName),
            DoctorDirectorySorts.NameAsc => query
                .OrderBy(veterinarian => veterinarian.User!.FullName)
                .ThenBy(veterinarian => veterinarian.User!.Username),
            DoctorDirectorySorts.NameDesc => query
                .OrderByDescending(veterinarian => veterinarian.User!.FullName)
                .ThenBy(veterinarian => veterinarian.User!.Username),
            _ => query
                .OrderByDescending(veterinarian => veterinarian.YearsOfExperience)
                .ThenBy(veterinarian => veterinarian.User!.FullName)
        };

        var viewModel = new DoctorDirectoryViewModel
        {
            Doctors = await query.ToListAsync(),
            Specialties = specialties,
            Search = search,
            Specialty = specialty,
            MinExperience = minExperience,
            MaxExperience = maxExperience,
            Sort = sort,
            ActiveDoctorCount = activeDoctorCount,
            ExperiencedDoctorCount = experiencedDoctorCount,
            SpecialtyCount = specialties.Count
        };

        return View(viewModel);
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
