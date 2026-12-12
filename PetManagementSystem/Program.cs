using System.Text.Json;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.FileProviders;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using PetManagementSystem.Data;
using PetManagementSystem.Filters;
using PetManagementSystem.Helpers;
using PetManagementSystem.Middleware;
using PetManagementSystem.Models;
using PetManagementSystem.Repositories;
using PetManagementSystem.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews()
    .AddJsonOptions(options => options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Pet Management System API",
        Version = "v1",
        Description = "API documentation for the Pet Management System."
    });
});

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' was not found.");

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(connectionString));

builder.Services.AddHttpContextAccessor();
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection("Email"));
builder.Services.AddScoped<IEmailService, SmtpEmailService>();

builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();

// Repositories
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<ICustomerRepository, CustomerRepository>();
builder.Services.AddScoped<IRoleRepository, RoleRepository>();
builder.Services.AddScoped<IPermissionRepository, PermissionRepository>();
builder.Services.AddScoped<IStaffRepository, StaffRepository>();
builder.Services.AddScoped<IVeterinarianRepository, VeterinarianRepository>();
builder.Services.AddScoped<IPetRepository, PetRepository>();
builder.Services.AddScoped<IFeedbackRepository, FeedbackRepository>();
builder.Services.AddScoped<INotificationRepository, NotificationRepository>();
builder.Services.AddScoped<IChatConversationRepository, ChatConversationRepository>();
builder.Services.AddScoped<IClientAiChatService, ClientAiChatService>();
builder.Services.AddScoped<IClientCartRepository, ClientCartRepository>();
builder.Services.AddScoped<IClientOrderRepository, ClientOrderRepository>();
builder.Services.AddScoped<IStorefrontRepository, StorefrontRepository>();

// Services
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<ICustomerService, CustomerService>();
builder.Services.AddScoped<IPetService, PetService>();
builder.Services.AddScoped<PetGalleryImageStorage>();
builder.Services.AddScoped<IAppointmentManagerService, AppointmentManagerService>();
builder.Services.AddScoped<AppointmentLifecycleService>();
builder.Services.AddHostedService<AppointmentExpiryWorker>();
builder.Services.AddScoped<IFeedbackService, FeedbackService>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<IChatConversationService, ChatConversationService>();
builder.Services.AddScoped<IPersonalAiContextService, PersonalAiContextService>();
builder.Services.AddScoped<IClientCartService, ClientCartService>();
builder.Services.AddScoped<PetPackageRules>();
builder.Services.AddScoped<IClientOrderService, ClientOrderService>();
builder.Services.AddScoped<IStorefrontService, StorefrontService>();
builder.Services.AddScoped<RecognitionImageStorage>();
builder.Services.AddScoped<ICheckoutService, CheckoutService>();

// Commerce
builder.Services.AddScoped<ICategoryRepository, CategoryRepository>();
builder.Services.AddScoped<ISupplierRepository, SupplierRepository>();
builder.Services.AddScoped<IProductRepository, ProductRepository>();
builder.Services.AddScoped<IImportReceiptRepository, ImportReceiptRepository>();
builder.Services.AddScoped<ICartRepository, CartRepository>();
builder.Services.AddScoped<IOrderRepository, OrderRepository>();
builder.Services.AddScoped<IPaymentRepository, PaymentRepository>();
builder.Services.AddScoped<IInvoiceRepository, InvoiceRepository>();

builder.Services.AddScoped<ICategoryService, CategoryService>();
builder.Services.AddScoped<ISupplierService, SupplierService>();
builder.Services.AddScoped<IProductImageStorage, ProductImageStorage>();
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<IImportReceiptService, ImportReceiptService>();
builder.Services.AddScoped<ICartService, CartService>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.Configure<PetManagementSystem.Helpers.VnPayOptions>(builder.Configuration.GetSection("VnPay"));
builder.Services.AddScoped<IVnPayService, VnPayService>();
builder.Services.AddScoped<IInvoiceService, InvoiceService>();

builder.Services.AddScoped<IOrderBillingService, OrderBillingService>();
builder.Services.AddScoped<IDashboardRepository, DashboardRepository>();
builder.Services.AddScoped<IDashboardService, DashboardService>();


builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Auth/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.Events.OnRedirectToLogin = async context =>
        {
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsJsonAsync(ApiResponse<object>.Fail("Vui lòng đăng nhập."));
                return;
            }
            context.Response.Redirect(context.RedirectUri);
        };
        options.Events.OnRedirectToAccessDenied = async context =>
        {
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(ApiResponse<object>.Fail("Bạn không có quyền thực hiện thao tác này."));
                return;
            }
            context.Response.Redirect(context.RedirectUri);
        };
    })
    .AddGoogle(options =>
    {
        options.ClientId = builder.Configuration["Authentication:Google:ClientId"] ?? string.Empty;
        options.ClientSecret = builder.Configuration["Authentication:Google:ClientSecret"] ?? string.Empty;
        options.CallbackPath = "/signin-google";
    });

builder.Services.AddAuthorization();
builder.Services.AddPermissionPolicies();
builder.Services.AddScoped<AdminAccessFilter>();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        await context.HttpContext.Response.WriteAsJsonAsync(
            ApiResponse<object>.Fail("Bạn đã gửi nhiều câu hỏi trong thời gian ngắn. Vui lòng thử lại sau."),
            cancellationToken);
    };
    options.AddPolicy("ai-chat", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.User.FindFirstValue(ClaimTypes.NameIdentifier) ??
                context.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});

