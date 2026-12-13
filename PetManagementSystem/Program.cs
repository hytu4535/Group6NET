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
using PetManagementSystem.Hubs;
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
builder.Services.AddSingleton<ILostPetSightingEmailDispatcher, LostPetSightingEmailDispatcher>();

builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddSignalR();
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
        var isDevelopment = builder.Environment.IsDevelopment();
        options.ClientId = builder.Configuration["Authentication:Google:ClientId"] ?? string.Empty;
        options.ClientSecret = builder.Configuration["Authentication:Google:ClientSecret"] ?? string.Empty;
        options.CallbackPath = "/signin-google";
        options.CorrelationCookie.SecurePolicy = isDevelopment
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
        if (isDevelopment)
        {
            options.CorrelationCookie.SameSite = SameSiteMode.Lax;
        }
        options.Events.OnRemoteFailure = context =>
        {
            var logger = context.HttpContext.RequestServices
                .GetRequiredService<ILoggerFactory>()
                .CreateLogger("GoogleAuthentication");
            logger.LogWarning(context.Failure, "Google remote authentication failed.");
            context.HandleResponse();
            context.Response.Redirect("/Account/Login?googleError=1");
            return Task.CompletedTask;
        };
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
    options.AddPolicy("pet-sighting", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            $"{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}:{context.Request.Query["token"]}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromHours(1),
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
            "IF OBJECT_ID(N'dbo.pets', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.pets', N'is_lost') IS NULL ALTER TABLE dbo.pets ADD is_lost BIT NOT NULL CONSTRAINT DF_pets_is_lost DEFAULT 0; " +
            "IF OBJECT_ID(N'dbo.pets', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.pets', N'lost_since') IS NULL ALTER TABLE dbo.pets ADD lost_since DATETIME2 NULL; " +
            "IF OBJECT_ID(N'dbo.pets', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.pets', N'lost_note') IS NULL ALTER TABLE dbo.pets ADD lost_note NVARCHAR(500) NULL; " +
            "IF OBJECT_ID(N'dbo.pets', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.pets', N'share_contact_when_lost') IS NULL ALTER TABLE dbo.pets ADD share_contact_when_lost BIT NOT NULL CONSTRAINT DF_pets_share_contact_when_lost DEFAULT 0; " +
            "IF OBJECT_ID(N'dbo.pet_sightings', N'U') IS NULL AND OBJECT_ID(N'dbo.pets', N'U') IS NOT NULL CREATE TABLE dbo.pet_sightings (id INT IDENTITY(1,1) NOT NULL PRIMARY KEY, pet_id INT NOT NULL, latitude DECIMAL(9,6) NOT NULL, longitude DECIMAL(9,6) NOT NULL, message NVARCHAR(500) NOT NULL, finder_contact NVARCHAR(100) NULL, created_at DATETIME2 NOT NULL, is_read BIT NOT NULL CONSTRAINT DF_pet_sightings_is_read DEFAULT 0); " +
            "IF OBJECT_ID(N'dbo.pet_sightings', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_pet_sightings_pet_id' AND object_id = OBJECT_ID(N'dbo.pet_sightings')) CREATE INDEX IX_pet_sightings_pet_id ON dbo.pet_sightings(pet_id);");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[SETUP] Could not ensure lost pet schema: {ex.Message}");
    }

    try
    {
        dbContext.Database.ExecuteSqlRaw(
            "IF OBJECT_ID(N'dbo.notifications', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.notifications', N'pet_id') IS NULL " +
            "ALTER TABLE dbo.notifications ADD pet_id INT NULL; " +
            "IF OBJECT_ID(N'dbo.notifications', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_notifications_pet_id' AND object_id = OBJECT_ID(N'dbo.notifications')) " +
            "CREATE INDEX IX_notifications_pet_id ON dbo.notifications(pet_id);");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[SETUP] Could not ensure notification pet column: {ex.Message}");
    }

    try
    {
        dbContext.Database.ExecuteSqlRaw(
            "IF OBJECT_ID(N'dbo.pet_recognition_history', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.pet_recognition_history', N'user_id') IS NULL " +
            "ALTER TABLE dbo.pet_recognition_history ADD user_id INT NULL; " +
            "IF OBJECT_ID(N'dbo.pet_recognition_history', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_pet_recognition_history_user_id' AND object_id = OBJECT_ID(N'dbo.pet_recognition_history')) " +
            "CREATE INDEX IX_pet_recognition_history_user_id ON dbo.pet_recognition_history(user_id);");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[SETUP] Could not ensure pet recognition history user column: {ex.Message}");
    }

    try
    {
        dbContext.Database.ExecuteSqlRaw(
            "IF OBJECT_ID(N'dbo.pet_recognition_history', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.pet_recognition_history', N'staff_id') IS NOT NULL " +
            "ALTER TABLE dbo.pet_recognition_history ALTER COLUMN staff_id INT NULL;");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[SETUP] Could not make pet recognition history staff column nullable: {ex.Message}");
    }

    try
    {
        dbContext.Database.ExecuteSqlRaw(
            "IF OBJECT_ID(N'dbo.appointments', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.appointments', N'deposit_status') IS NULL " +
            "ALTER TABLE dbo.appointments ADD deposit_status TINYINT NOT NULL CONSTRAINT DF_appointments_deposit_status DEFAULT 0; " +
            "IF OBJECT_ID(N'dbo.appointments', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.appointments', N'deposit_due_at') IS NULL " +
            "ALTER TABLE dbo.appointments ADD deposit_due_at DATETIME2 NULL;");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[SETUP] Could not ensure appointment deposit columns: {ex.Message}");
    }

    try
    {
        dbContext.Database.ExecuteSqlRaw(
            "IF OBJECT_ID(N'dbo.cart_items', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.cart_items', N'product_id') IS NOT NULL " +
            "ALTER TABLE dbo.cart_items ALTER COLUMN product_id INT NULL; " +
            "IF OBJECT_ID(N'dbo.cart_items', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.cart_items', N'service_id') IS NULL " +
            "ALTER TABLE dbo.cart_items ADD service_id INT NULL; " +
            "IF OBJECT_ID(N'dbo.cart_items', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.cart_items', N'service_package_id') IS NULL " +
            "ALTER TABLE dbo.cart_items ADD service_package_id INT NULL; " +
            "IF OBJECT_ID(N'dbo.cart_items', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.cart_items', N'pet_id') IS NULL " +
            "ALTER TABLE dbo.cart_items ADD pet_id INT NULL; " +
            "IF OBJECT_ID(N'dbo.services', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.services', N'is_unavailable') IS NULL " +
            "ALTER TABLE dbo.services ADD is_unavailable BIT NOT NULL CONSTRAINT DF_services_is_unavailable DEFAULT 0; " +
            "IF OBJECT_ID(N'dbo.services', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.services', N'unavailable_at') IS NULL " +
            "ALTER TABLE dbo.services ADD unavailable_at DATETIME2 NULL; " +
            "IF OBJECT_ID(N'dbo.services', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.services', N'unavailable_by_user_id') IS NULL " +
            "ALTER TABLE dbo.services ADD unavailable_by_user_id INT NULL; " +
            "IF OBJECT_ID(N'dbo.services', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.services', N'unavailable_reason') IS NULL " +
            "ALTER TABLE dbo.services ADD unavailable_reason NVARCHAR(1000) NULL; " +
            "IF OBJECT_ID(N'dbo.service_packages', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.service_packages', N'usage_limit') IS NULL " +
            "ALTER TABLE dbo.service_packages ADD usage_limit INT NULL;");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[SETUP] Could not ensure service cart columns: {ex.Message}");
    }

    try
    {
        dbContext.Database.ExecuteSqlRaw(
            "IF OBJECT_ID(N'dbo.services', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.services', N'service_type') IS NULL " +
            "ALTER TABLE dbo.services ADD service_type TINYINT NOT NULL CONSTRAINT DF_services_service_type DEFAULT 1; " +
            "IF OBJECT_ID(N'dbo.appointments', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.appointments', N'duration_minutes') IS NULL " +
            "ALTER TABLE dbo.appointments ADD duration_minutes INT NOT NULL CONSTRAINT DF_appointments_duration_minutes DEFAULT 60; " +
            "IF OBJECT_ID(N'dbo.appointments', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.appointments', N'deposit_amount') IS NULL " +
            "ALTER TABLE dbo.appointments ADD deposit_amount DECIMAL(18,2) NOT NULL CONSTRAINT DF_appointments_deposit_amount DEFAULT 0; " +
            "IF OBJECT_ID(N'dbo.appointments', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.appointments', N'deposit_refund_amount') IS NULL " +
            "ALTER TABLE dbo.appointments ADD deposit_refund_amount DECIMAL(18,2) NOT NULL CONSTRAINT DF_appointments_deposit_refund_amount DEFAULT 0; " +
            "IF OBJECT_ID(N'dbo.appointments', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.appointments', N'service_total') IS NULL " +
            "ALTER TABLE dbo.appointments ADD service_total DECIMAL(18,2) NULL; " +
            "IF OBJECT_ID(N'dbo.appointments', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.appointments', N'remaining_amount') IS NULL " +
            "ALTER TABLE dbo.appointments ADD remaining_amount DECIMAL(18,2) NULL; " +
            "IF OBJECT_ID(N'dbo.appointments', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.appointments', N'settlement_method') IS NULL " +
            "ALTER TABLE dbo.appointments ADD settlement_method NVARCHAR(30) NULL; " +
            "IF OBJECT_ID(N'dbo.appointments', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.appointments', N'settled_by') IS NULL " +
            "ALTER TABLE dbo.appointments ADD settled_by INT NULL; " +
            "IF OBJECT_ID(N'dbo.appointments', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.appointments', N'settled_at') IS NULL " +
            "ALTER TABLE dbo.appointments ADD settled_at DATETIME2 NULL; " +
            "IF OBJECT_ID(N'dbo.appointments', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.appointments', N'cancelled_by') IS NULL " +
            "ALTER TABLE dbo.appointments ADD cancelled_by NVARCHAR(100) NULL; " +
            "IF OBJECT_ID(N'dbo.appointments', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.appointments', N'cancel_reason') IS NULL " +
            "ALTER TABLE dbo.appointments ADD cancel_reason NVARCHAR(1000) NULL; " +
            "IF OBJECT_ID(N'dbo.appointments', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.appointments', N'cancel_reason_type') IS NULL " +
            "ALTER TABLE dbo.appointments ADD cancel_reason_type NVARCHAR(30) NULL; " +
            "IF OBJECT_ID(N'dbo.appointments_services', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.appointments_services', N'price_at_booking') IS NULL " +
            "ALTER TABLE dbo.appointments_services ADD price_at_booking DECIMAL(10,2) NOT NULL CONSTRAINT DF_appointments_services_price_at_booking DEFAULT 0; " +
            "IF OBJECT_ID(N'dbo.appointments_services', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.appointments_services', N'pet_package_id') IS NULL " +
            "ALTER TABLE dbo.appointments_services ADD pet_package_id INT NULL;");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[SETUP] Could not ensure appointment columns: {ex.Message}");
    }

    try
    {
        dbContext.Database.ExecuteSqlRaw(
            "IF OBJECT_ID(N'dbo.pet_packages', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.pet_packages', N'order_item_id') IS NULL " +
            "ALTER TABLE dbo.pet_packages ADD order_item_id INT NULL; " +
            "IF OBJECT_ID(N'dbo.pet_packages', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.pet_packages', N'purchased_at') IS NULL " +
            "ALTER TABLE dbo.pet_packages ADD purchased_at DATETIME2 NULL; " +
            "IF OBJECT_ID(N'dbo.pet_packages', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.pet_packages', N'verified_purchase_date') IS NULL " +
            "ALTER TABLE dbo.pet_packages ADD verified_purchase_date DATE NULL; " +
            "IF OBJECT_ID(N'dbo.pet_packages', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.pet_packages', N'total_uses') IS NULL " +
            "ALTER TABLE dbo.pet_packages ADD total_uses INT NULL; " +
            "IF OBJECT_ID(N'dbo.pet_packages', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.pet_packages', N'used_uses') IS NULL " +
            "ALTER TABLE dbo.pet_packages ADD used_uses INT NOT NULL CONSTRAINT DF_pet_packages_used_uses DEFAULT 0; " +
            "IF OBJECT_ID(N'dbo.pet_packages', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.pet_packages', N'entitlement_snapshot_json') IS NULL " +
            "ALTER TABLE dbo.pet_packages ADD entitlement_snapshot_json NVARCHAR(MAX) NULL; " +
            "IF OBJECT_ID(N'dbo.pet_packages', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.pet_packages', N'entitlement_status') IS NULL " +
            "ALTER TABLE dbo.pet_packages ADD entitlement_status TINYINT NOT NULL CONSTRAINT DF_pet_packages_entitlement_status DEFAULT 0; " +
            "IF OBJECT_ID(N'dbo.pet_packages', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.pet_packages', N'entitlement_verification_note') IS NULL " +
            "ALTER TABLE dbo.pet_packages ADD entitlement_verification_note NVARCHAR(1000) NULL; " +
            "IF OBJECT_ID(N'dbo.pet_packages', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.pet_packages', N'entitlement_verified_at') IS NULL " +
            "ALTER TABLE dbo.pet_packages ADD entitlement_verified_at DATETIME2 NULL; " +
            "IF OBJECT_ID(N'dbo.pet_packages', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.pet_packages', N'entitlement_verified_by_user_id') IS NULL " +
            "ALTER TABLE dbo.pet_packages ADD entitlement_verified_by_user_id INT NULL; " +
            "IF OBJECT_ID(N'dbo.order_items', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.order_items', N'entitlement_snapshot_json') IS NULL " +
            "ALTER TABLE dbo.order_items ADD entitlement_snapshot_json NVARCHAR(MAX) NULL; " +
            "IF OBJECT_ID(N'dbo.order_items', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.order_items', N'entitlement_verification_note') IS NULL " +
            "ALTER TABLE dbo.order_items ADD entitlement_verification_note NVARCHAR(1000) NULL; " +
            "IF OBJECT_ID(N'dbo.order_items', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.order_items', N'entitlement_verified_at') IS NULL " +
            "ALTER TABLE dbo.order_items ADD entitlement_verified_at DATETIME2 NULL; " +
            "IF OBJECT_ID(N'dbo.order_items', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.order_items', N'entitlement_verified_by_user_id') IS NULL " +
            "ALTER TABLE dbo.order_items ADD entitlement_verified_by_user_id INT NULL; " +
            "IF OBJECT_ID(N'dbo.order_items', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.order_items', N'product_id') IS NOT NULL " +
            "ALTER TABLE dbo.order_items ALTER COLUMN product_id INT NULL; " +
            "IF OBJECT_ID(N'dbo.order_items', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.order_items', N'service_id') IS NULL " +
            "ALTER TABLE dbo.order_items ADD service_id INT NULL; " +
            "IF OBJECT_ID(N'dbo.order_items', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.order_items', N'service_package_id') IS NULL " +
            "ALTER TABLE dbo.order_items ADD service_package_id INT NULL; " +
            "IF OBJECT_ID(N'dbo.order_items', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.order_items', N'pet_id') IS NULL " +
            "ALTER TABLE dbo.order_items ADD pet_id INT NULL; " +
            "IF OBJECT_ID(N'dbo.order_items', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.order_items', N'item_name') IS NULL " +
            "ALTER TABLE dbo.order_items ADD item_name NVARCHAR(255) NULL;");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[SETUP] Could not ensure package entitlement columns: {ex.Message}");
    }

    try
    {
        dbContext.Database.ExecuteSqlRaw(
            "IF OBJECT_ID(N'dbo.service_availability_changes', N'U') IS NULL AND OBJECT_ID(N'dbo.services', N'U') IS NOT NULL " +
            "CREATE TABLE dbo.service_availability_changes (id INT IDENTITY(1,1) NOT NULL PRIMARY KEY, service_id INT NOT NULL, is_unavailable BIT NOT NULL, reason NVARCHAR(1000) NULL, changed_at DATETIME2 NOT NULL, changed_by_user_id INT NOT NULL); " +
            "IF OBJECT_ID(N'dbo.appointment_deposits', N'U') IS NULL AND OBJECT_ID(N'dbo.appointments', N'U') IS NOT NULL " +
            "CREATE TABLE dbo.appointment_deposits (id INT IDENTITY(1,1) NOT NULL PRIMARY KEY, appointment_id INT NOT NULL, amount DECIMAL(18,2) NOT NULL, method NVARCHAR(20) NOT NULL, status NVARCHAR(20) NOT NULL, kind NVARCHAR(20) NOT NULL, transaction_code NVARCHAR(100) NULL, created_at DATETIME2 NOT NULL, url_issued_at DATETIME2 NULL, paid_at DATETIME2 NULL, received_by INT NULL, note NVARCHAR(1000) NULL, refund_status NVARCHAR(20) NOT NULL, refund_amount DECIMAL(18,2) NOT NULL CONSTRAINT DF_appointment_deposits_refund_amount DEFAULT 0, refunded_by INT NULL, refunded_at DATETIME2 NULL, refund_reference NVARCHAR(255) NULL);");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[SETUP] Could not ensure appointment/service history tables: {ex.Message}");
    }

    try
    {
        dbContext.Database.ExecuteSqlRaw(
            "IF OBJECT_ID(N'dbo.legacy_purchase_reviews', N'U') IS NULL AND OBJECT_ID(N'dbo.order_items', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.pet_packages', N'U') IS NOT NULL " +
            "CREATE TABLE dbo.legacy_purchase_reviews (id INT IDENTITY(1,1) NOT NULL PRIMARY KEY, order_item_id INT NOT NULL, pet_package_id INT NOT NULL, same_purchase BIT NOT NULL, evidence_note NVARCHAR(1000) NOT NULL, reviewed_by_user_id INT NOT NULL, reviewed_at DATETIME2 NOT NULL); " +
            "IF OBJECT_ID(N'dbo.legacy_purchase_reviews', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_legacy_purchase_reviews_order_item_id_pet_package_id' AND object_id = OBJECT_ID(N'dbo.legacy_purchase_reviews')) " +
            "CREATE UNIQUE INDEX IX_legacy_purchase_reviews_order_item_id_pet_package_id ON dbo.legacy_purchase_reviews(order_item_id, pet_package_id); " +
            "IF OBJECT_ID(N'dbo.legacy_purchase_reviews', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_legacy_purchase_reviews_pet_package_id' AND object_id = OBJECT_ID(N'dbo.legacy_purchase_reviews')) " +
            "CREATE INDEX IX_legacy_purchase_reviews_pet_package_id ON dbo.legacy_purchase_reviews(pet_package_id);");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[SETUP] Could not ensure legacy purchase review table: {ex.Message}");
    }

    try
    {
        dbContext.Database.ExecuteSqlRaw(
            "IF OBJECT_ID(N'dbo.pet_package_entitlement_resolutions', N'U') IS NULL AND OBJECT_ID(N'dbo.pet_packages', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.services', N'U') IS NOT NULL " +
            "CREATE TABLE dbo.pet_package_entitlement_resolutions (id INT IDENTITY(1,1) NOT NULL PRIMARY KEY, pet_package_id INT NOT NULL, service_id INT NOT NULL, resolution_type VARCHAR(40) NOT NULL, details NVARCHAR(2000) NOT NULL, status TINYINT NOT NULL CONSTRAINT DF_pet_package_entitlement_resolutions_status DEFAULT 0, created_at DATETIME2 NOT NULL, created_by_user_id INT NOT NULL, confirmed_at DATETIME2 NULL, confirmed_by_user_id INT NULL, customer_consented_at DATETIME2 NULL, customer_consented_by_user_id INT NULL); " +
            "IF OBJECT_ID(N'dbo.pet_package_entitlement_resolutions', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_pet_package_entitlement_resolutions_service_id' AND object_id = OBJECT_ID(N'dbo.pet_package_entitlement_resolutions')) " +
            "CREATE INDEX IX_pet_package_entitlement_resolutions_service_id ON dbo.pet_package_entitlement_resolutions(service_id); " +
            "IF OBJECT_ID(N'dbo.pet_package_entitlement_resolutions', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_pet_package_entitlement_resolutions_pet_package_id_service_id' AND object_id = OBJECT_ID(N'dbo.pet_package_entitlement_resolutions')) " +
            "CREATE UNIQUE INDEX IX_pet_package_entitlement_resolutions_pet_package_id_service_id ON dbo.pet_package_entitlement_resolutions(pet_package_id, service_id) WHERE status IN (0, 1, 2); " +
            "IF OBJECT_ID(N'dbo.legacy_entitlement_verifications', N'U') IS NULL AND OBJECT_ID(N'dbo.pet_packages', N'U') IS NOT NULL " +
            "CREATE TABLE dbo.legacy_entitlement_verifications (id INT IDENTITY(1,1) NOT NULL PRIMARY KEY, pet_package_id INT NOT NULL, previous_total_uses INT NULL, previous_used_uses INT NOT NULL, verified_total_uses INT NULL, verified_used_uses INT NOT NULL, verified_purchase_date DATE NULL, evidence_note NVARCHAR(1000) NOT NULL, verified_by_user_id INT NOT NULL, verified_at DATETIME2 NOT NULL); " +
            "IF OBJECT_ID(N'dbo.legacy_entitlement_verifications', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_legacy_entitlement_verifications_pet_package_id' AND object_id = OBJECT_ID(N'dbo.legacy_entitlement_verifications')) " +
            "CREATE UNIQUE INDEX IX_legacy_entitlement_verifications_pet_package_id ON dbo.legacy_entitlement_verifications(pet_package_id);");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[SETUP] Could not ensure entitlement resolution tables: {ex.Message}");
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

    await DevelopmentDataSeeder.SeedStaffAsync(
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
app.MapHub<NotificationHub>("/hubs/notifications");
app.MapControllers();

app.Run();
