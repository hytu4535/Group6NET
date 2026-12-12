using Microsoft.EntityFrameworkCore;
using PetManagementSystem.Models;

namespace PetManagementSystem.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    // Identity & System
    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<Staff> Staff => Set<Staff>();
    public DbSet<Veterinarian> Veterinarians => Set<Veterinarian>();

    // Services & Appointments (Kiên)
    public DbSet<Service> Services => Set<Service>();
    public DbSet<ServicePackage> ServicePackages => Set<ServicePackage>();
    public DbSet<ServicePackageService> ServicePackageServices => Set<ServicePackageService>();
    public DbSet<PetPackage> PetPackages => Set<PetPackage>();
    public DbSet<LegacyEntitlementVerification> LegacyEntitlementVerifications => Set<LegacyEntitlementVerification>();
    public DbSet<LegacyPurchaseReview> LegacyPurchaseReviews => Set<LegacyPurchaseReview>();
    public DbSet<ServiceAvailabilityChange> ServiceAvailabilityChanges => Set<ServiceAvailabilityChange>();
    public DbSet<PetPackageEntitlementResolution> PetPackageEntitlementResolutions => Set<PetPackageEntitlementResolution>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<AppointmentService> AppointmentServices => Set<AppointmentService>();
    public DbSet<AppointmentDeposit> AppointmentDeposits => Set<AppointmentDeposit>();
    public DbSet<PetHealthRecord> PetHealthRecords => Set<PetHealthRecord>();
    public DbSet<VaccinationRecord> VaccinationRecords => Set<VaccinationRecord>();
    public DbSet<MedicalPrescription> MedicalPrescriptions => Set<MedicalPrescription>();

    // Pets, Feedback, Notification & Chat (Hsang / Bạn)
    public DbSet<Pet> Pets => Set<Pet>();
    public DbSet<PetSighting> PetSightings => Set<PetSighting>();
    public DbSet<PetImage> PetImages => Set<PetImage>();
    public DbSet<PetRecognitionHistory> PetRecognitionHistories => Set<PetRecognitionHistory>();
    public DbSet<Feedback> Feedbacks => Set<Feedback>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<ChatConversation> ChatConversations => Set<ChatConversation>();

    // Commerce
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ImportReceipt> ImportReceipts => Set<ImportReceipt>();
    public DbSet<ImportDetail> ImportDetails => Set<ImportDetail>();
    public DbSet<Cart> Carts => Set<Cart>();
    public DbSet<CartItem> CartItems => Set<CartItem>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Invoice> Invoices => Set<Invoice>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("users");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.RoleId).HasColumnName("role_id");
            entity.Property(e => e.Username).HasColumnName("username").HasMaxLength(100).IsUnicode(true);
            entity.Property(e => e.PasswordHash).HasColumnName("password_hash").IsUnicode(true);
            entity.Property(e => e.FullName).HasColumnName("full_name").HasMaxLength(255).IsUnicode(true);
            entity.Property(e => e.Email).HasColumnName("email").HasMaxLength(255).IsUnicode(true);
            entity.Property(e => e.PhoneNumber).HasColumnName("phone_number").HasMaxLength(50).IsUnicode(true);
            entity.Property(e => e.Address).HasColumnName("address").IsUnicode(true);
            entity.Property(e => e.Status).HasColumnName("status").HasMaxLength(50).IsUnicode(true);
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");

            entity.HasOne(e => e.Role)
                .WithMany(r => r.Users)
                .HasForeignKey(e => e.RoleId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Role>(entity =>
        {
            entity.ToTable("roles");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(100).IsUnicode(true);
            entity.Property(e => e.Description).HasColumnName("description").IsUnicode(true);
            entity.Property(e => e.Status).HasColumnName("status").HasMaxLength(50).IsUnicode(true);
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
        });

        modelBuilder.Entity<Permission>(entity =>
        {
            entity.ToTable("permissions");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.Code).HasColumnName("code").HasMaxLength(100).IsUnicode(true);
            entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(150).IsUnicode(true);
            entity.Property(e => e.Description).HasColumnName("description").IsUnicode(true);
            entity.Property(e => e.Module).HasColumnName("module").HasMaxLength(100).IsUnicode(true);
            entity.Property(e => e.IsActive).HasColumnName("is_active");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
        });

        modelBuilder.Entity<RolePermission>(entity =>
        {
            entity.ToTable("role_permissions");
            entity.HasKey(e => new { e.RoleId, e.PermissionId });

            entity.Property(e => e.RoleId).HasColumnName("role_id");
            entity.Property(e => e.PermissionId).HasColumnName("permission_id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");

            entity.HasOne(e => e.Role)
                .WithMany(r => r.RolePermissions)
                .HasForeignKey(e => e.RoleId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Permission)
                .WithMany(p => p.RolePermissions)
                .HasForeignKey(e => e.PermissionId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Staff>(entity =>
        {
            entity.ToTable("staff");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.UserId).HasColumnName("user_id");
            entity.Property(e => e.Position).HasColumnName("position").HasMaxLength(150).IsUnicode(true);
            entity.Property(e => e.HireDate).HasColumnName("hire_date");
            entity.Property(e => e.Status).HasColumnName("status").HasMaxLength(50).IsUnicode(true);
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");

            entity.HasOne(e => e.User)
                .WithOne(u => u.Staff)
                .HasForeignKey<Staff>(e => e.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Veterinarian>(entity =>
        {
            entity.ToTable("veterinarians");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.UserId).HasColumnName("user_id");
            entity.Property(e => e.Specialty).HasColumnName("specialty").HasMaxLength(255).IsUnicode(true);
            entity.Property(e => e.LicenseNo).HasColumnName("license_no").HasMaxLength(100).IsUnicode(true);
            entity.Property(e => e.YearsOfExperience).HasColumnName("years_of_experience");
            entity.Property(e => e.Status).HasColumnName("status").HasMaxLength(50).IsUnicode(true);
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");

            entity.HasOne(e => e.User)
                .WithOne(u => u.Veterinarian)
                .HasForeignKey<Veterinarian>(e => e.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Cấu hình mảng Dịch vụ & Khám bệnh
        ConfigureServicesAndAppointments(modelBuilder);

        // Cấu hình mảng Thương mại & Khách hàng
        ConfigureCommerce(modelBuilder);

        // Cấu hình Pẻ & AI Recognition
        ConfigurePetAndRecognition(modelBuilder);
    }

    private static void ConfigureServicesAndAppointments(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Service>(entity =>
        {
            entity.ToTable("services");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(255).IsUnicode(true);
            entity.Property(e => e.Description).HasColumnName("description").IsUnicode(true);
            entity.Property(e => e.Price).HasColumnName("price").HasColumnType("decimal(10,2)");
            entity.Property(e => e.DurationMinutes).HasColumnName("duration_minutes");
            entity.Property(e => e.ServiceType).HasColumnName("service_type").HasDefaultValue(ServiceTypes.Medical);
            entity.Property(e => e.ImageUrl).HasColumnName("image_url");
            entity.Property(e => e.Status).HasColumnName("status");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.IsUnavailable).HasColumnName("is_unavailable").HasDefaultValue(false);
            entity.Property(e => e.UnavailableReason).HasColumnName("unavailable_reason").HasMaxLength(1000);
            entity.Property(e => e.UnavailableAt).HasColumnName("unavailable_at");
            entity.Property(e => e.UnavailableByUserId).HasColumnName("unavailable_by_user_id");
        });

        modelBuilder.Entity<ServicePackage>(entity =>
        {
            entity.ToTable("service_packages");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(255).IsUnicode(true);
            entity.Property(e => e.Description).HasColumnName("description").IsUnicode(true);
            entity.Property(e => e.Price).HasColumnName("price").HasColumnType("decimal(10,2)");
            entity.Property(e => e.DurationMinutes).HasColumnName("duration_minutes");
            entity.Property(e => e.Status).HasColumnName("status");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.ValidityDays).HasColumnName("validity_days");
            entity.Property(e => e.UsageLimit).HasColumnName("usage_limit");
        });

        modelBuilder.Entity<ServicePackageService>(entity =>
        {
            entity.ToTable("service_package_services");
            entity.HasKey(e => new { e.PackageId, e.ServiceId });
            entity.Property(e => e.PackageId).HasColumnName("package_id");
            entity.Property(e => e.ServiceId).HasColumnName("service_id");

            entity.HasOne(e => e.ServicePackage)
                .WithMany(p => p.ServicePackageServices)
                .HasForeignKey(e => e.PackageId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Service)
                .WithMany(s => s.ServicePackageServices)
                .HasForeignKey(e => e.ServiceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PetPackage>(entity =>
        {
            entity.ToTable("pet_packages", table => table.HasTrigger("TR_pet_packages_entitlement_immutable"));
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.PetId).HasColumnName("pet_id");
            entity.Property(e => e.PackageId).HasColumnName("package_id");
            entity.Property(e => e.PurchasedAt).HasColumnName("purchased_at");
            entity.Property(e => e.VerifiedPurchaseDate).HasColumnName("verified_purchase_date").HasColumnType("date");
            entity.Property(e => e.StartDate).HasColumnName("start_date").HasColumnType("date");
            entity.Property(e => e.EndDate).HasColumnName("end_date").HasColumnType("date");
            entity.Property(e => e.Status).HasColumnName("status");
            entity.Property(e => e.TotalUses).HasColumnName("total_uses");
            entity.Property(e => e.UsedUses).HasColumnName("used_uses").HasDefaultValue(0);
            entity.Property(e => e.OrderItemId).HasColumnName("order_item_id");
            entity.Property(e => e.EntitlementSnapshotJson).HasColumnName("entitlement_snapshot_json");
            entity.Property(e => e.EntitlementStatus).HasColumnName("entitlement_status").HasDefaultValue((byte)0);
            entity.Property(e => e.EntitlementVerificationNote).HasColumnName("entitlement_verification_note").HasMaxLength(1000);
            entity.Property(e => e.EntitlementVerifiedAt).HasColumnName("entitlement_verified_at");
            entity.Property(e => e.EntitlementVerifiedByUserId).HasColumnName("entitlement_verified_by_user_id");
            entity.HasIndex(e => e.OrderItemId).IsUnique();

            entity.HasOne(e => e.Pet)
                .WithMany(p => p.PetPackages)
                .HasForeignKey(e => e.PetId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.ServicePackage)
                .WithMany(sp => sp.PetPackages)
                .HasForeignKey(e => e.PackageId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.OrderItem)
                .WithOne(e => e.PetPackage)
                .HasForeignKey<PetPackage>(e => e.OrderItemId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<LegacyEntitlementVerification>(entity =>
        {
            entity.ToTable("legacy_entitlement_verifications", table => table.HasTrigger("TR_legacy_entitlement_verifications_immutable"));
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.PetPackageId).HasColumnName("pet_package_id");
            entity.Property(e => e.PreviousTotalUses).HasColumnName("previous_total_uses");
            entity.Property(e => e.PreviousUsedUses).HasColumnName("previous_used_uses");
            entity.Property(e => e.VerifiedTotalUses).HasColumnName("verified_total_uses");
            entity.Property(e => e.VerifiedUsedUses).HasColumnName("verified_used_uses");
            entity.Property(e => e.VerifiedPurchaseDate).HasColumnName("verified_purchase_date").HasColumnType("date");
            entity.Property(e => e.EvidenceNote).HasColumnName("evidence_note").HasMaxLength(1000).IsRequired();
            entity.Property(e => e.VerifiedByUserId).HasColumnName("verified_by_user_id");
            entity.Property(e => e.VerifiedAt).HasColumnName("verified_at");
            entity.HasIndex(e => e.PetPackageId).IsUnique();
            entity.HasOne(e => e.PetPackage).WithMany().HasForeignKey(e => e.PetPackageId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<LegacyPurchaseReview>(entity =>
        {
            entity.ToTable("legacy_purchase_reviews", table => table.HasTrigger("TR_legacy_purchase_reviews_immutable"));
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.OrderItemId).HasColumnName("order_item_id");
            entity.Property(e => e.PetPackageId).HasColumnName("pet_package_id");
            entity.Property(e => e.SamePurchase).HasColumnName("same_purchase");
            entity.Property(e => e.EvidenceNote).HasColumnName("evidence_note").HasMaxLength(1000).IsRequired();
            entity.Property(e => e.ReviewedByUserId).HasColumnName("reviewed_by_user_id");
            entity.Property(e => e.ReviewedAt).HasColumnName("reviewed_at");
            entity.HasIndex(e => new { e.OrderItemId, e.PetPackageId }).IsUnique();
            entity.HasOne(e => e.OrderItem).WithMany().HasForeignKey(e => e.OrderItemId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.PetPackage).WithMany().HasForeignKey(e => e.PetPackageId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ServiceAvailabilityChange>(entity =>
        {
            entity.ToTable("service_availability_changes");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.ServiceId).HasColumnName("service_id");
            entity.Property(e => e.IsUnavailable).HasColumnName("is_unavailable");
            entity.Property(e => e.Reason).HasColumnName("reason").HasMaxLength(1000);
            entity.Property(e => e.ChangedAt).HasColumnName("changed_at");
            entity.Property(e => e.ChangedByUserId).HasColumnName("changed_by_user_id");
            entity.HasOne(e => e.Service).WithMany(s => s.AvailabilityChanges)
                .HasForeignKey(e => e.ServiceId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.ChangedBy).WithMany()
                .HasForeignKey(e => e.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PetPackageEntitlementResolution>(entity =>
        {
            entity.ToTable("pet_package_entitlement_resolutions");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.PetPackageId).HasColumnName("pet_package_id");
            entity.Property(e => e.ServiceId).HasColumnName("service_id");
            entity.Property(e => e.ResolutionType).HasColumnName("resolution_type").HasMaxLength(40).IsUnicode(false);
            entity.Property(e => e.Details).HasColumnName("details").HasMaxLength(2000);
            entity.Property(e => e.Status).HasColumnName("status").HasDefaultValue((byte)0);
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.CreatedByUserId).HasColumnName("created_by_user_id");
            entity.Property(e => e.ConfirmedAt).HasColumnName("confirmed_at");
            entity.Property(e => e.ConfirmedByUserId).HasColumnName("confirmed_by_user_id");
            entity.Property(e => e.CustomerConsentedAt).HasColumnName("customer_consented_at");
            entity.Property(e => e.CustomerConsentedByUserId).HasColumnName("customer_consented_by_user_id");
            entity.HasOne(e => e.PetPackage).WithMany()
                .HasForeignKey(e => e.PetPackageId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Service).WithMany()
                .HasForeignKey(e => e.ServiceId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.PetPackageId, e.ServiceId })
                .IsUnique()
                .HasFilter("[status] IN (0, 1, 2)");
        });

        modelBuilder.Entity<Appointment>(entity =>
        {
            entity.ToTable("appointments");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.PetId).HasColumnName("pet_id");
            entity.Property(e => e.UserId).HasColumnName("user_id");
            entity.Property(e => e.VetId).HasColumnName("vet_id");
            entity.Property(e => e.AppointmentDate).HasColumnName("appointment_date").HasColumnType("date");
            entity.Property(e => e.AppointmentTime).HasColumnName("appointment_time");
            entity.Property(e => e.DurationMinutes).HasColumnName("duration_minutes").HasDefaultValue(60);
            entity.Property(e => e.Reason).HasColumnName("reason");
            entity.Property(e => e.Status).HasColumnName("status");
            entity.Property(e => e.DepositAmount).HasColumnName("deposit_amount").HasColumnType("decimal(18,2)").HasDefaultValue(0m);
            entity.Property(e => e.DepositStatus).HasColumnName("deposit_status").HasDefaultValue((byte)0);
            entity.Property(e => e.DepositDueAt).HasColumnName("deposit_due_at");
            entity.Property(e => e.DepositRefundAmount).HasColumnName("deposit_refund_amount").HasColumnType("decimal(18,2)").HasDefaultValue(0m);
            entity.Property(e => e.ServiceTotal).HasColumnName("service_total").HasColumnType("decimal(18,2)");
            entity.Property(e => e.RemainingAmount).HasColumnName("remaining_amount").HasColumnType("decimal(18,2)");
            entity.Property(e => e.SettlementMethod).HasColumnName("settlement_method").HasMaxLength(30);
            entity.Property(e => e.SettledBy).HasColumnName("settled_by");
            entity.Property(e => e.SettledAt).HasColumnName("settled_at");
            entity.Property(e => e.CancelledBy).HasColumnName("cancelled_by").HasMaxLength(100);
            entity.Property(e => e.CancelReason).HasColumnName("cancel_reason").HasMaxLength(1000);
            entity.Property(e => e.CancelReasonType).HasColumnName("cancel_reason_type").HasMaxLength(30);

            entity.HasOne(e => e.Pet)
                .WithMany()
                .HasForeignKey(e => e.PetId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.User)
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.Veterinarian)
                .WithMany()
                .HasForeignKey(e => e.VetId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<AppointmentDeposit>(entity =>
        {
            entity.ToTable("appointment_deposits");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.AppointmentId).HasColumnName("appointment_id");
            entity.Property(e => e.Amount).HasColumnName("amount").HasColumnType("decimal(18,2)");
            entity.Property(e => e.Method).HasColumnName("method").HasMaxLength(20).IsRequired();
            entity.Property(e => e.Status).HasColumnName("status").HasMaxLength(20).IsRequired();
            entity.Property(e => e.Kind).HasColumnName("kind").HasMaxLength(20).IsRequired();
            entity.Property(e => e.TransactionCode).HasColumnName("transaction_code").HasMaxLength(100);
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UrlIssuedAt).HasColumnName("url_issued_at");
            entity.Property(e => e.PaidAt).HasColumnName("paid_at");
            entity.Property(e => e.ReceivedBy).HasColumnName("received_by");
            entity.Property(e => e.Note).HasColumnName("note").HasMaxLength(1000);
            entity.Property(e => e.RefundStatus).HasColumnName("refund_status").HasMaxLength(20).IsRequired();
            entity.Property(e => e.RefundAmount).HasColumnName("refund_amount").HasColumnType("decimal(18,2)").HasDefaultValue(0m);
            entity.Property(e => e.RefundedBy).HasColumnName("refunded_by");
            entity.Property(e => e.RefundedAt).HasColumnName("refunded_at");
            entity.Property(e => e.RefundReference).HasColumnName("refund_reference").HasMaxLength(255);
            entity.HasIndex(e => e.TransactionCode).IsUnique().HasFilter("[transaction_code] IS NOT NULL");
            entity.HasOne(e => e.Appointment).WithMany(e => e.Deposits)
                .HasForeignKey(e => e.AppointmentId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AppointmentService>(entity =>
        {
            entity.ToTable("appointments_services");
            entity.HasKey(e => new { e.AppointmentId, e.ServiceId });
            entity.Property(e => e.AppointmentId).HasColumnName("appointment_id");
            entity.Property(e => e.ServiceId).HasColumnName("service_id");
            entity.Property(e => e.PriceAtBooking).HasColumnName("price_at_booking").HasColumnType("decimal(10,2)");
            entity.Property(e => e.PetPackageId).HasColumnName("pet_package_id");

            entity.HasOne(es => es.Appointment)
                .WithMany(a => a.AppointmentServices)
                .HasForeignKey(es => es.AppointmentId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(es => es.Service)
                .WithMany()
                .HasForeignKey(es => es.ServiceId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(es => es.PetPackage)
                .WithMany()
                .HasForeignKey(es => es.PetPackageId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PetHealthRecord>(entity =>
        {
            entity.ToTable("pet_health_records");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.PetId).HasColumnName("pet_id");
            entity.Property(e => e.AppointmentId).HasColumnName("appointment_id");
            entity.Property(e => e.VetId).HasColumnName("vet_id");
            entity.Property(e => e.WeightKg).HasColumnName("weight_kg").HasColumnType("decimal(5,2)");
            entity.Property(e => e.Temperature).HasColumnName("temperature").HasColumnType("decimal(4,1)");
            entity.Property(e => e.Diagnosis).HasColumnName("diagnosis");
            entity.Property(e => e.Treatment).HasColumnName("treatment");
            entity.Property(e => e.VisitDate).HasColumnName("visit_date").HasColumnType("date");

            entity.HasOne(e => e.Pet)
                .WithMany(p => p.PetHealthRecords)
                .HasForeignKey(e => e.PetId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.Veterinarian)
                .WithMany()
                .HasForeignKey(e => e.VetId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<VaccinationRecord>(entity =>
        {
            entity.ToTable("vaccination_records");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.PetId).HasColumnName("pet_id");
            entity.Property(e => e.VaccineName).HasColumnName("vaccine_name").HasMaxLength(150);
            entity.Property(e => e.BatchNumber).HasColumnName("batch_number").HasMaxLength(50);
            entity.Property(e => e.AdministeredDate).HasColumnName("administered_date").HasColumnType("date");
            entity.Property(e => e.NextDueDate).HasColumnName("next_due_date").HasColumnType("date");
            entity.Property(e => e.VetId).HasColumnName("vet_id");

            entity.HasOne(e => e.Pet)
                .WithMany(p => p.VaccinationRecords)
                .HasForeignKey(e => e.PetId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.Veterinarian)
                .WithMany()
                .HasForeignKey(e => e.VetId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<MedicalPrescription>(entity =>
        {
            entity.ToTable("medical_prescriptions");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.RecordId).HasColumnName("record_id");
            entity.Property(e => e.MedicationName).HasColumnName("medication_name").HasMaxLength(255).IsUnicode(true);
            entity.Property(e => e.Dosage).HasColumnName("dosage").HasMaxLength(100).IsUnicode(true);
            entity.Property(e => e.Frequency).HasColumnName("frequency").HasMaxLength(100).IsUnicode(true);
            entity.Property(e => e.DurationDays).HasColumnName("duration_days");

            entity.HasOne(e => e.PetHealthRecord)
                .WithMany(r => r.MedicalPrescriptions)
                .HasForeignKey(e => e.RecordId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static void ConfigureCommerce(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Category>(entity =>
        {
            entity.ToTable("categories");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.CategoryName).HasColumnName("category_name").HasMaxLength(100).IsUnicode(true);
            entity.Property(e => e.Description).HasColumnName("description").HasMaxLength(255).IsUnicode(true);
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
        });

        modelBuilder.Entity<Supplier>(entity =>
        {
            entity.ToTable("suppliers");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.SupplierName).HasColumnName("supplier_name").HasMaxLength(150).IsUnicode(true);
            entity.Property(e => e.Phone).HasColumnName("phone").HasMaxLength(15).IsUnicode(false);
            entity.Property(e => e.Email).HasColumnName("email").HasMaxLength(100).IsUnicode(false);
            entity.Property(e => e.Address).HasColumnName("address").HasMaxLength(255).IsUnicode(true);
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
        });

        modelBuilder.Entity<Product>(entity =>
        {
            entity.ToTable("products");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.CategoryId).HasColumnName("category_id");
            entity.Property(e => e.ProductName).HasColumnName("product_name").HasMaxLength(150).IsUnicode(true);
            entity.Property(e => e.Description).HasColumnName("description").IsUnicode(true);
            entity.Property(e => e.Unit).HasColumnName("unit").HasMaxLength(20).IsUnicode(true);
            entity.Property(e => e.ImportPrice).HasColumnName("import_price").HasPrecision(12, 2);
            entity.Property(e => e.SellPrice).HasColumnName("sell_price").HasPrecision(12, 2);
            entity.Property(e => e.StockQuantity).HasColumnName("stock_quantity");
            entity.Property(e => e.ImageUrl).HasColumnName("image_url").IsUnicode(false);
            entity.Property(e => e.Status).HasColumnName("status").HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");

            entity.HasOne(e => e.Category)
                .WithMany(c => c.Products)
                .HasForeignKey(e => e.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ImportReceipt>(entity =>
        {
            entity.ToTable("import_receipts");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.SupplierId).HasColumnName("supplier_id");
            entity.Property(e => e.EmployeeId).HasColumnName("employee_id");
            entity.Property(e => e.ReceiptDate).HasColumnName("receipt_date");
            entity.Property(e => e.TotalAmount).HasColumnName("total_amount").HasPrecision(14, 2);
            entity.Property(e => e.Note).HasColumnName("note").HasMaxLength(255).IsUnicode(true);

            entity.HasOne(e => e.Supplier)
                .WithMany(s => s.ImportReceipts)
                .HasForeignKey(e => e.SupplierId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.Employee)
                .WithMany()
                .HasForeignKey(e => e.EmployeeId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ImportDetail>(entity =>
        {
            entity.ToTable("import_details");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.ReceiptId).HasColumnName("receipt_id");
            entity.Property(e => e.ProductId).HasColumnName("product_id");
            entity.Property(e => e.Quantity).HasColumnName("quantity");
            entity.Property(e => e.ImportPrice).HasColumnName("import_price").HasPrecision(12, 2);
            entity.Property(e => e.Subtotal).HasColumnName("subtotal").HasPrecision(14, 2);
            entity.HasOne(e => e.Receipt)
                .WithMany(r => r.Details)
                .HasForeignKey(e => e.ReceiptId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Product)
                .WithMany()
                .HasForeignKey(e => e.ProductId)
                .OnDelete(DeleteBehavior.Restrict);

        });

        modelBuilder.Entity<Cart>(entity =>
        {
            entity.ToTable("carts");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.UserId).HasColumnName("user_id");
            entity.Property(e => e.Status).HasColumnName("status").HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");

            entity.HasOne(e => e.User)
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CartItem>(entity =>
        {
            entity.ToTable("cart_items");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.CartId).HasColumnName("cart_id");
            entity.Property(e => e.ProductId).HasColumnName("product_id");
            entity.Property(e => e.ServiceId).HasColumnName("service_id");
            entity.Property(e => e.ServicePackageId).HasColumnName("service_package_id");
            entity.Property(e => e.PetId).HasColumnName("pet_id");
            entity.Property(e => e.Quantity).HasColumnName("quantity");
            entity.Property(e => e.Price).HasColumnName("price").HasPrecision(12, 2);
            entity.HasIndex(e => new { e.CartId, e.ProductId })
                .IsUnique()
                .HasFilter("[product_id] IS NOT NULL");

            entity.HasOne(e => e.Cart)
                .WithMany(c => c.Items)
                .HasForeignKey(e => e.CartId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Product)
                .WithMany()
                .HasForeignKey(e => e.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Service).WithMany().HasForeignKey(e => e.ServiceId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.ServicePackage).WithMany().HasForeignKey(e => e.ServicePackageId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Pet).WithMany().HasForeignKey(e => e.PetId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Order>(entity =>
        {
            entity.ToTable("orders");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.UserId).HasColumnName("user_id");
            entity.Property(e => e.OrderDate).HasColumnName("order_date");
            entity.Property(e => e.ReceiverName).HasColumnName("receiver_name").HasMaxLength(150).IsUnicode(true);
            entity.Property(e => e.ReceiverEmail).HasColumnName("receiver_email").HasMaxLength(150).IsUnicode(true);
            entity.Property(e => e.ShippingAddress).HasColumnName("shipping_address").HasMaxLength(255).IsUnicode(true);
            entity.Property(e => e.Phone).HasColumnName("phone").HasMaxLength(15).IsUnicode(false);
            entity.Property(e => e.TotalAmount).HasColumnName("total_amount").HasPrecision(14, 2);
            entity.Property(e => e.Status).HasColumnName("status").HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.Note).HasColumnName("note").HasMaxLength(255).IsUnicode(true);

            entity.HasOne(e => e.User)
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<OrderItem>(entity =>
        {
            entity.ToTable("order_items", table => table.HasTrigger("TR_order_items_entitlement_immutable"));
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.OrderId).HasColumnName("order_id");
            entity.Property(e => e.ProductId).HasColumnName("product_id");
            entity.Property(e => e.ServiceId).HasColumnName("service_id");
            entity.Property(e => e.ServicePackageId).HasColumnName("service_package_id");
            entity.Property(e => e.PetId).HasColumnName("pet_id");
            entity.Property(e => e.ItemName).HasColumnName("item_name").HasMaxLength(255).IsRequired();
            entity.Property(e => e.Quantity).HasColumnName("quantity");
            entity.Property(e => e.Price).HasColumnName("price").HasPrecision(12, 2);
            entity.Property(e => e.Subtotal).HasColumnName("subtotal").HasPrecision(14, 2);
            entity.Property(e => e.EntitlementSnapshotJson).HasColumnName("entitlement_snapshot_json");
            entity.Property(e => e.EntitlementVerificationNote).HasColumnName("entitlement_verification_note").HasMaxLength(1000);
            entity.Property(e => e.EntitlementVerifiedAt).HasColumnName("entitlement_verified_at");
            entity.Property(e => e.EntitlementVerifiedByUserId).HasColumnName("entitlement_verified_by_user_id");
            entity.HasIndex(e => new { e.OrderId, e.ProductId })
                .IsUnique()
                .HasFilter("[product_id] IS NOT NULL");
            entity.HasIndex(e => e.OrderId);

            entity.HasOne(e => e.Order)
                .WithMany(o => o.Items)
                .HasForeignKey(e => e.OrderId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Product)
                .WithMany()
                .HasForeignKey(e => e.ProductId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.Service).WithMany().HasForeignKey(e => e.ServiceId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.ServicePackage).WithMany().HasForeignKey(e => e.ServicePackageId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Pet).WithMany().HasForeignKey(e => e.PetId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Payment>(entity =>
        {
            entity.ToTable("payments");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.OrderId).HasColumnName("order_id");
            entity.Property(e => e.PaymentMethod).HasColumnName("payment_method").HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.Amount).HasColumnName("amount").HasPrecision(14, 2);
            entity.Property(e => e.PaymentDate).HasColumnName("payment_date");
            entity.Property(e => e.Status).HasColumnName("status").HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.TransactionCode).HasColumnName("transaction_code").HasMaxLength(100).IsUnicode(false);

            entity.HasOne(e => e.Order)
                .WithMany(o => o.Payments)
                .HasForeignKey(e => e.OrderId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Invoice>(entity =>
        {
            entity.ToTable("invoices");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.OrderId).HasColumnName("order_id");
            entity.Property(e => e.InvoiceDate).HasColumnName("invoice_date");
            entity.Property(e => e.TotalAmount).HasColumnName("total_amount").HasPrecision(14, 2);
            entity.Property(e => e.TaxAmount).HasColumnName("tax_amount").HasPrecision(14, 2);
            entity.Property(e => e.IssuedBy).HasColumnName("issued_by");

            entity.HasOne(e => e.Order)
                .WithOne(o => o.Invoice)
                .HasForeignKey<Invoice>(e => e.OrderId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.IssuedByUser)
                .WithMany()
                .HasForeignKey(e => e.IssuedBy)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Pet>(entity =>
        {
            entity.ToTable("pets");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.UserId).HasColumnName("user_id");
            entity.Property(e => e.QrToken).HasColumnName("qr_token").HasMaxLength(100).IsUnicode(true);
            entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(100).IsUnicode(true);
            entity.Property(e => e.Species).HasColumnName("species").HasMaxLength(50).IsUnicode(true);
            entity.Property(e => e.Breed).HasColumnName("breed").HasMaxLength(80).IsUnicode(true);
            entity.Property(e => e.Gender).HasColumnName("gender").HasMaxLength(10).IsUnicode(true);
            entity.Property(e => e.WeightKg).HasColumnName("weight_kg").HasColumnType("decimal(5, 2)");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
            entity.Property(e => e.IsLost).HasColumnName("is_lost").HasDefaultValue(false);
            entity.Property(e => e.LostSince).HasColumnName("lost_since");
            entity.Property(e => e.LostNote).HasColumnName("lost_note").HasMaxLength(500).IsUnicode(true);
            entity.Property(e => e.ShareContactWhenLost).HasColumnName("share_contact_when_lost").HasDefaultValue(false);

            entity.HasIndex(e => e.QrToken).IsUnique();

            entity.HasOne(e => e.User)
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PetSighting>(entity =>
        {
            entity.ToTable("pet_sightings");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.PetId).HasColumnName("pet_id");
            entity.Property(e => e.Latitude).HasColumnName("latitude").HasColumnType("decimal(9,6)");
            entity.Property(e => e.Longitude).HasColumnName("longitude").HasColumnType("decimal(9,6)");
            entity.Property(e => e.Message).HasColumnName("message").HasMaxLength(500).IsUnicode(true).IsRequired();
            entity.Property(e => e.FinderContact).HasColumnName("finder_contact").HasMaxLength(100).IsUnicode(true);
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.IsRead).HasColumnName("is_read").HasDefaultValue(false);
            entity.HasOne(e => e.Pet).WithMany(p => p.PetSightings).HasForeignKey(e => e.PetId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PetImage>(entity =>
        {
            entity.ToTable("pet_images");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.PetId).HasColumnName("pet_id");
            entity.Property(e => e.ImageUrl).HasColumnName("image_url").HasMaxLength(500);
            entity.Property(e => e.IsAvatar).HasColumnName("is_avatar");
            entity.Property(e => e.UploadedAt).HasColumnName("uploaded_at");

            entity.HasOne(e => e.Pet)
                .WithMany(p => p.PetImages)
                .HasForeignKey(e => e.PetId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Feedback>(entity =>
        {
            entity.ToTable("feedbacks");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.UserId).HasColumnName("user_id");
            entity.Property(e => e.Comment).HasColumnName("comment").HasMaxLength(2000).IsUnicode(true);
            entity.Property(e => e.AdminReply).HasColumnName("admin_reply").HasMaxLength(2000).IsUnicode(true);
            entity.Property(e => e.Status).HasColumnName("status").HasMaxLength(20).IsUnicode(true);
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");

            entity.HasIndex(e => e.UserId);

            entity.HasOne(e => e.User)
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Cascade);

        });

        modelBuilder.Entity<Notification>(entity =>
        {
            entity.ToTable("notifications");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.UserId).HasColumnName("user_id");
            entity.Property(e => e.AppointmentId).HasColumnName("appointment_id");
            entity.Property(e => e.PetId).HasColumnName("pet_id");
            entity.Property(e => e.Message).HasColumnName("message").HasMaxLength(1000).IsUnicode(true);
            entity.Property(e => e.Type).HasColumnName("type").HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.IsRead).HasColumnName("is_read").HasDefaultValue(false);
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("GETDATE()");

            entity.HasIndex(e => e.UserId);

            entity.HasOne(e => e.User)
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Pet)
                .WithMany()
                .HasForeignKey(e => e.PetId)
                .OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<ChatConversation>(entity =>
        {
            entity.ToTable("chat_conversations");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.UserId).HasColumnName("user_id");
            entity.Property(e => e.Title).HasColumnName("title").HasMaxLength(255).IsUnicode(true);
            entity.Property(e => e.UserRequest).HasColumnName("user_request").IsUnicode(true);
            entity.Property(e => e.AiResponse).HasColumnName("ai_response").IsUnicode(true);
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("GETDATE()");

            entity.HasIndex(e => e.UserId);

            entity.HasOne(e => e.User)
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
    private static void ConfigurePetAndRecognition(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PetImage> (entity =>
        {
            entity.ToTable("pet_images");

            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id)
                .HasColumnName("id");

            entity.Property(e => e.PetId)
                .HasColumnName("pet_id");

            entity.Property(e => e.ImageUrl)
                .HasColumnName("image_url")
                .HasMaxLength(500)
                .IsRequired();

            entity.Property(e => e.IsAvatar)
            .HasColumnName("is_avatar");

            entity.Property(e => e.UploadedAt)
                .HasColumnName("uploaded_at");

            entity.HasOne(e => e.Pet)
                .WithMany(p => p.PetImages)
                .HasForeignKey(e => e.PetId)
                .OnDelete(DeleteBehavior.Cascade);    
        });

        modelBuilder.Entity<PetRecognitionHistory>(entity =>
        {
            entity.ToTable("pet_recognition_history");

            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id)
                .HasColumnName("id");

            entity.Property(e => e.StaffId)
                .HasColumnName("staff_id");

            entity.Property(e => e.UserId)
                .HasColumnName("user_id");

            entity.Property(e => e.ImageUrl)
                .HasColumnName("image_url")
                .HasMaxLength(500)
                .IsRequired();

            entity.Property(e => e.SelectedPetId)
                .HasColumnName("selected_pet_id");

            entity.Property(e => e.DetectedSpecies)
                .HasColumnName("detected_species")
                .HasMaxLength(50);

            entity.Property(e => e.DetectedBreed)
                .HasColumnName("detected_breed")
                .HasMaxLength(100);

            entity.Property(e => e.TopSimilarity)
                .HasColumnName("top_similarity")
                .HasColumnType("decimal(5,4)");

            entity.Property(e => e.ExecutionTimeMs)
                .HasColumnName("execution_time_ms");

            entity.Property(e => e.CreatedAt)
                .HasColumnName("created_at");

            entity.HasOne(e => e.Staff)
                .WithMany()
                .HasForeignKey(e => e.StaffId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.User)
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.SelectedPet)
                .WithMany()
                .HasForeignKey(e => e.SelectedPetId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
