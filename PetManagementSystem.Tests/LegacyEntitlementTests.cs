using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using PetManagementSystem.Controllers;
using PetManagementSystem.Data;
using PetManagementSystem.Helpers;
using PetManagementSystem.Models;
using PetManagementSystem.Services;
using PetManagementSystem.Repositories;
using PetManagementSystem.ViewModels.Appointment;
using Xunit;

namespace PetManagementSystem.Tests;

public sealed class AppointmentWorkingHoursTests
{
    [Fact]
    public void Slots_IncludeEveryHourlyStartOutsideLunch()
    {
        Assert.Equal(new[] { 8, 9, 10, 11, 14, 15, 16, 17, 18, 19, 20 },
            AppointmentSlotCatalog.All.Select(slot => (int)slot.Start.TotalHours));
    }

    [Theory]
    [InlineData(8, 240, true, null)]
    [InlineData(11, 60, true, null)]
    [InlineData(11, 61, false, "Vướng giờ nghỉ trưa")]
    [InlineData(11, 600, false, "Vướng giờ nghỉ trưa")]
    [InlineData(14, 420, true, null)]
    [InlineData(20, 60, true, null)]
    [InlineData(20, 61, false, "Vượt giờ đóng cửa")]
    [InlineData(12, 60, false, "Ngoài giờ làm việc")]
    [InlineData(21, 60, false, "Ngoài giờ làm việc")]
    [InlineData(8, 0, false, "Thời lượng dịch vụ không hợp lệ")]
    public void WorkingHours_RequireWholeAppointmentInsideOnePeriod(int hour, int duration, bool expected, string? error)
    {
        var start = TimeSpan.FromHours(hour);
        Assert.Equal(expected, AppointmentTimeRules.FitsWorkingHours(start, duration));
        Assert.Equal(error, AppointmentTimeRules.WorkingHoursError(start, duration));
    }

    [Fact]
    public void AdjacentAppointmentsDoNotOverlapAndPendingDepositHoldsSlotUntilDue()
    {
        Assert.False(AppointmentTimeRules.Overlaps(TimeSpan.FromHours(10), TimeSpan.FromHours(11),
            TimeSpan.FromHours(11), TimeSpan.FromHours(12)));
        Assert.True(AppointmentTimeRules.Overlaps(TimeSpan.FromHours(10), TimeSpan.FromHours(11),
            TimeSpan.FromMinutes(659), TimeSpan.FromHours(12)));
        var now = new DateTime(2026, 12, 12, 10, 0, 0);
        var appointment = new Appointment
        {
            Status = AppointmentStatus.Pending,
            DepositStatus = DepositStatus.Pending,
            DepositDueAt = now.AddMinutes(1)
        };
        Assert.True(AppointmentTimeRules.IsHoldingSlot(appointment, now));
        Assert.False(AppointmentTimeRules.IsHoldingSlot(appointment, now.AddMinutes(1)));
    }
}

public sealed class LegacyEntitlementTests
{
    [Fact]
    public async Task Reconciliation_RecordsEvidenceAndPreservesPreviousUsage()
    {
        await using var fixture = await Fixture.CreateAsync();
        var result = await fixture.ReconcileAsync(total: 10, used: 4);

        Assert.IsType<JsonResult>(result);
        fixture.Db.ChangeTracker.Clear();
        var package = await fixture.Db.PetPackages.SingleAsync();
        var audit = await fixture.Db.LegacyEntitlementVerifications.SingleAsync();
        Assert.Equal(10, package.TotalUses);
        Assert.Equal(4, package.UsedUses);
        Assert.Null(audit.PreviousTotalUses);
        Assert.Equal(0, audit.PreviousUsedUses);
        Assert.Equal(4, audit.VerifiedUsedUses);
        Assert.Null(package.VerifiedPurchaseDate);
        Assert.True(PackageEntitlementSnapshots.IsUsable(
            PackageEntitlementSnapshots.Deserialize(package.EntitlementSnapshotJson), package.PackageId));

        var repeated = await fixture.ReconcileAsync(total: 10, used: 4);
        Assert.IsType<BadRequestObjectResult>(repeated);
        Assert.Equal(1, await fixture.Db.LegacyEntitlementVerifications.CountAsync());
    }

    [Fact]
    public async Task Reconciliation_ExplicitUnlimitedEvidenceCreatesUsableSnapshot()
    {
        await using var fixture = await Fixture.CreateAsync();
        var result = await fixture.Controller.VerifyLegacyPetPackage(1, [1], "Document confirms unlimited", true,
            new DateTime(2026, 1, 1), new DateTime(2027, 1, 1), null, 0,
            "unlimited", null, 3, null, new() { [1] = "Original" },
            new() { [1] = ServiceTypes.Care }, new() { [1] = 30 });
        Assert.IsType<JsonResult>(result);
        fixture.Db.ChangeTracker.Clear();
        var package = await fixture.Db.PetPackages.SingleAsync();
        var snapshot = PackageEntitlementSnapshots.Deserialize(package.EntitlementSnapshotJson);
        Assert.True(PackageEntitlementSnapshots.IsUnlimited(snapshot));
        Assert.True(PackageEntitlementSnapshots.HasAvailableUses(package, snapshot));
        Assert.Equal(3, package.UsedUses);
        Assert.Equal("Document confirms unlimited", (await fixture.Db.LegacyEntitlementVerifications.SingleAsync()).EvidenceNote);
    }

