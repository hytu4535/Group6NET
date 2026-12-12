using System.Data;
using Microsoft.EntityFrameworkCore;
using PetManagementSystem.Data;
using PetManagementSystem.Models;

namespace PetManagementSystem.Services;

public class AppointmentLifecycleService(
    AppDbContext db,
    IEmailService emailService,
    ILogger<AppointmentLifecycleService> logger)
{
    public async Task<ServiceResult> ReceiveCashAsync(int id, int userId)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var appointment = await db.Appointments.Include(a => a.Deposits).SingleOrDefaultAsync(a => a.Id == id);
        var now = DateTime.Now;
        if (appointment is null) return ServiceResult.Fail("Không tìm thấy lịch hẹn.");
        if (appointment.Status != AppointmentStatus.Pending || appointment.DepositStatus != DepositStatus.Pending ||
            appointment.DepositDueAt <= now || appointment.AppointmentDate.Date.Add(appointment.AppointmentTime) <= now)
            return ServiceResult.Fail("Lịch hẹn không còn trong thời hạn nhận cọc.");

        var affected = await db.Appointments.Where(a => a.Id == id && a.Status == AppointmentStatus.Pending &&
                a.DepositStatus == DepositStatus.Pending && a.DepositDueAt > now)
            .ExecuteUpdateAsync(update => update.SetProperty(a => a.DepositStatus, DepositStatus.Paid));
        if (affected != 1) return ServiceResult.Fail("Lịch hẹn đã thay đổi, vui lòng tải lại.");
        foreach (var old in appointment.Deposits.Where(d => d.Status == DepositTransactionStatus.Pending))
            old.Status = DepositTransactionStatus.Superseded;
        db.AppointmentDeposits.Add(new AppointmentDeposit
        {
            AppointmentId = id,
            Amount = appointment.DepositAmount,
            Method = "cash",
            Status = DepositTransactionStatus.Completed,
            Kind = DepositKind.Main,
            CreatedAt = now,
            PaidAt = now,
            ReceivedBy = userId
        });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> CompleteAsync(int id, int userId, string? method)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var appointment = await db.Appointments.Include(a => a.AppointmentServices).Include(a => a.Deposits)
            .SingleOrDefaultAsync(a => a.Id == id);
        if (appointment is null) return ServiceResult.Fail("Không tìm thấy lịch hẹn.");
        if (appointment.Status != AppointmentStatus.Confirmed ||
            appointment.AppointmentDate.Date.Add(appointment.AppointmentTime) > DateTime.Now)
            return ServiceResult.Fail("Chỉ hoàn thành lịch đã xác nhận và đã đến giờ hẹn.");
        if (appointment.DepositAmount > 0 && appointment.DepositStatus != DepositStatus.Paid)
            return ServiceResult.Fail("Lịch hẹn chưa được thanh toán cọc.");

        var total = appointment.AppointmentServices.Where(s => s.PriceAtBooking > 0).Sum(s => s.PriceAtBooking);
        var paid = appointment.DepositStatus == DepositStatus.Paid ? appointment.DepositAmount : 0m;
        var remaining = Math.Max(0m, total - paid);
        var refund = Math.Max(0m, paid - total);
        if (remaining > 0 && method is not ("cash" or "transfer"))
            return ServiceResult.Fail("Vui lòng chọn phương thức thu tiền tại quầy.");

        var depositStatus = paid == 0 ? DepositStatus.NotRequired :
            refund > 0 ? DepositStatus.RefundPending : DepositStatus.Applied;
        if (refund > 0)
        {
            var main = appointment.Deposits.SingleOrDefault(d =>
                d.Kind == DepositKind.Main && d.Status == DepositTransactionStatus.Completed);
            if (main is null) return ServiceResult.Fail("Không tìm thấy giao dịch cọc chính.");
            main.RefundStatus = DepositRefundStatus.Pending;
            main.RefundAmount = refund;
        }
        var now = DateTime.Now;
        var changed = await db.Appointments.Where(a => a.Id == id && a.Status == AppointmentStatus.Confirmed &&
                a.DepositStatus == appointment.DepositStatus)
            .ExecuteUpdateAsync(update => update
                .SetProperty(a => a.Status, AppointmentStatus.Completed)
                .SetProperty(a => a.DepositStatus, depositStatus)
                .SetProperty(a => a.DepositRefundAmount, refund)
                .SetProperty(a => a.ServiceTotal, total)
                .SetProperty(a => a.RemainingAmount, remaining)
                .SetProperty(a => a.SettlementMethod, remaining > 0 ? method : null)
                .SetProperty(a => a.SettledBy, userId)
                .SetProperty(a => a.SettledAt, now));
        if (changed != 1) return ServiceResult.Fail("Lịch hẹn đã thay đổi, vui lòng tải lại.");
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        await emailService.SendAppointmentStatusChangedAsync(id);
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> ConfirmRefundAsync(int depositId, int userId, string? reference)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var deposit = await db.AppointmentDeposits.AsNoTracking().SingleOrDefaultAsync(d => d.Id == depositId);
        if (deposit is null) return ServiceResult.Fail("Không tìm thấy giao dịch cọc.");
        var appointment = await db.Appointments.AsNoTracking().SingleAsync(a => a.Id == deposit.AppointmentId);
        if (deposit.RefundStatus != DepositRefundStatus.Pending || deposit.RefundAmount <= 0 ||
            deposit.RefundAmount > deposit.Amount)
            return ServiceResult.Fail("Khoản hoàn không hợp lệ hoặc đã được xác nhận.");
        if (deposit.Method == "vnpay" && string.IsNullOrWhiteSpace(reference))
            return ServiceResult.Fail("Vui lòng nhập mã giao dịch hoàn hoặc ghi chú.");
        if (reference?.Length > 255)
            return ServiceResult.Fail("Mã giao dịch hoàn hoặc ghi chú tối đa 255 ký tự.");
        if (deposit.Kind == DepositKind.Main && (appointment.DepositStatus != DepositStatus.RefundPending ||
            appointment.DepositRefundAmount != deposit.RefundAmount ||
            appointment.Status is not (AppointmentStatus.Cancelled or AppointmentStatus.Completed)))
            return ServiceResult.Fail("Trạng thái hoàn cọc chính không hợp lệ.");
        var now = DateTime.Now;
        var changed = await db.AppointmentDeposits
            .Where(d => d.Id == depositId && d.RefundStatus == DepositRefundStatus.Pending &&
                d.RefundAmount == deposit.RefundAmount)
            .ExecuteUpdateAsync(update => update
                .SetProperty(d => d.RefundStatus, DepositRefundStatus.Refunded)
                .SetProperty(d => d.RefundedBy, userId)
                .SetProperty(d => d.RefundedAt, now)
                .SetProperty(d => d.RefundReference, reference)
                .SetProperty(d => d.Status, deposit.Kind == DepositKind.Main && appointment.Status == AppointmentStatus.Completed
                    ? DepositTransactionStatus.Completed : DepositTransactionStatus.Refunded));
        if (changed != 1) return ServiceResult.Fail("Khoản hoàn đã được xác nhận.");
        if (deposit.Kind == DepositKind.Main)
        {
            var appointmentChanged = await db.Appointments
                .Where(a => a.Id == appointment.Id && a.DepositStatus == DepositStatus.RefundPending &&
                    a.Status == appointment.Status)
                .ExecuteUpdateAsync(update => update.SetProperty(a => a.DepositStatus,
                    appointment.Status == AppointmentStatus.Cancelled ? DepositStatus.Refunded : DepositStatus.Applied));
            if (appointmentChanged != 1) return ServiceResult.Fail("Lịch hẹn đã thay đổi, vui lòng tải lại.");
        }
        await transaction.CommitAsync();
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> CancelAsync(int id, int userId, string actor, string reason, string reasonType)
    {
        if (reason.Length > 1000)
            return ServiceResult.Fail("Lý do hủy tối đa 1000 ký tự.");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var appointment = await db.Appointments
            .Include(a => a.AppointmentServices)
            .Include(a => a.Deposits)
            .SingleOrDefaultAsync(a => a.Id == id);
        if (appointment is null) return ServiceResult.Fail("Không tìm thấy lịch hẹn.");
        if (actor == "User" && appointment.UserId != userId)
            return ServiceResult.Fail("Bạn không có quyền hủy lịch hẹn này.");
        if (actor == "User" && appointment.Status != AppointmentStatus.Pending)
            return ServiceResult.Fail("Chỉ có thể hủy lịch hẹn đang chờ xác nhận.");
        if (appointment.Status is not (AppointmentStatus.Pending or AppointmentStatus.Confirmed))
            return ServiceResult.Fail("Không thể hủy lịch hẹn này.");

        var now = DateTime.Now;
        if (actor == "Hệ thống")
        {
            var overduePayment = appointment.Status == AppointmentStatus.Pending &&
                appointment.DepositStatus == DepositStatus.Pending && appointment.DepositDueAt <= now;
            var missedConfirmation = appointment.Status == AppointmentStatus.Pending &&
                appointment.AppointmentDate.Date.Add(appointment.AppointmentTime) <= now;
            if (!overduePayment && !missedConfirmation)
                return ServiceResult.Fail("Lịch hẹn chưa hết hạn.");
            reason = overduePayment ? "Quá hạn thanh toán tiền cọc" : "Phòng khám chưa xác nhận kịp thời gian hẹn";
            reasonType = "clinic";
        }
        else if (reasonType == "no_show")
        {
            if (appointment.Status != AppointmentStatus.Confirmed ||
                appointment.AppointmentDate.Date.Add(appointment.AppointmentTime) > now)
                return ServiceResult.Fail("Chỉ đánh dấu vắng mặt cho lịch đã xác nhận và đã đến giờ hẹn.");
            reason = "Khách không đến";
        }
        else if (appointment.Status == AppointmentStatus.Confirmed && reasonType is not ("clinic" or "customer"))
        {
            return ServiceResult.Fail("Vui lòng chọn lý do phòng khám hủy hoặc khách yêu cầu hủy.");
        }

        var forfeit = reasonType == "no_show" ||
            appointment.Status == AppointmentStatus.Confirmed && reasonType == "customer" &&
            appointment.AppointmentDate.Date.Add(appointment.AppointmentTime) < now.AddHours(24);
        var newDepositStatus = appointment.DepositStatus;
        decimal refundAmount = 0;
        var mainDeposit = appointment.Deposits.SingleOrDefault(d =>
            d.Kind == DepositKind.Main && d.Status == DepositTransactionStatus.Completed);
        if (appointment.DepositStatus == DepositStatus.Paid && mainDeposit is null)
            return ServiceResult.Fail("Không tìm thấy giao dịch cọc chính.");
        if (appointment.DepositStatus == DepositStatus.Paid && mainDeposit is not null)
        {
            newDepositStatus = forfeit ? DepositStatus.Forfeited : DepositStatus.RefundPending;
            if (!forfeit)
            {
                refundAmount = mainDeposit.Amount;
                mainDeposit.RefundStatus = DepositRefundStatus.Pending;
                mainDeposit.RefundAmount = refundAmount;
            }
        }

        var originalStatus = appointment.Status;
        var originalDepositStatus = appointment.DepositStatus;
        var changed = await db.Appointments
            .Where(a => a.Id == id && a.Status == originalStatus && a.DepositStatus == originalDepositStatus)
            .ExecuteUpdateAsync(update => update
                .SetProperty(a => a.Status, AppointmentStatus.Cancelled)
                .SetProperty(a => a.CancelledBy, actor)
                .SetProperty(a => a.CancelReason, reason)
                .SetProperty(a => a.CancelReasonType, reasonType)
                .SetProperty(a => a.DepositStatus, newDepositStatus)
                .SetProperty(a => a.DepositRefundAmount, refundAmount));
        if (changed != 1) return ServiceResult.Fail("Lịch hẹn đã thay đổi, vui lòng tải lại.");

        foreach (var packageId in appointment.AppointmentServices
                     .Where(s => s.PetPackageId.HasValue)
                     .Select(s => s.PetPackageId!.Value).Distinct())
        {
            await db.PetPackages.Where(p => p.Id == packageId && p.UsedUses > 0)
                .ExecuteUpdateAsync(update => update.SetProperty(p => p.UsedUses, p => p.UsedUses - 1));
        }
        foreach (var deposit in appointment.Deposits.Where(d => d.Status == DepositTransactionStatus.Pending))
            deposit.Status = DepositTransactionStatus.Failed;
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        await emailService.SendAppointmentStatusChangedAsync(id);
        return ServiceResult.Ok();
    }

    public async Task ExpireAsync(CancellationToken cancellationToken)
    {
        var now = DateTime.Now;
        var candidates = await db.Appointments.AsNoTracking()
            .Where(a => a.Status == AppointmentStatus.Pending &&
                (a.DepositStatus == DepositStatus.Pending && a.DepositDueAt <= now ||
                 a.AppointmentDate <= now.Date))
            .Select(a => new { a.Id, a.AppointmentDate, a.AppointmentTime, a.DepositStatus, a.DepositDueAt })
            .ToListAsync(cancellationToken);
        foreach (var candidate in candidates.Where(a =>
                     a.DepositStatus == DepositStatus.Pending && a.DepositDueAt <= now ||
                     a.AppointmentDate.Date.Add(a.AppointmentTime) <= now))
        {
            var result = await CancelAsync(candidate.Id, 0, "Hệ thống", "", "clinic");
            if (!result.Success)
                logger.LogWarning("Không thể tự hủy lịch hẹn {AppointmentId}: {Error}", candidate.Id, result.Error);
            db.ChangeTracker.Clear();
        }
    }
}

public class AppointmentExpiryWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<AppointmentExpiryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<AppointmentLifecycleService>().ExpireAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Không thể xử lý lịch hẹn hết hạn.");
            }
            if (!await timer.WaitForNextTickAsync(stoppingToken)) break;
        }
    }
}