builder.Services.AddHttpClient<IPetRecognitionService, PetRecognitionService>(
    (serviceProvider, client) =>
    {
        var configuration = serviceProvider
            .GetRequiredService<IConfiguration>();

        var baseUrl = configuration["AIService:BaseUrl"];

        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            throw new InvalidOperationException(
                "AIService:BaseUrl is not configured.");
        }

        client.BaseAddress = new Uri(baseUrl);
        client.Timeout = TimeSpan.FromSeconds(60);
    });

builder.Services.AddHttpClient<IPetGalleryAiClient, PetGalleryAiClient>(
    (serviceProvider, client) =>
    {
        var configuration = serviceProvider.GetRequiredService<IConfiguration>();
        var baseUrl = configuration["AIService:BaseUrl"];
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            throw new InvalidOperationException("AIService:BaseUrl is not configured.");
        }

        client.BaseAddress = new Uri(baseUrl);
        client.Timeout = TimeSpan.FromSeconds(60);

        var apiKey = configuration["AIService:ApiKey"] ?? configuration["PET_AI_API_KEY"];
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            client.DefaultRequestHeaders.Add("X-Pet-AI-Key", apiKey);
        }
    });

builder.Services.AddHttpClient<IChatCompletionService, HttpChatCompletionService>(
    (serviceProvider, client) =>
    {
        var configuration = serviceProvider.GetRequiredService<IConfiguration>();
        var timeoutSeconds = configuration.GetValue<int?>("AIChat:TimeoutSeconds") ?? 30;
        client.Timeout = TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 5, 120));
    });

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "Pet Management System API v1");
    });
}

using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

    // Đảm bảo bảng orders có cột thông tin người nhận (họ tên, email). Idempotent; tương đương Database/AddOrderReceiverInfo.sql.
    try
    {
        dbContext.Database.ExecuteSqlRaw(
            "IF COL_LENGTH('dbo.orders', 'receiver_name') IS NULL ALTER TABLE dbo.orders ADD receiver_name NVARCHAR(150) NULL; " +
            "IF COL_LENGTH('dbo.orders', 'receiver_email') IS NULL ALTER TABLE dbo.orders ADD receiver_email NVARCHAR(150) NULL;");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[SETUP] Could not ensure orders receiver columns: {ex.Message}");
    }

    try
    {
        dbContext.Database.ExecuteSqlRaw(
            "IF OBJECT_ID(N'dbo.feedbacks', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.feedbacks', N'admin_reply') IS NULL " +
            "ALTER TABLE dbo.feedbacks ADD admin_reply NVARCHAR(2000) NULL;");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[SETUP] Could not ensure feedback admin reply column: {ex.Message}");
    }

    var passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
    var depositPermissionCodes = new[] { "appointments.refund-deposit", "appointments.edit-paid-services" };
    var existingDepositPermissionCodes = dbContext.Permissions
        .Where(permission => depositPermissionCodes.Contains(permission.Code))
        .Select(permission => permission.Code)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);
    var permissionsCreatedAt = DateTime.UtcNow;
    foreach (var code in depositPermissionCodes.Where(code => !existingDepositPermissionCodes.Contains(code)))
    {
        dbContext.Permissions.Add(new Permission
        {
            Code = code,
            Name = code == "appointments.refund-deposit" ? "Xác nhận hoàn cọc lịch hẹn" : "Sửa dịch vụ của lịch đã cọc",
            Description = code == "appointments.refund-deposit"
                ? "Xác nhận đã hoàn tiền cọc lịch hẹn cho khách hàng."
                : "Thay đổi danh sách dịch vụ của lịch hẹn đã nhận cọc.",
            Module = "appointments",
            IsActive = true,
            CreatedAt = permissionsCreatedAt,
            UpdatedAt = permissionsCreatedAt
        });
    }
    dbContext.SaveChanges();

    var adminRole = dbContext.Roles
        .Include(role => role.RolePermissions)
        .FirstOrDefault(role => role.Name.ToLower() == "admin" && role.Status == "active");
    if (adminRole != null)
    {
        var permissionIds = dbContext.Permissions.Select(permission => permission.Id).ToList();
        var assignedPermissionIds = adminRole.RolePermissions.Select(rolePermission => rolePermission.PermissionId).ToHashSet();
        var missingRolePermissions = permissionIds
            .Where(permissionId => !assignedPermissionIds.Contains(permissionId))
            .Select(permissionId => new RolePermission
            {
                RoleId = adminRole.Id,
                PermissionId = permissionId,
                CreatedAt = DateTime.UtcNow
            })
            .ToList();

        if (missingRolePermissions.Count > 0)
        {
            dbContext.RolePermissions.AddRange(missingRolePermissions);
            dbContext.SaveChanges();
            Console.WriteLine($"[SETUP] Granted admin role {missingRolePermissions.Count} additional permissions.");
        }
    }

    await DevelopmentDataSeeder.SeedVeterinariansAsync(
        dbContext,
        passwordHasher,
        app.Environment);
}

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseStaticFiles();
var petGalleryDirectory = Path.GetFullPath(
    Path.Combine(app.Environment.ContentRootPath, "..", "Storage", "gallery"));
Directory.CreateDirectory(petGalleryDirectory);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(petGalleryDirectory),
    RequestPath = "/gallery"
});

app.UseRouting();
app.UseAuthentication();
app.UseRateLimiter();
app.UseMiddleware<AuditUserActionMiddleware>();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Auth}/{action=UserLogin}/{id?}");
app.MapControllers();

app.Run();