    [Fact]
    public async Task StaleOrInvalidUsage_DoesNotChangePackageOrCreateAudit()
    {
        await using var fixture = await Fixture.CreateAsync();
        var result = await fixture.ReconcileAsync(total: 3, used: 4);
        Assert.IsType<BadRequestObjectResult>(result);

        var stale = await fixture.ReconcileAsync(total: 5, used: 1, expectedUsed: 2);
        Assert.IsType<ConflictObjectResult>(stale);
        fixture.Db.ChangeTracker.Clear();
        var package = await fixture.Db.PetPackages.SingleAsync();
        Assert.Equal(0, package.EntitlementStatus);
        Assert.Null(package.EntitlementSnapshotJson);
        Assert.Empty(await fixture.Db.LegacyEntitlementVerifications.ToListAsync());
    }

    [Fact]
    public async Task AuditFailure_RollsBackSnapshotAndUsage()
    {
        await using var fixture = await Fixture.CreateAsync();
        fixture.Db.LegacyEntitlementVerifications.Add(new LegacyEntitlementVerification
        {
            PetPackageId = 1, EvidenceNote = "Existing", VerifiedByUserId = 7
        });
        await fixture.Db.SaveChangesAsync();
        await Assert.ThrowsAsync<DbUpdateException>(() => fixture.ReconcileAsync(total: 10, used: 4));
        fixture.Db.ChangeTracker.Clear();
        var package = await fixture.Db.PetPackages.SingleAsync();
        Assert.Null(package.EntitlementSnapshotJson);
        Assert.Null(package.TotalUses);
        Assert.Equal(0, package.UsedUses);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    public async Task UnlinkedLegacy_BlocksActivationUntilAdminReviews(bool samePurchase, int expectedPackages)
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.CreatePaidOrderAsync();
        Assert.False(await fixture.Billing.EnsurePaidOrderFinalizedAsync(1));
        Assert.Equal(1, await fixture.Db.PetPackages.CountAsync());

        var result = await fixture.Controller.ReviewLegacyPurchase(1, 1, samePurchase, "Receipt 123");
        Assert.IsType<RedirectToActionResult>(result);
        fixture.Db.ChangeTracker.Clear();
        Assert.Equal(expectedPackages, await fixture.Db.PetPackages.CountAsync());
        Assert.True(await fixture.Billing.EnsurePaidOrderFinalizedAsync(1));
        Assert.Equal(expectedPackages, await fixture.Db.PetPackages.CountAsync());
        if (!samePurchase)
        {
            var activation = await fixture.Db.PetPackages.SingleAsync(package => package.OrderItemId == 1);
            Assert.Equal((await fixture.Db.Payments.SingleAsync()).PaymentDate.Date, activation.VerifiedPurchaseDate);
        }
        var review = await fixture.Db.LegacyPurchaseReviews.SingleAsync();
        Assert.Equal(samePurchase, review.SamePurchase);
        var legacy = await fixture.Db.PetPackages.SingleAsync(package => package.Id == 1);
        Assert.Equal(samePurchase ? 1 : null, legacy.OrderItemId);
        Assert.Equal(0, legacy.EntitlementStatus);
    }

    [Fact]
    public async Task ActivePackage_BlocksFinalizationUntilConflictIsResolvedAndRetried()
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.CreatePaidOrderAsync();
        var existing = await fixture.Db.PetPackages.SingleAsync();
        existing.Status = 1;
        await fixture.Db.SaveChangesAsync();
        await fixture.Controller.ReviewLegacyPurchase(1, 1, false, "Different receipt");
        fixture.Db.ChangeTracker.Clear();

        Assert.False(await fixture.Billing.EnsurePaidOrderFinalizedAsync(1));
        fixture.Db.ChangeTracker.Clear();
        Assert.Single(await fixture.Db.PetPackages.ToListAsync());
        Assert.Empty(await fixture.Db.Invoices.ToListAsync());
        Assert.Contains("[Combo chờ xử lý #1]", (await fixture.Db.Orders.SingleAsync()).Note);

