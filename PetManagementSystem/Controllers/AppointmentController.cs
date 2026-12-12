using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PetManagementSystem.Data;
using PetManagementSystem.Services;
using PetManagementSystem.ViewModels.Appointment;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace PetManagementSystem.Controllers;

[Authorize]
public class AppointmentController(
    IAppointmentManagerService appointmentService,
    AppDbContext dbContext) : Controller
{
    private int GetCurrentUserId() => int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

    [HttpGet("/Appointment/Book")]
    public async Task<IActionResult> Book(int? serviceId, int? packageId, int? servicePackageId, int? petPackageId)
    {
        var userId = GetCurrentUserId();
        ViewBag.Pets = await appointmentService.GetPetsByUserAsync(userId);
        ViewBag.Services = await appointmentService.GetActiveServicesAsync();
        ViewBag.Veterinarians = await dbContext.Veterinarians
            .Include(v => v.User)
            .AsNoTracking()
            .ToListAsync();

        var model = new BookingInputModel();
        if (serviceId.HasValue)
        {
            model.ServiceIds.Add(serviceId.Value);
        }
        int? pkgId = packageId ?? servicePackageId;
        var ownedPetPackage = petPackageId is > 0
            ? await dbContext.PetPackages.AsNoTracking()
                .FirstOrDefaultAsync(pp => pp.Id == petPackageId.Value && pp.Pet!.UserId == userId)
            : pkgId is > 0
                ? await dbContext.PetPackages.AsNoTracking()
                    .FirstOrDefaultAsync(pp => pp.PackageId == pkgId.Value && pp.Status == 1
                        && pp.StartDate <= DateTime.Today && pp.EndDate >= DateTime.Today && pp.Pet!.UserId == userId)
                : null;
        if (ownedPetPackage is not null)
        {
            model.PetId = ownedPetPackage.PetId;
            model.UseCombo = petPackageId is > 0;
            model.SelectedPetPackageId = petPackageId is > 0 ? ownedPetPackage.Id : null;
        }
        return View(model);
    }

    [HttpGet("/Appointment/AvailableSlots")]
    public async Task<IActionResult> AvailableSlots(int? vetId, DateTime date, bool careOnly = false, int durationMinutes = 60)
    {
        if (date.Date < DateTime.Today || (!careOnly && vetId is not > 0)) return Json(Array.Empty<object>());
        durationMinutes = Math.Max(1, durationMinutes);
        var appointments = await dbContext.Appointments
            .Where(a => a.AppointmentDate.Date == date.Date &&
                (a.Status == Models.AppointmentStatus.Pending || a.Status == Models.AppointmentStatus.Confirmed))
            .ToListAsync();

        return Json(AppointmentSlotCatalog.All.Select(slot =>
        {
            var fits = AppointmentTimeRules.FitsInShift(slot.Start, durationMinutes);
            var end = slot.Start.Add(TimeSpan.FromMinutes(durationMinutes));
            var overlaps = appointments.Where(a => AppointmentTimeRules.Overlaps(slot.Start, end, a.AppointmentTime, a.EndTime)).ToList();
            var reason = !fits ? "Vượt ca làm việc" : careOnly
                ? overlaps.Count(a => a.VetId == null) >= AppointmentSlotCatalog.CareSlotCapacity ? "Kín lịch chăm sóc" : null
                : overlaps.Any(a => a.VetId == vetId && a.Status == Models.AppointmentStatus.Confirmed) ? "Bác sĩ đã có lịch" : null;
            return new { value = slot.Start.ToString(@"hh\:mm"), label = slot.Label, available = reason == null, reason };
        }));
    }
    [HttpGet("/Appointment/Create")]
    public IActionResult Create(int? serviceId, int? packageId, int? servicePackageId)
    {
        return RedirectToAction(nameof(Book), new { serviceId, packageId, servicePackageId });
    }

    [HttpPost("/Appointment/Book")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Book(BookingInputModel model)
    {
        var userId = GetCurrentUserId();
        if (!ModelState.IsValid)
        {
            ViewBag.Pets = await appointmentService.GetPetsByUserAsync(userId);
            ViewBag.Services = await appointmentService.GetActiveServicesAsync();
            ViewBag.Veterinarians = await dbContext.Veterinarians
                .Include(v => v.User)
                .AsNoTracking()
                .ToListAsync();
            return View(model);
        }

        var result = await appointmentService.CreateAppointmentAsync(userId, model);
        if (!result.Success)
        {
            ModelState.AddModelError(result.Field ?? string.Empty, result.Error ?? "Không thể đặt lịch hẹn.");
            ViewBag.Pets = await appointmentService.GetPetsByUserAsync(userId);
            ViewBag.Services = await appointmentService.GetActiveServicesAsync();
            ViewBag.Veterinarians = await dbContext.Veterinarians
                .Include(v => v.User)
                .AsNoTracking()
                .ToListAsync();
            return View(model);
        }

        TempData["SuccessMessage"] = "Đặt lịch hẹn thành công! Đang chờ cửa hàng xác nhận.";
        return RedirectToAction(nameof(MyAppointments));
    }

    [HttpGet("/Appointment/GetActivePetPackage")]
    public async Task<IActionResult> GetActivePetPackage(int petId, DateTime? appointmentDate)
    {
        var serviceDate = (appointmentDate ?? DateTime.Today).Date;
        var userId = GetCurrentUserId();
        var pet = await dbContext.Pets.FirstOrDefaultAsync(p => p.Id == petId && p.UserId == userId);
        if (pet == null) return Json(new { hasPackage = false });

        var activePps = await dbContext.PetPackages
            .Include(pp => pp.ServicePackage)
                .ThenInclude(sp => sp!.ServicePackageServices)
                    .ThenInclude(sps => sps!.Service)
            .Where(pp => pp.PetId == petId && pp.Status == 1 && pp.StartDate <= serviceDate && pp.EndDate >= serviceDate)
            .ToListAsync();

        if (!activePps.Any())
        {
            return Json(new { hasPackage = false });
        }

        var packages = activePps.Select(pp => new {
            petPackageId = pp.Id,
            packageId = pp.PackageId,
            packageName = pp.ServicePackage?.Name ?? "Gói dịch vụ",
            endDate = pp.EndDate.ToString("dd/MM/yyyy"),
            totalUses = pp.TotalUses,
            usedUses = pp.UsedUses,
            remainingUses = pp.TotalUses.HasValue ? Math.Max(0, pp.TotalUses.Value - pp.UsedUses) : (int?)null,
            canUse = !pp.TotalUses.HasValue || pp.UsedUses < pp.TotalUses.Value,
            endDateValue = pp.EndDate.ToString("yyyy-MM-dd"),
            startDateValue = pp.StartDate.ToString("yyyy-MM-dd"),
            serviceIds = pp.ServicePackage?.ServicePackageServices?.Select(sps => sps.ServiceId).ToList() ?? new List<int>(),
            serviceTypes = pp.ServicePackage?.ServicePackageServices?
                .Where(sps => sps.Service != null)
                .Select(sps => new { serviceId = sps.ServiceId, serviceType = sps.Service!.ServiceType, durationMinutes = sps.Service.DurationMinutes })
                .ToList()
        }).ToList();

        var serviceCoverage = activePps
            .Where(pp => !pp.TotalUses.HasValue || pp.UsedUses < pp.TotalUses.Value)
            .Where(pp => pp.ServicePackage is not null)
            .SelectMany(pp => pp.ServicePackage!.ServicePackageServices.Select(sps => new
            {
                serviceId = sps.ServiceId,
                petPackageId = pp.Id,
                packageName = pp.ServicePackage!.Name,
                endDate = pp.EndDate,
                remainingUses = pp.TotalUses.HasValue ? (int?)(pp.TotalUses.Value - pp.UsedUses) : null
            }))
            .GroupBy(coverage => coverage.serviceId)
            .Select(group => group.OrderBy(item => item.endDate).First())
            .ToList();

        return Json(new {
            hasPackage = true,
            packages,
            serviceCoverage = serviceCoverage.Select(coverage => new
            {
                serviceId = coverage.serviceId,
                petPackageId = coverage.petPackageId,
                packageName = coverage.packageName,
                endDate = coverage.endDate.ToString("dd/MM/yyyy"),
                remainingUses = coverage.remainingUses
            })
        });
    }

    [HttpGet("/Appointment/MyAppointments")]
    public IActionResult MyAppointments(int? kind)
    {
        return RedirectToAction("MyAppointments", "Account", new { kind });
    }

    [HttpGet("/Appointment/Details/{id}")]
    public async Task<IActionResult> Details(int id)
    {
        var userId = GetCurrentUserId();
        var appointment = await appointmentService.GetAppointmentByIdAsync(id, userId);
        if (appointment == null) return NotFound();

        var healthRecord = await dbContext.PetHealthRecords
            .Include(hr => hr.MedicalPrescriptions)
            .Include(hr => hr.Veterinarian).ThenInclude(v => v!.User)
            .FirstOrDefaultAsync(hr => hr.AppointmentId == id);

        var vaccinationRecords = await dbContext.VaccinationRecords
            .Include(vr => vr.Veterinarian).ThenInclude(v => v!.User)
            .Where(vr => vr.PetId == appointment.PetId)
            .ToListAsync();

        ViewBag.HealthRecord = healthRecord;
        ViewBag.VaccinationRecords = vaccinationRecords;

        return View(appointment);
    }

    [HttpPost("/Appointment/Cancel/{id:int}")]
    [HttpPost("/Appointment/Cancel")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, string cancelReason, bool returnToMyAppointments = false)
    {
        var userId = GetCurrentUserId();
        if (string.IsNullOrWhiteSpace(cancelReason))
        {
            TempData["ErrorMessage"] = "Vui lòng nhập lý do hủy lịch hẹn.";
            return returnToMyAppointments
                ? RedirectToAction(nameof(MyAppointments))
                : RedirectToAction(nameof(Details), new { id });
        }

        var result = await appointmentService.CancelAppointmentAsync(userId, id, cancelReason, "User");
        if (!result.Success)
        {
            TempData["ErrorMessage"] = result.Error;
        }
        else
        {
            TempData["SuccessMessage"] = "Hủy lịch hẹn thành công.";
        }

        return returnToMyAppointments
            ? RedirectToAction(nameof(MyAppointments))
            : RedirectToAction(nameof(Details), new { id });
    }
}
