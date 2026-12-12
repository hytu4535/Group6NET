using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using PetManagementSystem.Data;
using PetManagementSystem.Models;
using PetManagementSystem.Repositories;
using PetManagementSystem.Services;
using PetManagementSystem.ViewModels;
using PetManagementSystem.ViewModels.Appointment;
using PetManagementSystem.ViewModels.Pets;
using System.Security.Claims;
using System.Linq;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace PetManagementSystem.Controllers
{
    public class AccountController : Controller
    {
        private readonly IAuthService _authService;
        private readonly IUserRepository _userRepository;
        private readonly IDataProtectionProvider _dataProtectionProvider;
        private readonly IPasswordHasher<User> _passwordHasher;
        private readonly ILogger<AccountController> _logger;
        private readonly AppDbContext _dbContext;
        private readonly IRoleRepository _roleRepository;
        private readonly IEmailService _emailService;

        public AccountController(IAuthService authService, IUserRepository userRepository, IDataProtectionProvider dataProtectionProvider, IPasswordHasher<User> passwordHasher, ILogger<AccountController> logger, AppDbContext dbContext, IRoleRepository roleRepository, IEmailService emailService)
        {
            _authService = authService;
            _userRepository = userRepository;
            _dataProtectionProvider = dataProtectionProvider;
            _passwordHasher = passwordHasher;
            _logger = logger;
            _dbContext = dbContext;
            _roleRepository = roleRepository;
            _emailService = emailService;
        }

        private JsonResult JsonResponse(bool success, string message = "", object? data = null, IEnumerable<string>? errors = null)
        {
            return new JsonResult(new
            {
                success,
                message,
                data,
                errors = errors ?? Array.Empty<string>()
            });
        }

        private List<string> GetModelStateErrors()
        {
            return ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .ToList();
        }

        [AllowAnonymous]
        [HttpGet("/Account/Login")]
        public IActionResult Login(string? returnUrl = null, string? googleError = null)
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
                {
                    return LocalRedirect(returnUrl);
                }
                return RedirectToAction("Index", "Home");
            }

            if (!string.IsNullOrWhiteSpace(googleError))
            {
                TempData["InfoMessage"] = "Đăng nhập Google thất bại hoặc đã hết phiên xác thực. Vui lòng thử lại.";
            }

            ViewData["ReturnUrl"] = returnUrl;
            return View(new LoginViewModel());
        }

        [AllowAnonymous]
        [HttpGet("/Account/GoogleLogin")]
        public IActionResult GoogleLogin(string? returnUrl = null)
        {
            var redirectUrl = Url.Action(nameof(GoogleCallback), "Account", new { returnUrl });
            return Challenge(new AuthenticationProperties { RedirectUri = redirectUrl }, "Google");
        }

        [AllowAnonymous]
        [HttpGet("/Account/GoogleCallback")]
        public async Task<IActionResult> GoogleCallback(string? returnUrl = null)
        {
            var googlePrincipal = HttpContext.User;
            if (googlePrincipal.Identity?.IsAuthenticated != true)
            {
                TempData["InfoMessage"] = "Đăng nhập Google thất bại hoặc đã bị hủy.";
                return RedirectToAction(nameof(Login));
            }

            var email = googlePrincipal.FindFirstValue(ClaimTypes.Email)?.Trim();
            var fullName = googlePrincipal.FindFirstValue(ClaimTypes.Name)?.Trim();
            if (string.IsNullOrWhiteSpace(email))
            {
                TempData["InfoMessage"] = "Google không cung cấp email để tạo tài khoản.";
                return RedirectToAction(nameof(Login));
            }

            var user = await _userRepository.GetByEmailAsync(email);
            if (user is not null)
            {
                if (!string.Equals(user.Role?.Name?.Trim(), "member", StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(user.Status, "active", StringComparison.OrdinalIgnoreCase))
                {
                    TempData["InfoMessage"] = "Email này không thể đăng nhập bằng tài khoản khách hàng.";
                    return RedirectToAction(nameof(Login));
                }
            }
            else
            {
                var memberRole = await _roleRepository.GetByNameAsync("member")
                    ?? await _roleRepository.GetByNameAsync("Member");
                if (memberRole is null)
                {
                    TempData["InfoMessage"] = "Không tìm thấy role khách hàng để tạo tài khoản.";
                    return RedirectToAction(nameof(Login));
                }

                var usernameBase = email.Split('@')[0];
                var username = usernameBase;
                var suffix = 1;
                while (await _userRepository.ExistsUsernameAsync(username))
                {
                    username = $"{usernameBase}{suffix++}";
                }

                user = new User
                {
                    RoleId = memberRole.Id,
                    Username = username,
                    FullName = string.IsNullOrWhiteSpace(fullName) ? username : fullName,
                    Email = email,
                    Status = "active",
                    CreatedAt = DateTime.UtcNow,
                    PasswordHash = Guid.NewGuid().ToString("N")
                };
                await _userRepository.AddAsync(user);
            }

            user = await _userRepository.GetUserWithRoleAndPermissionsAsync(user.Username) ?? user;
            var principal = await _authService.BuildClaimsPrincipalAsync(user);
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);

            return !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
                ? LocalRedirect(returnUrl)
                : RedirectToAction("Index", "Home");
        }

        [AllowAnonymous]
        [HttpPost("/Account/Login")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
        {
            if (!ModelState.IsValid)
            {
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return JsonResponse(false, "Có lỗi trong dữ liệu nhập.", null, GetModelStateErrors());
                }
                return View(model);
            }

            var success = await _authService.LoginAsync(model.Username, model.Password);
            if (!success)
            {
                ModelState.AddModelError(string.Empty, "Sai tên đăng nhập hoặc mật khẩu");
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return JsonResponse(false, "Sai tên đăng nhập hoặc mật khẩu", null, GetModelStateErrors());
                }
                return View(model);
            }

            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return JsonResponse(true, "Đăng nhập thành công.", new { returnUrl });
                }
                return LocalRedirect(returnUrl);
            }

            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return JsonResponse(true, "Đăng nhập thành công.", new { redirectUrl = Url.Action("Index", "Home") });
            }
            return RedirectToAction("Index", "Home");
        }

        [AllowAnonymous]
        [HttpGet("/Account/Register")]
        public IActionResult Register()
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                return RedirectToAction("Index", "Home");
            }
            return View(new RegisterViewModel());
        }

        [AllowAnonymous]
        [HttpPost("/Account/Register")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            if (!ModelState.IsValid)
            {
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return JsonResponse(false, "Có lỗi trong dữ liệu nhập.", null, GetModelStateErrors());
                }
                return View(model);
            }

            var result = await _authService.RegisterAsync(model.Username, model.Password, model.FullName, model.Email, model.Phone);
            if (!result.Success)
            {
                ModelState.AddModelError(string.Empty, result.ErrorMessage);
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return JsonResponse(false, result.ErrorMessage, null, GetModelStateErrors());
                }
                return View(model);
            }

            TempData["SuccessMessage"] = "Đăng ký thành công. Vui lòng đăng nhập.";
            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return JsonResponse(true, "Đăng ký thành công.", new { redirectUrl = Url.Action(nameof(Login)) });
            }
            return RedirectToAction(nameof(Login));
        }

        [Authorize]
        [HttpPost("/Account/Logout")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await _authService.LogoutAsync();
            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return JsonResponse(true, "Đăng xuất thành công.", new { redirectUrl = Url.Action(nameof(Login)) });
            }
            return RedirectToAction(nameof(Login));
        }

        [AllowAnonymous]
        [HttpGet("/Account/ForgotPassword")]
        public IActionResult ForgotPassword()
        {
            return View();
        }

        [AllowAnonymous]
        [HttpPost("/Account/ForgotPassword")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
        {
            if (!ModelState.IsValid)
            {
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return JsonResponse(false, "Có lỗi trong dữ liệu nhập.", null, GetModelStateErrors());
                }
                return View(model);
            }

            var user = await _userRepository.GetByEmailAsync(model.Email);
            if (user == null)
            {
                // To prevent email enumeration, we show the same message regardless of whether the email exists
                const string message = "Yêu cầu của bạn đã được tiếp nhận. Nếu email tồn tại trong hệ thống, liên kết đặt lại mật khẩu sẽ được gửi đến email đó.";
                ModelState.AddModelError(string.Empty, message);
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return JsonResponse(true, message, null);
                }
                return View(model);
            }

            // Generate a password reset token that expires in 1 hour
            var protector = _dataProtectionProvider.CreateProtector("PasswordReset");
            var tokenData = $"{user.Id}:{DateTime.UtcNow.AddHours(1):o}";
            var token = protector.Protect(tokenData);

            var resetPath = Url.Action(nameof(ResetPassword), "Account", new { token });
            if (!string.IsNullOrWhiteSpace(resetPath))
            {
                var resetUrl = $"{Request.Scheme}://{Request.Host}{resetPath}";
                await _emailService.SendPasswordResetAsync(user.Email, resetUrl);
            }
            const string successMessage = "Yêu cầu của bạn đã được tiếp nhận. Nếu email tồn tại trong hệ thống, liên kết đặt lại mật khẩu sẽ được gửi đến email đó.";
            TempData["InfoMessage"] = successMessage;
            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return JsonResponse(true, successMessage, null);
            }
            return RedirectToAction(nameof(ForgotPassword));
        }

        [AllowAnonymous]
        [HttpGet("/Account/ResetPassword")]
        public IActionResult ResetPassword(string token)
        {
            if (string.IsNullOrEmpty(token))
            {
                return BadRequest("Token is required");
            }

            var protector = _dataProtectionProvider.CreateProtector("PasswordReset");
            try
            {
                var tokenData = protector.Unprotect(token);
                var parts = tokenData.Split(':', 2);
                if (parts.Length != 2 ||
                    !int.TryParse(parts[0], out int userId) ||
                    !DateTime.TryParse(parts[1], out DateTime expiry) ||
                    expiry < DateTime.UtcNow)
                {
                    ViewData["TokenError"] = "Token không hợp lệ hoặc đã hết hạn.";
                    return View(new ResetPasswordViewModel { Token = token });
                }

                var viewModel = new ResetPasswordViewModel { Token = token };
                return View(viewModel);
            }
            catch
            {
                ViewData["TokenError"] = "Token không hợp lệ hoặc đã hết hạn.";
                return View(new ResetPasswordViewModel { Token = token });
            }
        }

        [AllowAnonymous]
        [HttpPost("/Account/ResetPassword")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
        {
            if (!ModelState.IsValid)
            {
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return JsonResponse(false, "Có lỗi trong dữ liệu nhập.", null, GetModelStateErrors());
                }
                return View(model);
            }

            var protector = _dataProtectionProvider.CreateProtector("PasswordReset");
            try
            {
                var tokenData = protector.Unprotect(model.Token);
                var parts = tokenData.Split(':', 2);
                if (parts.Length != 2 ||
                    !int.TryParse(parts[0], out int userId) ||
                    !DateTime.TryParse(parts[1], out DateTime expiry) ||
                    expiry < DateTime.UtcNow)
                {
                    ModelState.AddModelError(string.Empty, "Token không hợp lệ hoặc đã hết hạn.");
                    if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                    {
                        return JsonResponse(false, "Token không hợp lệ hoặc đã hết hạn.", null, GetModelStateErrors());
                    }
                    return View(model);
                }

                var user = await _userRepository.GetByIdAsync(userId);
                if (user == null)
                {
                    ModelState.AddModelError(string.Empty, "User not found.");
                    if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                    {
                        return JsonResponse(false, "User not found.", null, GetModelStateErrors());
                    }
                    return View(model);
                }

                // Update password
                user.PasswordHash = _passwordHasher.HashPassword(user, model.Password);
                await _userRepository.UpdateAsync(user);

                TempData["SuccessMessage"] = "Mật khẩu của bạn đã được thay đổi thành công. Vui lòng đăng nhập với mật khẩu mới.";
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return JsonResponse(true, "Mật khẩu đã được đặt lại thành công.", new { redirectUrl = Url.Action(nameof(Login)) });
                }
                return RedirectToAction(nameof(Login));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error resetting password for user {UserId}", model.Token);
                ModelState.AddModelError(string.Empty, "Đã xảy ra lỗi khi đặt lại mật khẩu. Vui lòng thử lại.");
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return JsonResponse(false, "Đã xảy ra lỗi khi đặt lại mật khẩu.", null, GetModelStateErrors());
                }
                return View(model);
            }
        }

        [Authorize(Roles = "member")]
        [HttpGet("/Account/Profile")]
        public async Task<IActionResult> Profile()
        {
            var userId = int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
            var user = await _userRepository.GetByIdAsync(userId);
            if (user == null)
            {
                return NotFound();
            }

            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return JsonResponse(true, "Lấy hồ sơ thành công.", user);
            }
            return View(user);
        }

        [Authorize(Roles = "member")]
        [HttpGet("/Account/EditProfile")]
        public async Task<IActionResult> EditProfile()
        {
            var userId = int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
            var user = await _userRepository.GetByIdAsync(userId);
            if (user == null)
            {
                return NotFound();
            }

            var model = new EditProfileViewModel
            {
                FullName = user.FullName ?? string.Empty,
                Email = user.Email ?? string.Empty,
                PhoneNumber = user.PhoneNumber ?? string.Empty,
                Address = user.Address ?? string.Empty
            };

            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return JsonResponse(true, "Lấy dữ liệu hồ sơ thành công.", model);
            }
            return View(model);
        }

        [Authorize(Roles = "member")]
        [HttpPost("/Account/EditProfile")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditProfile(EditProfileViewModel model)
        {
            if (!ModelState.IsValid)
            {
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return JsonResponse(false, "Có lỗi trong dữ liệu nhập.", null, GetModelStateErrors());
                }
                return View(model);
            }

            var userId = int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
            var user = await _userRepository.GetByIdAsync(userId);
            if (user == null)
            {
                return NotFound();
            }

            var fullName = model.FullName.Trim();
            var email = model.Email.Trim().ToLowerInvariant();
            var phoneNumber = model.PhoneNumber?.Trim() ?? string.Empty;
            var address = model.Address?.Trim() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(fullName))
            {
                ModelState.AddModelError(nameof(model.FullName), "Họ tên không được để trống.");
            }

            if (await _userRepository.ExistsEmailAsync(email, userId))
            {
                ModelState.AddModelError(nameof(model.Email), "Email này đã được sử dụng bởi tài khoản khác.");
            }

            if (!ModelState.IsValid)
            {
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return JsonResponse(false, "Có lỗi trong dữ liệu nhập.", null, GetModelStateErrors());
                }
                return View(model);
            }

            user.FullName = fullName;
            user.Email = email;
            user.PhoneNumber = phoneNumber;
            user.Address = address;
            user.UpdatedAt = DateTime.UtcNow;

            await _userRepository.UpdateAsync(user);

            TempData["SuccessMessage"] = "Hồ sơ của bạn đã được cập nhật thành công.";
            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return JsonResponse(true, "Cập nhật hồ sơ thành công.", user);
            }
            return RedirectToAction(nameof(Profile));
        }

        [Authorize(Roles = "member")]
        [HttpGet("/Account/ChangePassword")]
        public IActionResult ChangePassword()
        {
            return View();
        }

        [Authorize(Roles = "member")]
        [HttpPost("/Account/ChangePassword")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
        {
            if (!ModelState.IsValid)
            {
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return JsonResponse(false, "Có lỗi trong dữ liệu nhập.", null, GetModelStateErrors());
                }
                return View(model);
            }

            var userId = int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
            var user = await _userRepository.GetByIdAsync(userId);
            if (user == null)
            {
                return NotFound();
            }

            // Verify current password
            var verifyResult = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, model.CurrentPassword);
            if (verifyResult == PasswordVerificationResult.Failed)
            {
                ModelState.AddModelError(string.Empty, "Mật khẩu hiện tại không đúng.");
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return JsonResponse(false, "Mật khẩu hiện tại không đúng.", null, GetModelStateErrors());
                }
                return View(model);
            }

            // Update password
            user.PasswordHash = _passwordHasher.HashPassword(user, model.NewPassword);
            user.UpdatedAt = DateTime.UtcNow;

            await _userRepository.UpdateAsync(user);

            TempData["SuccessMessage"] = "Mật khẩu của bạn đã được thay đổi thành công.";
            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return JsonResponse(true, "Mật khẩu đã được thay đổi thành công.", user);
            }
            return RedirectToAction(nameof(Profile));
        }

        // New actions for client portal
        [Authorize(Roles = "member")]
        [HttpGet("/Account/MyPets")]
        public IActionResult MyPets()
        {
            return View(new MyPetsPageViewModel());
        }

        [Authorize(Roles = "member")]
        [HttpGet("/Account/MyFeedback")]
        public IActionResult MyFeedback()
        {
            return View();
        }

        [Authorize(Roles = "member")]
        [HttpGet("/Account/MyNotifications")]
        public IActionResult MyNotifications()
        {
            return View();
        }

        [Authorize(Roles = "member")]
        [HttpGet("/Account/MyAppointments")]
        public async Task<IActionResult> MyAppointments(int? kind, byte? status, DateTime? fromDate, DateTime? toDate, int? petId, int? vetId)
        {
            var userId = int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
            var allAppointments = await _dbContext.Appointments
                .AsNoTracking()
                .Where(a => a.UserId == userId)
                .Include(a => a.Pet)
                .Include(a => a.Veterinarian)
                    .ThenInclude(v => v!.User)
                .Include(a => a.AppointmentServices)
                    .ThenInclude(appointmentService => appointmentService.Service)
                .OrderByDescending(a => a.AppointmentDate)
                .ThenByDescending(a => a.AppointmentTime)
                .ToListAsync();

            if (kind.HasValue && kind is not (AppointmentKinds.Medical or AppointmentKinds.Care or AppointmentKinds.Mixed))
                ModelState.AddModelError(nameof(kind), "Loại lịch hẹn không hợp lệ.");
            if (status.HasValue && status is not (AppointmentStatus.Pending or AppointmentStatus.Confirmed or AppointmentStatus.Completed or AppointmentStatus.Cancelled))
                ModelState.AddModelError(nameof(status), "Trạng thái lịch hẹn không hợp lệ.");
            if (fromDate.HasValue && toDate.HasValue && fromDate.Value.Date > toDate.Value.Date)
                ModelState.AddModelError(nameof(fromDate), "Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.");
            if (petId <= 0 || vetId <= 0)
                ModelState.AddModelError(string.Empty, "Thú cưng hoặc bác sĩ không hợp lệ.");

            var appointments = ModelState.IsValid
                ? allAppointments.Where(appointment =>
                    (!kind.HasValue || appointment.GetKind() == kind) &&
                    (!status.HasValue || appointment.Status == status) &&
                    (!fromDate.HasValue || appointment.AppointmentDate.Date >= fromDate.Value.Date) &&
                    (!toDate.HasValue || appointment.AppointmentDate.Date <= toDate.Value.Date) &&
                    (!petId.HasValue || appointment.PetId == petId) &&
                    (!vetId.HasValue || appointment.VetId == vetId)).ToList()
                : [];

            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                if (!ModelState.IsValid)
                    return BadRequest(new { success = false, errors = GetModelStateErrors() });
                var appointmentData = appointments.Select(appointment => new
                {
                    appointment.Id,
                    appointment.PetId,
                    appointment.UserId,
                    appointment.VetId,
                    appointment.ServicePackageId,
                    appointment.AppointmentDate,
                    appointment.AppointmentTime,
                    appointment.Reason,
                    appointment.Status,
                    appointment.CancelledBy,
                    appointment.CancelReason,
                    kind = appointment.GetKind(),
                    appointment.Pet,
                    appointment.User,
                    appointment.Veterinarian,
                    appointment.Vet
                });
                return JsonResponse(true, "Danh sách lịch hẹn lấy thành công.", appointmentData);
            }
            return View(new MyAppointmentsViewModel
            {
                Kind = kind,
                Status = status,
                FromDate = fromDate,
                ToDate = toDate,
                PetId = petId,
                VetId = vetId,
                TotalCount = allAppointments.Count,
                Appointments = appointments,
                Pets = allAppointments.Where(a => a.Pet != null).Select(a => a.Pet!)
                    .DistinctBy(pet => pet.Id).OrderBy(pet => pet.Name)
                    .Select(pet => new SelectListItem(pet.Name, pet.Id.ToString())).ToList(),
                Veterinarians = allAppointments.Where(a => a.Veterinarian != null).Select(a => a.Veterinarian!)
                    .DistinctBy(vet => vet.Id).OrderBy(vet => vet.User?.FullName ?? vet.User?.Username)
                    .Select(vet => new SelectListItem(vet.User?.FullName ?? vet.User?.Username ?? $"Bác sĩ #{vet.Id}", vet.Id.ToString())).ToList()
            });
        }

        [Authorize(Roles = "member")]
        [HttpGet("/Account/MyOrders")]
        public async Task<IActionResult> MyOrders()
        {
            var userId = int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
            var orders = await _dbContext.Orders
                .Where(o => o.UserId == userId)
                .OrderByDescending(o => o.OrderDate)
                .ToListAsync();

            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return JsonResponse(true, "Danh sách đơn hàng lấy thành công.", orders);
            }
            return View(orders);
        }
    }
}