        existing = await fixture.Db.PetPackages.SingleAsync();
        existing.Status = 0;
        await fixture.Db.SaveChangesAsync();
        await fixture.Controller.RetryComboActivation(1);
        fixture.Db.ChangeTracker.Clear();
        Assert.Equal(2, await fixture.Db.PetPackages.CountAsync());
        Assert.Equal("Đã kiểm tra quyền lợi và hóa đơn của đơn hàng.", fixture.Controller.TempData["Success"]);
        Assert.Single(await fixture.Db.Invoices.ToListAsync());
        Assert.True(await fixture.Billing.EnsurePaidOrderFinalizedAsync(1));
        Assert.Equal(2, await fixture.Db.PetPackages.CountAsync());
    }

    [Fact]
    public async Task ReferencedServiceAndCancelledAppointment_AreNotDeleted()
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.ReconcileAsync(total: 5, used: 2);
        await fixture.Controller.DeleteService(1);
        fixture.Db.ChangeTracker.Clear();
        Assert.Equal(0, (await fixture.Db.Services.SingleAsync()).Status);
        fixture.Db.Appointments.Add(new Appointment
        {
            Id = 1, PetId = 1, UserId = 1, AppointmentDate = DateTime.Today,
            AppointmentTime = TimeSpan.FromHours(9), Status = AppointmentStatus.Cancelled
        });
        fixture.Db.AppointmentServices.Add(new AppointmentService { AppointmentId = 1, ServiceId = 1, PetPackageId = 1 });
        await fixture.Db.SaveChangesAsync();
        await fixture.Controller.DeleteAppointment(1);
        fixture.Db.ChangeTracker.Clear();
        Assert.Equal(1, await fixture.Db.Appointments.CountAsync());
        Assert.Equal(1, await fixture.Db.AppointmentServices.CountAsync());
    }

    [Fact]
    public async Task OrderReconciliation_DoesNotOverwriteVerifiedPackageSnapshot()
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.ReconcileAsync(total: 5, used: 2);
        await fixture.CreatePaidOrderAsync();
        var package = await fixture.Db.PetPackages.SingleAsync();
        var item = await fixture.Db.OrderItems.SingleAsync();
        package.OrderItemId = item.Id;
        item.EntitlementSnapshotJson = null;
        await fixture.Db.SaveChangesAsync();
        var original = package.EntitlementSnapshotJson;
        fixture.Db.ChangeTracker.Clear();

        await fixture.Controller.VerifyLegacyComboOrderItem(1, [1], 30, 5, false, "Receipt 123",
            new() { [1] = "Different" }, new() { [1] = ServiceTypes.Care }, new() { [1] = 30 });
        fixture.Db.ChangeTracker.Clear();
        Assert.Null((await fixture.Db.OrderItems.SingleAsync()).EntitlementSnapshotJson);
        Assert.Equal(original, (await fixture.Db.PetPackages.SingleAsync()).EntitlementSnapshotJson);

        await fixture.Controller.VerifyLegacyComboOrderItem(1, [1], 30, 5, false, "Receipt 123",
            new() { [1] = "Original" }, new() { [1] = ServiceTypes.Care }, new() { [1] = 30 });
        fixture.Db.ChangeTracker.Clear();
        Assert.NotNull((await fixture.Db.OrderItems.SingleAsync()).EntitlementSnapshotJson);
        var verifiedPackage = await fixture.Db.PetPackages.SingleAsync();
        Assert.Equal(original, verifiedPackage.EntitlementSnapshotJson);
        Assert.Equal(2, verifiedPackage.UsedUses);
    }

    [Fact]
    public async Task Booking_LegacyPackageUsesCurrentServicesWithoutChangingUsage()
    {
        await using var fixture = await Fixture.CreateAsync();
        fixture.Db.Pets.Add(new Pet { Id = 1, UserId = 1, Name = "Pet", Species = "Dog", Gender = "Male", QrToken = "test" });
        await fixture.Db.SaveChangesAsync();
        await fixture.ReconcileAsync(total: 5, used: 4);
        fixture.Db.ChangeTracker.Clear();
        var mail = new TestEmailService();
        var lifecycle = new AppointmentLifecycleService(fixture.Db, mail, NullLogger<AppointmentLifecycleService>.Instance);
        var service = new AppointmentManagerService(fixture.Db, NullLogger<AppointmentManagerService>.Instance, mail, lifecycle);
        var input = new BookingInputModel
        {
            PetId = 1, ServiceIds = [1], UseCombo = true, SelectedPetPackageId = 1,
            AppointmentDate = DateTime.Today.AddDays(2), AppointmentTime = TimeSpan.FromHours(8)
        };
        var stored = await fixture.Db.PetPackages.SingleAsync();
        Assert.True(stored.StartDate <= input.AppointmentDate && stored.EndDate >= input.AppointmentDate);
        Assert.Equal(1, stored.EntitlementStatus);
        Assert.Equal(4, stored.UsedUses);
        Assert.Equal(5, stored.TotalUses);
        var booked = await service.CreateAppointmentAsync(1, input);
        Assert.True(booked.Success, booked.Error);
        Assert.Equal(60, booked.Data!.DurationMinutes);
        Assert.Null(booked.Data.VetId);
        Assert.Equal(0, booked.Data.AppointmentServices.Single().PriceAtBooking);
        fixture.Db.ChangeTracker.Clear();
        Assert.Equal(4, (await fixture.Db.PetPackages.SingleAsync()).UsedUses);

        input.AppointmentDate = input.AppointmentDate.AddDays(1);
        Assert.True((await service.CreateAppointmentAsync(1, input)).Success);
        var cancelled = await service.CancelAppointmentAsync(1, booked.Data.Id, "Changed plans", "User");
        Assert.True(cancelled.Success, cancelled.Error);
        fixture.Db.ChangeTracker.Clear();
        Assert.Equal(4, (await fixture.Db.PetPackages.SingleAsync()).UsedUses);
        Assert.Equal(2, await fixture.Db.Appointments.CountAsync());
    }

    [Fact]
    public async Task UnlimitedPurchase_RepeatedBookingsAndCancellationNeverChangeHistoricalUsedUses()
    {
        await using var fixture = await Fixture.CreateAsync();
        fixture.Db.Pets.Add(new Pet { Id = 1, UserId = 1, Name = "Pet", Species = "Dog", Gender = "Male", QrToken = "unlimited" });
        var catalog = await fixture.Db.ServicePackages.SingleAsync();
        catalog.UsageLimit = 1;
        var snapshot = PackageEntitlementSnapshots.CreateForPurchase(catalog,
            [new Service { Id = 1, Name = "Purchased", ServiceType = ServiceTypes.Care, DurationMinutes = 30 }], DateTime.Now, 100);
        Assert.Equal(PackageEntitlementSnapshots.Unlimited, snapshot.UsageType);
        Assert.Null(snapshot.TotalUses);
        var package = await fixture.Db.PetPackages.SingleAsync();
        package.EntitlementStatus = 1;
        package.EntitlementSnapshotJson = PackageEntitlementSnapshots.Serialize(snapshot);
        package.TotalUses = 1;
        package.UsedUses = 7;
        await fixture.Db.SaveChangesAsync();
        fixture.Db.ChangeTracker.Clear();

        var mail = new TestEmailService();
        var lifecycle = new AppointmentLifecycleService(fixture.Db, mail, NullLogger<AppointmentLifecycleService>.Instance);
        var manager = new AppointmentManagerService(fixture.Db, NullLogger<AppointmentManagerService>.Instance, mail, lifecycle);
        var input = new BookingInputModel { PetId = 1, ServiceIds = [1], UseCombo = true, SelectedPetPackageId = 1,
            AppointmentDate = DateTime.Today.AddDays(2), AppointmentTime = TimeSpan.FromHours(8) };
        var first = await manager.CreateAppointmentAsync(1, input);
        Assert.True(first.Success, first.Error);
        input.AppointmentDate = input.AppointmentDate.AddDays(1);
        var second = await manager.CreateAppointmentAsync(1, input);
        Assert.True(second.Success, second.Error);
        fixture.Db.ChangeTracker.Clear();
        Assert.Equal(7, (await fixture.Db.PetPackages.SingleAsync()).UsedUses);
        Assert.True((await manager.CancelAppointmentAsync(1, first.Data!.Id, "Changed", "User")).Success);
        Assert.True((await manager.CancelAppointmentAsync(1, second.Data!.Id, "Changed", "User")).Success);
        fixture.Db.ChangeTracker.Clear();
        Assert.Equal(7, (await fixture.Db.PetPackages.SingleAsync()).UsedUses);
    }

    [Fact]
    public void MissingUsageTypeAndNullLimit_IsNotInterpretedAsUnlimited()
    {
        var snapshot = new PackageEntitlementSnapshot { PackageId = 2,
            Services = [new PackageEntitlementServiceSnapshot { ServiceId = 1, Name = "Care", ServiceType = ServiceTypes.Care, DurationMinutes = 30 }] };
        var package = new PetPackage { PackageId = 2, EntitlementStatus = 1, TotalUses = null };
        Assert.False(PackageEntitlementSnapshots.IsUnlimited(snapshot));
        Assert.False(PackageEntitlementSnapshots.HasKnownTerms(package, snapshot));
        Assert.False(PackageEntitlementSnapshots.HasAvailableUses(package, snapshot));
    }

    [Fact]
    public async Task PurchaseConflict_BlocksAnyActiveSamePackageRegardlessOfOldUsage()
    {
        await using var fixture = await Fixture.CreateAsync();
        var rules = new PetPackageRules(fixture.Db);
        var package = await fixture.Db.PetPackages.SingleAsync();
        package.EndDate = DateTime.Today.AddDays(30);
        var catalog = await fixture.Db.ServicePackages.SingleAsync();
        var services = new[] { new Service { Id = 1, Name = "Care", ServiceType = ServiceTypes.Care, DurationMinutes = 30 } };
        var snapshot = PackageEntitlementSnapshots.CreateForPurchase(catalog, services, DateTime.Now, 100);
        package.EntitlementStatus = 1;
        package.TotalUses = 1;
        package.UsedUses = 5;
        package.EntitlementSnapshotJson = PackageEntitlementSnapshots.Serialize(snapshot);
        await fixture.Db.SaveChangesAsync();

        Assert.True(await rules.HasActiveSamePackageAsync(1, 2));
        Assert.Equal(package.EndDate, await rules.GetActiveSamePackageEndDateAsync(1, 2));

        snapshot.UsageType = null;
        snapshot.TotalUses = 1;
        package.EntitlementSnapshotJson = PackageEntitlementSnapshots.Serialize(snapshot);
        await fixture.Db.SaveChangesAsync();
        Assert.True(await rules.HasActiveSamePackageAsync(1, 2));
        Assert.Equal(package.EndDate, await rules.GetActiveSamePackageEndDateAsync(1, 2));

        snapshot.TotalUses = null;
        package.TotalUses = null;
        package.EntitlementSnapshotJson = PackageEntitlementSnapshots.Serialize(snapshot);
        await fixture.Db.SaveChangesAsync();
        Assert.True(await rules.HasActiveSamePackageAsync(1, 2));
        Assert.Contains("còn hiệu lực", await rules.GetSamePackageConflictMessageAsync(1, 2));
    }

    [Fact]
    public async Task PreviouslyCreatedOrder_PreservesLimitedSnapshotOnPaymentAndRetry()
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.CreatePaidOrderAsync();
        var item = await fixture.Db.OrderItems.SingleAsync();
        var oldSnapshot = PackageEntitlementSnapshots.Deserialize(item.EntitlementSnapshotJson)!;
        oldSnapshot.TotalUses = 5;
        item.EntitlementSnapshotJson = PackageEntitlementSnapshots.Serialize(oldSnapshot);
        var originalJson = item.EntitlementSnapshotJson;
        var payment = await fixture.Db.Payments.SingleAsync();
        payment.Status = PaymentStatuses.Pending;
        await fixture.Db.SaveChangesAsync();
        await fixture.Controller.ReviewLegacyPurchase(1, 1, false, "Different receipt");
        Assert.False(await fixture.Billing.EnsurePaidOrderFinalizedAsync(1));
        Assert.Single(await fixture.Db.PetPackages.ToListAsync());
        payment = await fixture.Db.Payments.SingleAsync();
        payment.Status = PaymentStatuses.Completed;
        await fixture.Db.SaveChangesAsync();
        Assert.True(await fixture.Billing.EnsurePaidOrderFinalizedAsync(1));
        Assert.True(await fixture.Billing.EnsurePaidOrderFinalizedAsync(1));
        fixture.Db.ChangeTracker.Clear();
        var activated = await fixture.Db.PetPackages.SingleAsync(p => p.OrderItemId == 1);
        Assert.Equal(originalJson, activated.EntitlementSnapshotJson);
        Assert.Equal(5, activated.TotalUses);
        Assert.Null(PackageEntitlementSnapshots.Deserialize(activated.EntitlementSnapshotJson)!.UsageType);
        Assert.Single(await fixture.Db.Invoices.ToListAsync());
    }

    [Fact]
    public async Task UnknownLegacyTerms_UseCurrentPackageWithoutVerification()
    {
        await using var fixture = await Fixture.CreateAsync();
        fixture.Db.Pets.Add(new Pet { Id = 1, UserId = 1, Name = "Pet", Species = "Dog", Gender = "Male", QrToken = "unknown" });
        var package = await fixture.Db.PetPackages.SingleAsync();
        package.EntitlementStatus = 1;
        package.EntitlementSnapshotJson = PackageEntitlementSnapshots.Serialize(new PackageEntitlementSnapshot
        {
            PackageId = 2,
            Services = [new PackageEntitlementServiceSnapshot { ServiceId = 1, Name = "Care", ServiceType = ServiceTypes.Care, DurationMinutes = 30 }]
        });
        await fixture.Db.SaveChangesAsync();
        fixture.Db.ChangeTracker.Clear();
        var mail = new TestEmailService();
        var lifecycle = new AppointmentLifecycleService(fixture.Db, mail, NullLogger<AppointmentLifecycleService>.Instance);
        var manager = new AppointmentManagerService(fixture.Db, NullLogger<AppointmentManagerService>.Instance, mail, lifecycle);
        var input = new BookingInputModel { PetId = 1, ServiceIds = [1], UseCombo = true, SelectedPetPackageId = 1,
            AppointmentDate = DateTime.Today.AddDays(2), AppointmentTime = TimeSpan.FromHours(8) };
        var result = await manager.CreateAppointmentAsync(1, input);
        Assert.True(result.Success, result.Error);
        Assert.Single(await fixture.Db.Appointments.ToListAsync());
        Assert.Equal(0, (await fixture.Db.PetPackages.SingleAsync()).UsedUses);
    }

    [Fact]
    public async Task ChangedCombo_UsesCurrentServicesForAdminCustomerAndBooking()
    {
        await using var fixture = await Fixture.CreateAsync();
        fixture.Db.Pets.Add(new Pet { Id = 1, UserId = 1, Name = "Pet", Species = "Dog", Gender = "Male", QrToken = "current" });
        var oldService = await fixture.Db.Services.SingleAsync();
        oldService.Price = 120000;
        fixture.Db.Services.Add(new Service { Id = 2, Name = "New care", ServiceType = ServiceTypes.Care, DurationMinutes = 30 });
        var package = await fixture.Db.PetPackages.SingleAsync();
        package.EntitlementStatus = 0;
        package.TotalUses = 1;
        package.UsedUses = 7;
        package.EntitlementSnapshotJson = PackageEntitlementSnapshots.Serialize(new PackageEntitlementSnapshot
        {
            PackageId = 2,
            Services = [new PackageEntitlementServiceSnapshot { ServiceId = 1, Name = "Old", ServiceType = ServiceTypes.Care, DurationMinutes = 30 }]
        });
        var originalSnapshot = package.EntitlementSnapshotJson;
        fixture.Db.ServicePackageServices.Remove(await fixture.Db.ServicePackageServices.SingleAsync());
        fixture.Db.ServicePackageServices.Add(new ServicePackageService { PackageId = 2, ServiceId = 2 });
        await fixture.Db.SaveChangesAsync();
        fixture.Db.ChangeTracker.Clear();

        var adminDetails = Assert.IsType<JsonResult>(await fixture.Controller.GetPetPackageDetails(1));
        var detailJson = JsonSerializer.SerializeToElement(adminDetails.Value);
        Assert.Equal(2, detailJson.GetProperty("services")[0].GetProperty("ServiceId").GetInt32());
        Assert.Equal("New care", detailJson.GetProperty("services")[0].GetProperty("name").GetString());

        var mail = new TestEmailService();
        var lifecycle = new AppointmentLifecycleService(fixture.Db, mail, NullLogger<AppointmentLifecycleService>.Instance);
        var manager = new AppointmentManagerService(fixture.Db, NullLogger<AppointmentManagerService>.Instance, mail, lifecycle);
        var customer = new AppointmentController(manager, fixture.Db, null!)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "1")], "test"))
                }
            }
        };
        var customerPackages = Assert.IsType<JsonResult>(await customer.GetActivePetPackage(1, DateTime.Today.AddDays(2)));
        var customerJson = JsonSerializer.SerializeToElement(customerPackages.Value).GetProperty("packages")[0];
        Assert.True(customerJson.GetProperty("canUse").GetBoolean());
        Assert.Equal(2, customerJson.GetProperty("serviceIds")[0].GetInt32());

        var input = new BookingInputModel { PetId = 1, ServiceIds = [1], UseCombo = true, SelectedPetPackageId = 1,
            AppointmentDate = DateTime.Today.AddDays(2), AppointmentTime = TimeSpan.FromHours(8) };
        Assert.False((await manager.CreateAppointmentAsync(1, input)).Success);
        input.ServiceIds = [1, 2];
        var booked = await manager.CreateAppointmentAsync(1, input);
        Assert.True(booked.Success, booked.Error);
        Assert.Equal(0, booked.Data!.AppointmentServices.Single(service => service.ServiceId == 2).PriceAtBooking);
        Assert.Equal(120000, booked.Data.AppointmentServices.Single(service => service.ServiceId == 1).PriceAtBooking);
        Assert.True((await manager.CancelAppointmentAsync(1, booked.Data.Id, "Changed", "User")).Success);
        fixture.Db.ChangeTracker.Clear();
        var unchanged = await fixture.Db.PetPackages.SingleAsync();
        Assert.Equal(7, unchanged.UsedUses);
        Assert.Equal(originalSnapshot, unchanged.EntitlementSnapshotJson);
    }

    [Fact]
    public async Task PaidOrderWithoutSnapshot_UsesConfiguredValidityAndRetryDoesNotDuplicate()
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.CreatePaidOrderAsync();
        var legacy = await fixture.Db.PetPackages.SingleAsync();
        fixture.Db.PetPackages.Remove(legacy);
        var item = await fixture.Db.OrderItems.SingleAsync();
        item.EntitlementSnapshotJson = null;
        await fixture.Db.SaveChangesAsync();

        Assert.True(await fixture.Billing.EnsurePaidOrderFinalizedAsync(1));
        Assert.True(await fixture.Billing.EnsurePaidOrderFinalizedAsync(1));
        fixture.Db.ChangeTracker.Clear();
        var package = await fixture.Db.PetPackages.SingleAsync();
        Assert.Equal(1, package.OrderItemId);
        Assert.Null(package.EntitlementSnapshotJson);
        Assert.Equal(30, (package.EndDate - package.StartDate).Days);
        Assert.Single(await fixture.Db.Invoices.ToListAsync());
    }

    [Fact]
    public async Task AdminCanAddDifferentComboButNotAnotherActiveCopy()
    {
        await using var fixture = await Fixture.CreateAsync();
        fixture.Db.ServicePackages.Add(new ServicePackage { Id = 3, Name = "Another", Price = 100, DurationMinutes = 30, ValidityDays = 30, Status = 1 });
        fixture.Db.ServicePackageServices.Add(new ServicePackageService { PackageId = 3, ServiceId = 1 });
        await fixture.Db.SaveChangesAsync();
        var newPackage = new PetPackage { PetId = 1, PackageId = 3, StartDate = DateTime.Today, EndDate = DateTime.Today.AddDays(30), Status = 1 };
        var added = Assert.IsType<JsonResult>(await fixture.Controller.SavePetPackage(newPackage));
        Assert.True(JsonSerializer.SerializeToElement(added.Value).GetProperty("success").GetBoolean());
        var duplicate = new PetPackage { PetId = 1, PackageId = 3, StartDate = DateTime.Today, EndDate = DateTime.Today.AddDays(30), Status = 1 };
        Assert.IsType<BadRequestObjectResult>(await fixture.Controller.SavePetPackage(duplicate));
        Assert.Equal(2, await fixture.Db.PetPackages.CountAsync());
    }

    [Fact]
    public async Task StaffBookingAndEdit_PreserveExistingCoverageAfterComboChanges()
    {
        await using var fixture = await Fixture.CreateAsync();
        fixture.Db.Pets.Add(new Pet { Id = 1, UserId = 1, Name = "Pet", Species = "Dog", Gender = "Male", QrToken = "staff" });
        var package = await fixture.Db.PetPackages.SingleAsync();
        package.UsedUses = 7;
        await fixture.Db.SaveChangesAsync();
        var input = new Appointment { PetId = 1, UserId = 1, AppointmentDate = DateTime.Today.AddDays(2), AppointmentTime = TimeSpan.FromHours(8) };
        var created = Assert.IsType<JsonResult>(await fixture.Controller.SaveAppointment(input, null, [1], petPackageId: 1));
        Assert.True(JsonSerializer.SerializeToElement(created.Value).GetProperty("success").GetBoolean());
        fixture.Db.ChangeTracker.Clear();
        var booking = await fixture.Db.Appointments.SingleAsync();
        var service = await fixture.Db.AppointmentServices.SingleAsync();
        Assert.Equal(1, service.PetPackageId);
        Assert.Equal(0, service.PriceAtBooking);
        Assert.Equal(7, (await fixture.Db.PetPackages.SingleAsync()).UsedUses);

        fixture.Db.ServicePackageServices.Remove(await fixture.Db.ServicePackageServices.SingleAsync());
        await fixture.Db.SaveChangesAsync();
        fixture.Db.ChangeTracker.Clear();
        var edit = new Appointment { Id = booking.Id, PetId = 1, UserId = 1,
            AppointmentDate = booking.AppointmentDate.AddDays(1), AppointmentTime = booking.AppointmentTime };
        var updated = Assert.IsType<JsonResult>(await fixture.Controller.SaveAppointment(edit, null, [1]));
        Assert.True(JsonSerializer.SerializeToElement(updated.Value).GetProperty("success").GetBoolean());
        fixture.Db.ChangeTracker.Clear();
        Assert.Equal(1, (await fixture.Db.AppointmentServices.SingleAsync()).PetPackageId);
        Assert.Equal(7, (await fixture.Db.PetPackages.SingleAsync()).UsedUses);
    }

    [Fact]
    public async Task UnlimitedPackage_OnlyCoversCurrentServicesAndRejectsWrongPetOrExpiredDate()
    {
        await using var fixture = await Fixture.CreateAsync();
        fixture.Db.Pets.Add(new Pet { Id = 1, UserId = 1, Name = "Pet", Species = "Dog", Gender = "Male", QrToken = "mixed" });
        fixture.Db.Pets.Add(new Pet { Id = 2, UserId = 1, Name = "Other", Species = "Dog", Gender = "Male", QrToken = "other" });
        fixture.Db.Services.Add(new Service { Id = 2, Name = "Retail", ServiceType = ServiceTypes.Care, DurationMinutes = 30, Price = 100000 });
        var catalog = await fixture.Db.ServicePackages.SingleAsync();
        var package = await fixture.Db.PetPackages.SingleAsync();
        package.EntitlementStatus = 1;
        package.EntitlementSnapshotJson = PackageEntitlementSnapshots.Serialize(PackageEntitlementSnapshots.CreateForPurchase(catalog,
            [new Service { Id = 1, Name = "Covered", ServiceType = ServiceTypes.Care, DurationMinutes = 30 }], DateTime.Now, 100));
        await fixture.Db.SaveChangesAsync();
        fixture.Db.ChangeTracker.Clear();
        var mail = new TestEmailService();
        var lifecycle = new AppointmentLifecycleService(fixture.Db, mail, NullLogger<AppointmentLifecycleService>.Instance);
        var manager = new AppointmentManagerService(fixture.Db, NullLogger<AppointmentManagerService>.Instance, mail, lifecycle);
        var input = new BookingInputModel { PetId = 2, ServiceIds = [1], UseCombo = true, SelectedPetPackageId = 1,
            AppointmentDate = DateTime.Today.AddDays(2), AppointmentTime = TimeSpan.FromHours(8) };
        Assert.False((await manager.CreateAppointmentAsync(1, input)).Success);
        input.PetId = 1;
        input.AppointmentDate = new DateTime(2027, 1, 2);
        Assert.False((await manager.CreateAppointmentAsync(1, input)).Success);
        input.AppointmentDate = DateTime.Today.AddDays(2);
        input.ServiceIds = [2];
        Assert.False((await manager.CreateAppointmentAsync(1, input)).Success);
        input.ServiceIds = [1, 2];
        var booked = await manager.CreateAppointmentAsync(1, input);
        Assert.True(booked.Success, booked.Error);
        Assert.Equal(0, booked.Data!.AppointmentServices.Single(s => s.ServiceId == 1).PriceAtBooking);
        Assert.Equal(100000, booked.Data.AppointmentServices.Single(s => s.ServiceId == 2).PriceAtBooking);
    }

    [Fact]
    public async Task InvoiceWriteFailure_CanBeRetriedWithoutDuplicatingPackage()
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.CreatePaidOrderAsync();
        await fixture.Db.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER test_fail_invoice BEFORE INSERT ON invoices BEGIN SELECT RAISE(FAIL, 'test failure'); END");
        await fixture.Controller.ReviewLegacyPurchase(1, 1, false, "Different receipt");
        fixture.Db.ChangeTracker.Clear();
        Assert.Equal(2, await fixture.Db.PetPackages.CountAsync());
        Assert.Empty(await fixture.Db.Invoices.ToListAsync());
        Assert.False(await fixture.Billing.EnsurePaidOrderFinalizedAsync(1));
        await fixture.Db.Database.ExecuteSqlRawAsync("DROP TRIGGER test_fail_invoice");
        Assert.True(await fixture.Billing.EnsurePaidOrderFinalizedAsync(1));
        Assert.True(await fixture.Billing.EnsurePaidOrderFinalizedAsync(1));
        fixture.Db.ChangeTracker.Clear();
        Assert.Equal(2, await fixture.Db.PetPackages.CountAsync());
        Assert.Single(await fixture.Db.Invoices.ToListAsync());
    }

    [Fact]
    public void Snapshot_UsesRecordedServiceDetailsAndRejectsUnknownDuration()
    {
        var snapshot = new PackageEntitlementSnapshot
        {
            PackageId = 2,
            Services = [new PackageEntitlementServiceSnapshot
            {
                ServiceId = 1, Name = "Original", ServiceType = ServiceTypes.Care, DurationMinutes = 30
            }]
        };
        var current = new Service { Id = 1, Name = "Changed", ServiceType = ServiceTypes.Medical, DurationMinutes = 90, Price = 100 };
        Assert.True(PackageEntitlementSnapshots.IsUsable(snapshot, 2));
        var covered = PackageEntitlementSnapshots.ApplyBenefit(current, snapshot.Services[0]);
        Assert.Equal("Original", covered.Name);
        Assert.Equal(ServiceTypes.Care, covered.ServiceType);
        Assert.Equal(30, covered.DurationMinutes);
        Assert.Equal("Changed", current.Name);
        snapshot.Services[0].DurationMinutes = 0;
        Assert.False(PackageEntitlementSnapshots.IsUsable(snapshot, 2));
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly SqliteConnection connection;
        public AppDbContext Db { get; }
        public AdminController Controller { get; }
        public OrderBillingService Billing { get; }
        private static readonly DateTime Start = new(2026, 1, 1);
        private static readonly DateTime End = new(2027, 1, 1);

        private Fixture(SqliteConnection connection, AppDbContext db)
        {
            this.connection = connection;
            Db = db;
            var http = new DefaultHttpContext();
            http.Request.Headers["X-Requested-With"] = "XMLHttpRequest";
            http.User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, "7"), new Claim(ClaimTypes.Role, "admin")], "test"));
            var rules = new PetPackageRules(db);
            Billing = new OrderBillingService(db, new OrderRepository(db), new InvoiceRepository(db, NullLogger<InvoiceRepository>.Instance),
                NullLogger<OrderBillingService>.Instance, rules);
            Controller = new AdminController(db, rules, null!, null!, null!, null!, null!,
                NullLogger<AdminController>.Instance, null!, null!, new AllowAuthorization(), Billing)
            {
                ControllerContext = new ControllerContext { HttpContext = http },
                TempData = new TempDataDictionary(http, new TestTempDataProvider())
            };
        }

        public static async Task<Fixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
            var db = new TestContext(options);
            await db.Database.EnsureCreatedAsync();
            await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys=OFF");
            db.Users.Add(new User { Id = 1, Username = "test", PasswordHash = "test" });
            db.Services.Add(new Service { Id = 1, Name = "Current", DurationMinutes = 60, ServiceType = ServiceTypes.Care });
            db.ServicePackages.Add(new ServicePackage { Id = 2, Name = "Package", Price = 100, DurationMinutes = 30, ValidityDays = 30 });
            db.ServicePackageServices.Add(new ServicePackageService { PackageId = 2, ServiceId = 1 });
            db.PetPackages.Add(new PetPackage { Id = 1, PetId = 1, PackageId = 2, StartDate = Start, EndDate = End, Status = 1 });
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            return new Fixture(connection, db);
        }

        public Task<IActionResult> ReconcileAsync(int total, int used, int expectedUsed = 0) =>
            Controller.VerifyLegacyPetPackage(1, [1], "Document 123", true, Start, End, null, expectedUsed,
                "finite", total, used, null, new() { [1] = "Original" },
                new() { [1] = ServiceTypes.Care }, new() { [1] = 30 });

        public async Task CreatePaidOrderAsync()
        {
            var legacy = await Db.PetPackages.SingleAsync();
            legacy.Status = 0;
            var package = await Db.ServicePackages.SingleAsync();
            var snapshot = PackageEntitlementSnapshots.Create(package,
                [new Service { Id = 1, Name = "Original", DurationMinutes = 30, ServiceType = ServiceTypes.Care }], DateTime.Now);
            Db.Orders.Add(new Order
            {
                Id = 1, UserId = 1, TotalAmount = 100, OrderDate = DateTime.Now,
                Items = [new OrderItem { Id = 1, PetId = 1, ServicePackageId = 2, ItemName = "Package",
                    Quantity = 1, Price = 100, Subtotal = 100, EntitlementSnapshotJson = PackageEntitlementSnapshots.Serialize(snapshot) }],
                Payments = [new Payment { Id = 1, Amount = 100, Status = "completed", PaymentDate = DateTime.Now, TransactionCode = "T1" }]
            });
            await Db.SaveChangesAsync();
            Db.ChangeTracker.Clear();
        }

        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await connection.DisposeAsync();
        }
    }

    private sealed class TestContext(DbContextOptions<AppDbContext> options) : AppDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            foreach (var entity in builder.Model.GetEntityTypes())
            foreach (var property in entity.GetProperties())
            {
                property.SetColumnType(null);
                property.SetDefaultValueSql(null);
            }
        }
    }

    private sealed class TestTempDataProvider : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private sealed class TestEmailService : IEmailService
    {
        public Task SendPasswordResetAsync(string recipientEmail, string resetLink) => Task.CompletedTask;
        public Task SendAppointmentCreatedAsync(int appointmentId) => Task.CompletedTask;
        public Task SendAppointmentStatusChangedAsync(int appointmentId) => Task.CompletedTask;
        public Task SendOrderCreatedAsync(int orderId) => Task.CompletedTask;
        public Task SendOrderStatusChangedAsync(int orderId) => Task.CompletedTask;
    }

    private sealed class AllowAuthorization : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, IEnumerable<IAuthorizationRequirement> requirements) =>
            Task.FromResult(AuthorizationResult.Success());
        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, string policyName) =>
            Task.FromResult(AuthorizationResult.Success());
    }
}
