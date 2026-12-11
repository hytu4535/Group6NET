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
    public async Task<IActionResult> Book(int? serviceId, int? packageId, int? servicePackageId)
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
        if (pkgId.HasValue)
        {
            model.ServicePackageId = pkgId.Value;
            var petPackage = await dbContext.PetPackages
                .FirstOrDefaultAsync(pp => pp.PackageId == pkgId.Value && pp.Status == 1 && pp.Pet!.UserId == userId);
            if (petPackage != null)
            {
                model.PetId = petPackage.PetId;
            }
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
    public async Task<IActionResult> GetActivePetPackage(int petId)
    {
        var userId = GetCurrentUserId();
        var pet = await dbContext.Pets.FirstOrDefaultAsync(p => p.Id == petId && p.UserId == userId);
        if (pet == null) return Json(new { hasPackage = false });

        var activePps = await dbContext.PetPackages
            .Include(pp => pp.ServicePackage)
                .ThenInclude(sp => sp!.ServicePackageServices)
                    .ThenInclude(sps => sps!.Service)
            .Where(pp => pp.PetId == petId && pp.Status == 1 && pp.EndDate >= DateTime.Now)
            .ToListAsync();

        if (!activePps.Any())
        {
            return Json(new { hasPackage = false });
        }

        var packages = activePps.Select(pp => new {
            packageId = pp.PackageId,
            packageName = pp.ServicePackage?.Name ?? "Gói dịch vụ",
            serviceIds = pp.ServicePackage?.ServicePackageServices?.Select(sps => sps.ServiceId).ToList() ?? new List<int>(),
            serviceTypes = pp.ServicePackage?.ServicePackageServices?
                .Where(sps => sps.Service != null)
                .Select(sps => new { serviceId = sps.ServiceId, serviceType = sps.Service!.ServiceType, durationMinutes = sps.Service.DurationMinutes })
                .ToList()
        }).ToList();

        return Json(new {
            hasPackage = true,
            packageId = activePps.First().PackageId,
            packageName = activePps.First().ServicePackage?.Name,
            serviceIds = activePps.First().ServicePackage?.ServicePackageServices?.Select(sps => sps.ServiceId).ToList() ?? new List<int>(),
            serviceTypes = activePps.First().ServicePackage?.ServicePackageServices?
                .Where(sps => sps.Service != null)
                .Select(sps => new { serviceId = sps.ServiceId, serviceType = sps.Service!.ServiceType, durationMinutes = sps.Service.DurationMinutes })
                .ToList(),
            packages = packages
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
