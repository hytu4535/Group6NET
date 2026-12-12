using Microsoft.EntityFrameworkCore;
using PetManagementSystem.Data;
using PetManagementSystem.Models;
using PetManagementSystem.ViewModels.Appointment;

namespace PetManagementSystem.Services;

public class AppointmentManagerService(
    AppDbContext dbContext,
    ILogger<AppointmentManagerService> logger,
    IEmailService emailService) : IAppointmentManagerService
{
    public async Task<ServiceResult<Appointment>> CreateAppointmentAsync(int userId, BookingInputModel model)
    {
        try
        {
            // 1. Validate Pet ownership
            var pet = await dbContext.Pets.FirstOrDefaultAsync(p => p.Id == model.PetId && p.UserId == userId);
            if (pet == null)
            {
                return ServiceResult<Appointment>.Fail("Thú cưng không tồn tại hoặc không thuộc sở hữu của bạn.", nameof(model.PetId));
            }

            var serviceIds = (model.ServiceIds ?? []).Distinct().ToList();
            model.ServiceIds = serviceIds;

            // Combo benefits are checked for this pet and date. A package never adds services
            // the customer did not select to the appointment.
            var activePetPackages = await dbContext.PetPackages
                .Include(pp => pp.ServicePackage)
                    .ThenInclude(sp => sp!.ServicePackageServices)
                .Where(pp => model.UseCombo && model.SelectedPetPackageId.HasValue
                    && pp.Id == model.SelectedPetPackageId.Value && pp.PetId == model.PetId && pp.Status == 1
                    && pp.StartDate <= model.AppointmentDate.Date && pp.EndDate >= model.AppointmentDate.Date
                    && (pp.TotalUses == null || pp.UsedUses < pp.TotalUses))
                .ToListAsync();

            if (model.UseCombo && (model.SelectedPetPackageId is null
                || activePetPackages.All(package => package.Id != model.SelectedPetPackageId.Value)))
            {
                return ServiceResult<Appointment>.Fail("Combo đã chọn không còn hiệu lực hoặc đã hết lượt. Vui lòng tải lại trang và chọn Combo khác.");
            }

            // 2. Validate Services
            if (!serviceIds.Any())
            {
                return ServiceResult<Appointment>.Fail("Vui lòng chọn ít nhất một dịch vụ.", nameof(model.ServiceIds));
            }

            serviceIds = serviceIds.Distinct().ToList();
            model.ServiceIds = serviceIds;
            var services = await dbContext.Services
                .Where(s => serviceIds.Contains(s.Id) && s.Status == 1)
                .ToListAsync();

            if (services.Count != serviceIds.Count)
            {
                return ServiceResult<Appointment>.Fail("Một hoặc nhiều dịch vụ đã chọn không khả dụng hoặc đã ngừng hoạt động.", nameof(model.ServiceIds));
            }

            // Dịch vụ được gán vào gói còn lượt có hạn gần nhất; mỗi gói chỉ giữ một lượt
            // cho cả lịch hẹn dù lịch có nhiều dịch vụ cùng thuộc gói đó.
            var packageByService = new Dictionary<int, int>();
            var selectedPackage = activePetPackages
                .Where(package => package.ServicePackage?.ServicePackageServices.Any(item => serviceIds.Contains(item.ServiceId)) == true)
                .OrderBy(package => package.EndDate)
                .ThenBy(package => package.StartDate)
                .ThenBy(package => package.Id)
                .FirstOrDefault();
            if (selectedPackage is not null)
            {
                foreach (var service in services.Where(service => selectedPackage.ServicePackage!.ServicePackageServices
                             .Any(item => item.ServiceId == service.Id)))
                {
                    packageByService[service.Id] = selectedPackage.Id;
                }
            }

            var duration = AppointmentTimeRules.TotalDuration(services);
            var needsVet = AppointmentServiceRules.RequiresVet(services);
            var vetId = model.VetId.GetValueOrDefault();
            if (needsVet)
            {
                if (vetId <= 0)
                {
                    return ServiceResult<Appointment>.Fail("Vui lòng chọn bác sĩ phụ trách.", nameof(model.VetId));
                }

                var vetExists = await dbContext.Veterinarians
                    .AnyAsync(v => v.Id == vetId && v.Status == "active");
                if (!vetExists)
                {
                    return ServiceResult<Appointment>.Fail("Bác sĩ không tồn tại hoặc không còn hoạt động.", nameof(model.VetId));
                }
            }
            else
            {
                model.VetId = null;
            }

            // 3. Validate Date & Time
            var bookingDateTime = model.AppointmentDate.Date.Add(model.AppointmentTime);
            if (bookingDateTime <= DateTime.Now)
            {
                return ServiceResult<Appointment>.Fail("Không thể đặt lịch hẹn trong thời gian quá khứ.", nameof(model.AppointmentDate));
            }

            if (bookingDateTime < DateTime.Now.AddHours(2))
            {
                return ServiceResult<Appointment>.Fail("Lịch hẹn phải được đặt trước ít nhất 2 giờ so với thời gian hiện tại.", nameof(model.AppointmentTime));
            }

            if (!AppointmentSlotCatalog.IsValid(model.AppointmentTime))
            {
                return ServiceResult<Appointment>.Fail("Vui lòng chọn một khung giờ có sẵn.", nameof(model.AppointmentTime));
            }

            if (!AppointmentTimeRules.FitsInShift(model.AppointmentTime, duration))
            {
                return ServiceResult<Appointment>.Fail($"Các dịch vụ đã chọn kéo dài {duration} phút, vượt quá ca làm việc. Hãy chọn khung giờ sớm hơn hoặc giảm bớt dịch vụ.", nameof(model.AppointmentTime));
            }

            var start = model.AppointmentTime;
            var end = start.Add(TimeSpan.FromMinutes(duration));
            var dayAppointments = await dbContext.Appointments
                .Where(a => a.AppointmentDate.Date == model.AppointmentDate.Date &&
                    (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed))
                .ToListAsync();

            if (needsVet && dayAppointments.Any(a => a.VetId == vetId && a.Status == AppointmentStatus.Confirmed &&
                AppointmentTimeRules.Overlaps(start, end, a.AppointmentTime, a.EndTime)))
            {
                return ServiceResult<Appointment>.Fail($"Bác sĩ đã có lịch trong khoảng {start:hh\\:mm}-{end:hh\\:mm}. Vui lòng chọn giờ khác.", nameof(model.AppointmentTime));
            }

            if (!needsVet && dayAppointments.Count(a => a.VetId == null &&
                AppointmentTimeRules.Overlaps(start, end, a.AppointmentTime, a.EndTime)) >= AppointmentSlotCatalog.CareSlotCapacity)
            {
                return ServiceResult<Appointment>.Fail("Kín lịch chăm sóc trong khoảng thời gian này.", nameof(model.AppointmentTime));
            }

            var petOverlap = dayAppointments.Any(a => a.PetId == model.PetId &&
                AppointmentTimeRules.Overlaps(start, end, a.AppointmentTime, a.EndTime));
            if (petOverlap)
            {
                return ServiceResult<Appointment>.Fail("Thú cưng này đã có lịch hẹn trùng thời gian trong ngày.", nameof(model.AppointmentDate));
            }
            // 6. Database Transaction for creating appointment and appointment services
            using var transaction = await dbContext.Database.BeginTransactionAsync();
            try
            {
                var appointment = new Appointment
                {
                    PetId = model.PetId,
                    UserId = userId,
                    VetId = model.VetId,
                    AppointmentDate = model.AppointmentDate.Date,
                    AppointmentTime = model.AppointmentTime,
                    DurationMinutes = duration,
                    Reason = model.Reason,
                    Status = AppointmentStatus.Pending
                };

                foreach (var petPackageId in packageByService.Values.Distinct())
                {
                    var reserved = await dbContext.PetPackages
                        .Where(pp => pp.Id == petPackageId && pp.PetId == model.PetId && pp.Status == 1
                            && pp.StartDate <= model.AppointmentDate.Date && pp.EndDate >= model.AppointmentDate.Date
                            && (pp.TotalUses == null || pp.UsedUses < pp.TotalUses))
                        .ExecuteUpdateAsync(update => update.SetProperty(pp => pp.UsedUses, pp => pp.UsedUses + 1));
                    if (reserved != 1)
                    {
                        await transaction.RollbackAsync();
                        return ServiceResult<Appointment>.Fail("Một Combo vừa hết lượt hoặc hết hạn. Vui lòng tải lại trang và chọn lịch khác.");
                    }
                }

                dbContext.Appointments.Add(appointment);
                await dbContext.SaveChangesAsync();

                foreach (var service in services)
                {
                    dbContext.AppointmentServices.Add(new PetManagementSystem.Models.AppointmentService
                    {
                        AppointmentId = appointment.Id,
                        ServiceId = service.Id,
                        PetPackageId = packageByService.GetValueOrDefault(service.Id) is var packageId && packageId > 0 ? packageId : null,
                        PriceAtBooking = packageByService.ContainsKey(service.Id) ? 0 : service.Price
                    });
                }

                await dbContext.SaveChangesAsync();
                await transaction.CommitAsync();

                // Reload with navigations
                var createdAppointment = await GetAppointmentByIdAsync(appointment.Id, userId);
                await emailService.SendAppointmentCreatedAsync(appointment.Id);
                return ServiceResult<Appointment>.Ok(createdAppointment ?? appointment);
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                logger.LogError(ex, "Lỗi khi thực hiện transaction đặt lịch hẹn.");
                return ServiceResult<Appointment>.Fail("Đã xảy ra lỗi hệ thống khi lưu lịch hẹn.");
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Lỗi khi tạo lịch hẹn.");
            return ServiceResult<Appointment>.Fail("Không thể tạo lịch hẹn do lỗi hệ thống.");
        }
    }

    public async Task<ServiceResult> CancelAppointmentAsync(int userId, int appointmentId, string cancelReason, string cancelledBy)
    {
        try
        {
            var appointment = await dbContext.Appointments
                .Include(a => a.AppointmentServices)
                .FirstOrDefaultAsync(a => a.Id == appointmentId);
            if (appointment == null)
            {
                return ServiceResult.Fail("Không tìm thấy lịch hẹn.");
            }

            // Check permissions (User can cancel own appointment, Admin can cancel any)
            if (cancelledBy == "User" && appointment.UserId != userId)
            {
                return ServiceResult.Fail("Bạn không có quyền hủy lịch hẹn này.");
            }

            if (appointment.Status != AppointmentStatus.Pending)
            {
                return ServiceResult.Fail("Chỉ có thể hủy lịch hẹn đang chờ xác nhận.");
            }

            // Check time constraint for User cancellation (e.g., at least 24h before appointment time)
            if (cancelledBy == "User")
            {
                var appointmentDateTime = appointment.AppointmentDate.Add(appointment.AppointmentTime);
                if (appointmentDateTime.AddHours(-24) < DateTime.Now)
                {
                    return ServiceResult.Fail("Chỉ được phép hủy lịch hẹn trước giờ hẹn ít nhất 24 giờ.");
                }
            }

            await using var transaction = await dbContext.Database.BeginTransactionAsync();
            foreach (var petPackageId in appointment.AppointmentServices
                         .Where(service => service.PetPackageId.HasValue)
                         .Select(service => service.PetPackageId!.Value)
                         .Distinct())
            {
                await dbContext.PetPackages
                    .Where(package => package.Id == petPackageId && package.UsedUses > 0)
                    .ExecuteUpdateAsync(update => update.SetProperty(package => package.UsedUses, package => package.UsedUses - 1));
            }

            appointment.Status = AppointmentStatus.Cancelled;
            appointment.CancelledBy = cancelledBy;
            appointment.CancelReason = cancelReason;

            dbContext.Appointments.Update(appointment);
            await dbContext.SaveChangesAsync();
            await transaction.CommitAsync();
            await emailService.SendAppointmentStatusChangedAsync(appointment.Id);

            return ServiceResult.Ok();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Lỗi khi hủy lịch hẹn ID: {AppointmentId}", appointmentId);
            return ServiceResult.Fail("Không thể hủy lịch hẹn do lỗi hệ thống.");
        }
    }

    public async Task<ServiceResult> UpdateAppointmentStatusAsync(int appointmentId, byte newStatus, int? vetId = null)
    {
        try
        {
            var appointment = await dbContext.Appointments
                .Include(a => a.AppointmentServices)
                .FirstOrDefaultAsync(a => a.Id == appointmentId);
            if (appointment == null)
            {
                return ServiceResult.Fail("Không tìm thấy lịch hẹn.");
            }

            if (!AppointmentStatus.CanTransition(appointment.Status, newStatus))
            {
                return ServiceResult.Fail("Không thể chuyển trạng thái lịch hẹn lùi hoặc bỏ qua bước.");
            }

            if (newStatus == AppointmentStatus.Completed &&
                !AppointmentStatus.IsAppointmentTimeReached(
                    appointment.AppointmentDate,
                    appointment.AppointmentTime,
                    DateTime.Now))
            {
                return ServiceResult.Fail("Không thể hoàn thành lịch hẹn trước thời gian đã hẹn.");
            }

            await using var transaction = await dbContext.Database.BeginTransactionAsync();
            if (newStatus == AppointmentStatus.Cancelled)
            {
                foreach (var petPackageId in appointment.AppointmentServices
                             .Where(service => service.PetPackageId.HasValue)
                             .Select(service => service.PetPackageId!.Value)
                             .Distinct())
                {
                    await dbContext.PetPackages
                        .Where(package => package.Id == petPackageId && package.UsedUses > 0)
                        .ExecuteUpdateAsync(update => update.SetProperty(package => package.UsedUses, package => package.UsedUses - 1));
                }
            }

            appointment.Status = newStatus;
            if (vetId.HasValue && vetId.Value > 0)
            {
                appointment.VetId = vetId.Value;
            }

            dbContext.Appointments.Update(appointment);
           await dbContext.SaveChangesAsync();
           await transaction.CommitAsync();
           await emailService.SendAppointmentStatusChangedAsync(appointment.Id);
            return ServiceResult.Ok();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Lỗi khi cập nhật trạng thái lịch hẹn ID: {AppointmentId}", appointmentId);
            return ServiceResult.Fail("Không thể cập nhật trạng thái lịch hẹn.");
        }
    }

    public async Task<IEnumerable<Appointment>> GetAppointmentsByUserAsync(int userId)
    {
        return await dbContext.Appointments
            .AsNoTracking()
            .Include(a => a.Pet)
            .Include(a => a.Veterinarian)
                .ThenInclude(v => v!.User)
            .Include(a => a.AppointmentServices)
                .ThenInclude(asv => asv.Service)
            .Where(a => a.UserId == userId)
            .OrderByDescending(a => a.AppointmentDate)
            .ThenByDescending(a => a.AppointmentTime)
            .ToListAsync();
    }

    public async Task<Appointment?> GetAppointmentByIdAsync(int appointmentId, int? userId = null)
    {
        var query = dbContext.Appointments
            .AsNoTracking()
            .Include(a => a.Pet)
            .Include(a => a.User)
            .Include(a => a.Veterinarian)
                .ThenInclude(v => v!.User)
            .Include(a => a.AppointmentServices)
                .ThenInclude(asv => asv.Service)
            .AsQueryable();

        if (userId.HasValue)
        {
            query = query.Where(a => a.Id == appointmentId && a.UserId == userId.Value);
        }
        else
        {
            query = query.Where(a => a.Id == appointmentId);
        }

        return await query.FirstOrDefaultAsync();
    }

    public async Task<IEnumerable<Service>> GetActiveServicesAsync()
    {
        return await dbContext.Services
            .Where(s => s.Status == 1)
            .OrderBy(s => s.Name)
            .ToListAsync();
    }

    public async Task<IEnumerable<Pet>> GetPetsByUserAsync(int userId)
    {
        return await dbContext.Pets
            .Where(p => p.UserId == userId)
            .OrderBy(p => p.Name)
            .ToListAsync();
    }
}
