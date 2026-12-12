using Microsoft.EntityFrameworkCore;
using PetManagementSystem.Data;
using PetManagementSystem.Models;

namespace PetManagementSystem.Repositories;

public class NotificationRepository(
    AppDbContext dbContext,
    ILogger<NotificationRepository> logger) : INotificationRepository
{
    private static IQueryable<Notification> CustomerNotifications(AppDbContext context)
    {
        return context.Notifications
            .Where(notification => notification.User!.Role!.Name == "member"
                && (notification.AppointmentId == null || notification.AppointmentId == 0)
                && (notification.Type == "promotion" || notification.Type == "system" || notification.Type == "lost_pet"));
    }

    public async Task<List<Notification>> GetByUserIdAsync(int userId)
    {
        return await dbContext.Notifications
            .AsNoTracking()
            .Where(notification => notification.UserId == userId
                && (notification.AppointmentId == null || notification.AppointmentId == 0)
                && (notification.Type == "promotion" || notification.Type == "system" || notification.Type == "lost_pet"))
            .OrderByDescending(notification => notification.CreatedAt)
            .ThenByDescending(notification => notification.Id)
            .ToListAsync();
    }

    public async Task<PagedResult<Notification>> GetByUserIdPagedAsync(int userId, int page, int pageSize)
    {
        var query = dbContext.Notifications
            .AsNoTracking()
            .Where(notification => notification.UserId == userId
                && (notification.AppointmentId == null || notification.AppointmentId == 0)
                && (notification.Type == "promotion" || notification.Type == "system" || notification.Type == "lost_pet"));
        var totalItems = await query.CountAsync();
        var items = await query
            .OrderByDescending(notification => notification.CreatedAt)
            .ThenByDescending(notification => notification.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return new PagedResult<Notification>(items, totalItems, page, pageSize);
    }

    public async Task<List<Notification>> GetCustomerNotificationsAsync()
    {
        return await CustomerNotifications(dbContext)
            .AsNoTracking()
            .Include(notification => notification.User)
            .OrderByDescending(notification => notification.CreatedAt)
            .ThenByDescending(notification => notification.Id)
            .ToListAsync();
    }

    public async Task<PagedResult<Notification>> GetCustomerNotificationsPagedAsync(int page, int pageSize)
    {
        var query = CustomerNotifications(dbContext)
            .AsNoTracking()
            .Include(notification => notification.User);
        var totalItems = await query.CountAsync();
        var items = await query
            .OrderByDescending(notification => notification.CreatedAt)
            .ThenByDescending(notification => notification.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return new PagedResult<Notification>(items, totalItems, page, pageSize);
    }

    public Task<int> GetUnreadCountAsync(int userId)
    {
        return dbContext.Notifications
            .CountAsync(notification => notification.UserId == userId
                && !notification.IsRead
                && (notification.AppointmentId == null || notification.AppointmentId == 0)
                && (notification.Type == "promotion" || notification.Type == "system" || notification.Type == "lost_pet"));
    }

    public Task<int> GetCustomerUnreadCountAsync()
    {
        return CustomerNotifications(dbContext)
            .CountAsync(notification => !notification.IsRead);
    }

    public async Task AddAsync(Notification notification)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dbo.notifications (user_id, appointment_id, message, type, is_read, created_at)
            VALUES ({notification.UserId}, {notification.AppointmentId}, {notification.Message}, {notification.Type}, {notification.IsRead}, {notification.CreatedAt});
            """);

        if (notification.PetId.HasValue)
        {
            try
            {
                await dbContext.Database.ExecuteSqlInterpolatedAsync($"""
                    IF COL_LENGTH(N'dbo.notifications', N'pet_id') IS NOT NULL
                        UPDATE TOP (1) dbo.notifications
                        SET pet_id = {notification.PetId.Value}
                        WHERE user_id = {notification.UserId}
                            AND message = {notification.Message}
                            AND type = {notification.Type}
                            AND created_at = {notification.CreatedAt};
                    """);
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception,
                    "Đã lưu notification nhưng không cập nhật được PetId {PetId} cho UserId {UserId}.",
                    notification.PetId.Value, notification.UserId);
            }
        }
    }

    public async Task MarkAsReadAsync(int notificationId)
    {
        var notification = await dbContext.Notifications.FindAsync(notificationId);
        if (notification is null || notification.IsRead)
        {
            return;
        }

        notification.IsRead = true;
        await dbContext.SaveChangesAsync();
    }

    public async Task<bool> MarkAsReadAsync(int userId, int notificationId)
    {
        var notification = await dbContext.Notifications.FirstOrDefaultAsync(item =>
            item.Id == notificationId &&
            item.UserId == userId &&
            (item.AppointmentId == null || item.AppointmentId == 0) &&
            (item.Type == "promotion" || item.Type == "system" || item.Type == "lost_pet"));
        if (notification is null)
        {
            return false;
        }

        if (!notification.IsRead)
        {
            notification.IsRead = true;
            await dbContext.SaveChangesAsync();
        }
        return true;
    }

    public async Task MarkAllAsReadAsync(int userId)
    {
        var notifications = await dbContext.Notifications
            .Where(notification => notification.UserId == userId
                && !notification.IsRead
                && (notification.AppointmentId == null || notification.AppointmentId == 0)
                && (notification.Type == "promotion" || notification.Type == "system" || notification.Type == "lost_pet"))
            .ToListAsync();

        if (notifications.Count == 0)
        {
            return;
        }

        foreach (var notification in notifications)
        {
            notification.IsRead = true;
        }

        await dbContext.SaveChangesAsync();
    }

    public async Task MarkAllCustomerNotificationsAsReadAsync()
    {
        var notifications = await CustomerNotifications(dbContext)
            .Where(notification => !notification.IsRead)
            .ToListAsync();

        if (notifications.Count == 0)
        {
            return;
        }

        foreach (var notification in notifications)
        {
            notification.IsRead = true;
        }

        await dbContext.SaveChangesAsync();
    }
}
