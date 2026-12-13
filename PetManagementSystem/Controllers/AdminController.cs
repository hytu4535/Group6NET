using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PetManagementSystem.Data;
using PetManagementSystem.Models;
using PetManagementSystem.Repositories;
using PetManagementSystem.Services;
using PetManagementSystem.ViewModels;
using PetManagementSystem.Filters;
using PetManagementSystem.Helpers;
using System.Data;

namespace PetManagementSystem.Controllers
{
    [Authorize]
    [ServiceFilter(typeof(AdminAccessFilter))]
    public class AdminController(
      AppDbContext context,
      PetPackageRules petPackageRules,
      IPetService petService,
      IFeedbackService feedbackService,
      IUserRepository userRepository,
      ICustomerService customerService,
      IDashboardService dashboardService,
      ILogger<AdminController> logger,
      IEmailService emailService,
      AppointmentLifecycleService appointmentLifecycle,
      IAuthorizationService authorizationService,
      IOrderBillingService orderBillingService) : Controller

    {
        private const long MaximumAvatarRequestBytes =
            RecognitionImageFileAttribute.MaximumFileSizeBytes + 64 * 1024;

        // Bỏ dòng: private readonly AppDbContext _context = context;
        private readonly IPetService _petService = petService;
        private readonly IFeedbackService _feedbackService = feedbackService;
        private readonly IUserRepository _userRepository = userRepository;
        private readonly ICustomerService _customerService = customerService;
        public async Task<IActionResult> Dashboard()
        {
            SetNav("Dashboard", "Dashboard", string.Empty);
            return View(await dashboardService.GetAsync());

        }

        public async Task<IActionResult> Pets(string? searchKeyword, string? species, string? gender, int? ownerId, bool? hasImages, int page = 1)
        {
            SetNav("Quản lý Thú cưng", "Pets", "PetCare");
            page = Math.Max(page, 1);
            const int pageSize = 10;
            var pagedPets = await _petService.GetPagedPetsAsync(searchKeyword, species, gender, ownerId, hasImages, page, pageSize);
            var lastPage = Math.Max(1, (int)Math.Ceiling(pagedPets.TotalItems / (double)pagedPets.PageSize));
            if (page > lastPage)
            {
                page = lastPage;
                pagedPets = await _petService.GetPagedPetsAsync(searchKeyword, species, gender, ownerId, hasImages, page, pageSize);
            }

            var users = await _userRepository.GetAllWithRoleAsync();
            ViewData["SearchKeyword"] = searchKeyword;
            ViewData["Species"] = species;
            ViewData["Gender"] = gender;
            ViewData["OwnerId"] = ownerId;
            ViewData["HasImages"] = hasImages;
            ViewData["PetOwners"] = users;
            ViewData["Page"] = pagedPets.Page;
            ViewData["PageSize"] = pagedPets.PageSize;
            ViewData["TotalItems"] = pagedPets.TotalItems;
            return View(pagedPets.Items);
        }

        // POST: /Admin/CreatePet
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(MaximumAvatarRequestBytes)]
        [RequestFormLimits(MultipartBodyLengthLimit = MaximumAvatarRequestBytes)]
        public async Task<IActionResult> CreatePet(
            CreatePetViewModel model,
            string? searchKeyword,
            int pageSize = 10)
        {
            if (ModelState.IsValid)
            {
                var pet = new Pet
                {
                    UserId = model.UserId,
                    Name = model.Name.Trim(),
                    Species = model.Species.Trim(),
                    Breed = model.Breed?.Trim(),
                    Gender = model.Gender,
                    WeightKg = model.WeightKg
                };
                var (success, errorMessage) = await _petService.CreatePetAsync(pet, model.AvatarFile);
                if (success)
                {
                    TempData["SuccessMessage"] = "Thêm thú cưng mới thành công!";
                }
                else
                {
                    TempData["ErrorMessage"] = errorMessage;
                }
            }
            else
            {
                SaveCreatePetValidationState(model);
            }

            return RedirectToAction(nameof(Pets), new { searchKeyword, pageSize });
        }

        private void SaveCreatePetValidationState(CreatePetViewModel model)
        {
            TempData["CreatePetOpenModal"] = true;
            TempData["CreatePetUserId"] = model.UserId;
            TempData["CreatePetName"] = model.Name;
            TempData["CreatePetSpecies"] = model.Species;
            TempData["CreatePetBreed"] = model.Breed;
            TempData["CreatePetGender"] = model.Gender;
            TempData["CreatePetWeightKg"] = model.WeightKg;

            SetCreatePetFieldError(nameof(model.Name), "CreatePetNameError");
            SetCreatePetFieldError(nameof(model.Species), "CreatePetSpeciesError");
            SetCreatePetFieldError(nameof(model.Breed), "CreatePetBreedError");
            SetCreatePetFieldError(nameof(model.UserId), "CreatePetUserIdError");
            SetCreatePetFieldError(nameof(model.Gender), "CreatePetGenderError");
            SetCreatePetFieldError(nameof(model.WeightKg), "CreatePetWeightKgError");
        }

        private void SetCreatePetFieldError(string fieldName, string tempDataKey)
        {
            var error = ModelState[fieldName]?.Errors
                .Select(entry => entry.ErrorMessage)
                .FirstOrDefault(message => !string.IsNullOrWhiteSpace(message));

            if (!string.IsNullOrWhiteSpace(error))
            {
                TempData[tempDataKey] = error;
            }
        }

        // POST: /Admin/UpdatePet
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(MaximumAvatarRequestBytes)]
        [RequestFormLimits(MultipartBodyLengthLimit = MaximumAvatarRequestBytes)]
        public async Task<IActionResult> UpdatePet(
            EditPetViewModel model,
            string? searchKeyword,
            int page = 1,
            int pageSize = 10)
        {
            if (ModelState.IsValid)
            {
                var pet = new Pet
                {
                    Id = model.Id,
                    UserId = model.UserId,
                    Name = model.Name.Trim(),
                    Species = model.Species.Trim(),
                    Breed = model.Breed?.Trim(),
                    Gender = model.Gender,
                    WeightKg = model.WeightKg
                };
                var (success, errorMessage) = await _petService.UpdatePetAsync(pet, model.AvatarFile);
                if (success)
                {
                    TempData["SuccessMessage"] = "Cập nhật thông tin thú cưng thành công!";
                }
                else
                {
                    TempData["ErrorMessage"] = errorMessage;
                }
            }

            else
            {
                TempData["ErrorMessage"] = "Dữ liệu nhập vào không hợp lệ!";
            }

            return RedirectToAction(nameof(Pets), new { searchKeyword, page, pageSize });
        }

        // POST: /Admin/DeletePet
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeletePet(int id, string? searchKeyword, int page = 1, int pageSize = 10)
        {
            var (success, errorMessage) = await _petService.DeletePetAsync(id);
            if (success)
            {
                TempData["SuccessMessage"] = "Xóa thú cưng thành công!";
            }
            else
            {
                TempData["ErrorMessage"] = errorMessage;
            }

            return RedirectToAction(nameof(Pets), new { searchKeyword, page, pageSize });
        }


        [Authorize(Policy = "feedbacks.view")]
        public async Task<IActionResult> Feedbacks(int page = 1, int pageSize = 10)
        {
            SetNav("Phản hồi Khách hàng", "Feedbacks", "CustomerCare");
            page = Math.Max(page, 1);
            pageSize = Math.Clamp(pageSize, 1, 100);
            var pagedFeedbacks = await _feedbackService.GetPagedFeedbacksAsync(page, pageSize);
            ViewData["Page"] = pagedFeedbacks.Page;
            ViewData["PageSize"] = pagedFeedbacks.PageSize;
            ViewData["TotalItems"] = pagedFeedbacks.TotalItems;
            return View(pagedFeedbacks.Items);
        }

        // Alias cho Feedback (giữ tương thích)
        public async Task<IActionResult> Feedback()
        {
            return RedirectToAction(nameof(Feedbacks));
        }

        // POST: /Admin/UpdateFeedbackStatus (Admin đổi trạng thái 'pending' <-> 'resolved')
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateFeedbackStatus(int id, string status, int page = 1, int pageSize = 10)
        {
            var (success, errorMessage) = await _feedbackService.UpdateStatusAsync(id, status);
            if (success)
            {
                TempData["SuccessMessage"] = "Cập nhật trạng thái phản hồi thành công!";
            }
            else
            {
                TempData["ErrorMessage"] = errorMessage;
            }

            return RedirectToAction(nameof(Feedbacks), new { page, pageSize });
        }

        [Authorize(Policy = "feedbacks.update")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReplyToFeedback(
            int id,
            string reply,
            int page = 1,
            int pageSize = 10)
        {
            var (success, errorMessage) = await _feedbackService.ReplyToFeedbackAsync(id, reply);
            TempData[success ? "SuccessMessage" : "ErrorMessage"] = success
                ? "Đã gửi phản hồi đến khách hàng."
                : errorMessage;
            return RedirectToAction(nameof(Feedbacks), new { page, pageSize });
        }


        [Authorize(Policy = "customers.view")]
        public async Task<IActionResult> Customers(
            string? search,
            string? status,
            string? sort = "created",
            bool descending = true,
            int page = 1,
            int pageSize = 10)
        {
            return await RenderCustomersAsync(search, status, sort, descending, page, pageSize);
        }

        private async Task<IActionResult> RenderCustomersAsync(
            string? search,
            string? status,
            string? sort,
            bool descending,
            int page,
            int pageSize,
            CustomerFormViewModel? createForm = null,
            bool openCreateForm = false)
        {
            SetNav("Quản lý Khách hàng", "Customers", "Identity");
            page = Math.Max(page, 1);
            pageSize = Math.Clamp(pageSize, 1, 100);
            var result = await _customerService.SearchAsync(search, status, sort, descending, page, pageSize);
            if (createForm is null)
            {
                createForm = await _customerService.PrepareCreateFormAsync();
            }
            else
            {
                createForm.UserOptions = (await _customerService.PrepareCreateFormAsync()).UserOptions;
            }

            ViewData["CustomerForm"] = createForm;
            ViewData["OpenCreateCustomerModal"] = openCreateForm;
            ViewData["Search"] = search;
            ViewData["Status"] = status;
            ViewData["Sort"] = sort;
            ViewData["Descending"] = descending;
            ViewData["Page"] = result.Page;
            ViewData["PageSize"] = result.PageSize;
            ViewData["TotalItems"] = result.TotalItems;
            return View(result.Items);
        }

        public async Task<IActionResult> CustomerDetails(int id)
        {
            SetNav("Chi tiết khách hàng", "Customers", "Identity");
            var customer = await _customerService.GetDetailsAsync(id);
            return customer is null ? NotFound() : View(customer);
        }

        [HttpGet]
        public async Task<IActionResult> CustomerUserLookup(int id)
        {
            var user = await _customerService.GetUserLookupAsync(id);
            return user is null ? NotFound() : Json(user);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "customers.create")]
        public async Task<IActionResult> CreateCustomer(CustomerFormViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return await RenderCustomersAsync(
                    search: null,
                    status: null,
                    sort: "created",
                    descending: true,
                    page: 1,
                    pageSize: 10,
                    createForm: model,
                    openCreateForm: true);
            }

            var result = await _customerService.CreateAsync(model);
            TempData[result.Success ? "SuccessMessage" : "ErrorMessage"] =
                result.Success ? "Thêm khách hàng thành công!" : result.ErrorMessage;
            return RedirectToAction(nameof(Customers));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "customers.update")]
        public async Task<IActionResult> UpdateCustomer(CustomerFormViewModel model)
        {
            if (!ModelState.IsValid)
            {
                TempData["ErrorMessage"] = "Dữ liệu khách hàng không hợp lệ.";
                return RedirectToAction(nameof(Customers));
            }

            var result = await _customerService.UpdateAsync(model);
            TempData[result.Success ? "SuccessMessage" : "ErrorMessage"] =
                result.Success ? "Cập nhật khách hàng thành công!" : result.ErrorMessage;
            return RedirectToAction(nameof(Customers));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleCustomerStatus(int id)
        {
            var result = await _customerService.ToggleStatusAsync(id);
            TempData[result.Success ? "SuccessMessage" : "ErrorMessage"] =
                result.Success ? "Đã cập nhật trạng thái tài khoản." : result.ErrorMessage;
            return RedirectToAction(nameof(Customers));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "customers.delete")]
        public async Task<IActionResult> DeleteCustomer(int id)
        {
            var result = await _customerService.DeleteAsync(id);
            TempData[result.Success ? "SuccessMessage" : "ErrorMessage"] =
                result.Success
                    ? (string.IsNullOrWhiteSpace(result.ErrorMessage) ? "Xóa khách hàng thành công!" : result.ErrorMessage)
                    : result.ErrorMessage;
            return RedirectToAction(nameof(Customers));
        }

        public IActionResult Employees()
        {
            SetNav("Quản lý Nhân viên", "Staff", "Identity");
            return View();
        }



       

        // Identity
        public IActionResult Users() { SetNav("Users", "Users", "Identity"); return View(); }
        public IActionResult Roles() { SetNav("Roles", "Roles", "Identity"); return View(); }
        public IActionResult Permissions() { SetNav("Permissions", "Permissions", "Identity"); return View(); }
        public IActionResult RolePermissions() { SetNav("Role Permissions", "RolePermissions", "Identity"); return View(); }
        public IActionResult Staff() { SetNav("Staff", "Staff", "Identity"); return View(); }
        public IActionResult Veterinarians() { SetNav("Veterinarians", "Veterinarians", "Identity"); return View(); }

        // PetCare
        [Authorize(Policy = "pet_images.view")]
        public IActionResult PetImages()
        {
            SetNav("Hình ảnh thú cưng", "PetImages", "PetCare");
            return View();
        }

        // Service & Medical - 3 Trang yêu cầu chính
        [Authorize(Policy = "services.view")]
        public async Task<IActionResult> Services(
            string? search,
            decimal? minPrice,
            decimal? maxPrice,
            int? minDuration,
            int? maxDuration,
            byte? status,
            byte? serviceType)
        {
            SetNav("Quản lý Dịch vụ", "Services", "ServiceMedical");
            var query = context.Services
                .Include(service => service.AvailabilityChanges).ThenInclude(change => change.ChangedBy)
                .AsNoTracking()
                .AsQueryable();
            if (!string.IsNullOrWhiteSpace(search))
            {
                var keyword = search.Trim();
                query = query.Where(service =>
                    service.Name.Contains(keyword) ||
                    (service.Description != null && service.Description.Contains(keyword)));
            }
            if (minPrice.HasValue)
            {
                query = query.Where(service => service.Price >= minPrice.Value);
            }
            if (maxPrice.HasValue)
            {
                query = query.Where(service => service.Price <= maxPrice.Value);
            }
            if (minDuration.HasValue)
            {
                query = query.Where(service => service.DurationMinutes >= minDuration.Value);
            }
            if (maxDuration.HasValue)
            {
                query = query.Where(service => service.DurationMinutes <= maxDuration.Value);
            }
            if (status.HasValue)
            {
                query = status.Value == 2
                    ? query.Where(service => service.IsUnavailable)
                    : query.Where(service => service.Status == status.Value && !service.IsUnavailable);
            }
            if (serviceType.HasValue)
            {
                query = query.Where(service => service.ServiceType == serviceType.Value);
            }

            var services = await query.OrderBy(service => service.Name).ToListAsync();
            ViewBag.Search = search;
            ViewBag.MinPrice = minPrice;
            ViewBag.MaxPrice = maxPrice;
            ViewBag.MinDuration = minDuration;
            ViewBag.MaxDuration = maxDuration;
            ViewBag.SelectedStatus = status;
            ViewBag.SelectedServiceType = serviceType;
            return View(services);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "services.create")]
        public async Task<IActionResult> SaveService(Service model, List<int>? selectedServiceIds)
        {
            if (model.Status > 2)
                ModelState.AddModelError(nameof(model.Status), "Trạng thái dịch vụ không hợp lệ.");
            if (model.Status == 2 && (string.IsNullOrWhiteSpace(model.UnavailableReason) || model.UnavailableReason.Trim().Length > 1000))
                ModelState.AddModelError(nameof(model.UnavailableReason), "Vui lòng nhập lý do tạm ngừng, tối đa 1.000 ký tự.");

            if (!ModelState.IsValid)
            {
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return BadRequest(ModelState);
                }
                SetNav("Quản lý Dịch vụ", "Services", "ServiceMedical");
                var services = await context.Services.AsNoTracking().ToListAsync();
                ViewBag.SelectedServiceType = null;
                ViewBag.ShowModal = "serviceModal";
                return View("Services", services);
            }

            var temporarilyUnavailable = model.Status == 2;
            var service = model.Id == 0 ? new Service() : await context.Services.FindAsync(model.Id);
            if (service is null) return NotFound();

            var availabilityChanged = service.IsUnavailable != temporarilyUnavailable;
            var reasonChanged = temporarilyUnavailable && service.UnavailableReason != model.UnavailableReason?.Trim();
            var actorId = User.GetUserId();
            if ((availabilityChanged || reasonChanged) && actorId is null) return Forbid();

            service.Name = model.Name;
            service.Description = model.Description;
            service.Price = model.Price;
            service.DurationMinutes = model.DurationMinutes;
            service.ServiceType = model.ServiceType;
            if (!temporarilyUnavailable)
                service.Status = model.Status;

            if (availabilityChanged || reasonChanged)
            {
                service.IsUnavailable = temporarilyUnavailable;
                service.UnavailableReason = temporarilyUnavailable ? model.UnavailableReason!.Trim() : null;
                service.UnavailableAt = temporarilyUnavailable ? DateTime.Now : null;
                service.UnavailableByUserId = temporarilyUnavailable ? actorId : null;
                service.AvailabilityChanges.Add(new ServiceAvailabilityChange
                {
                    IsUnavailable = temporarilyUnavailable,
                    Reason = temporarilyUnavailable ? service.UnavailableReason : "Dịch vụ được xác nhận có thể cung cấp trở lại.",
                    ChangedAt = DateTime.Now,
                    ChangedByUserId = actorId!.Value
                });
            }

            if (model.Id == 0)
            {
                service.CreatedAt = DateTime.UtcNow;
                context.Services.Add(service);
                TempData["Success"] = "Thêm dịch vụ thành công!";
            }
            else
                TempData["Success"] = "Cập nhật dịch vụ thành công!";
            await context.SaveChangesAsync();
            return RedirectToAction(nameof(Services));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> CreateService(Service model, List<int>? selectedServiceIds) => SaveService(model, selectedServiceIds);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> EditService(Service model, List<int>? selectedServiceIds) => SaveService(model, selectedServiceIds);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> EditService(int id, Service model, List<int>? selectedServiceIds) => SaveService(model, selectedServiceIds);

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "services.delete")]
        public async Task<IActionResult> DeleteService(int id)
        {
            await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var service = await context.Services.FindAsync(id);
            if (service != null)
            {
                var hasHistory = await context.AppointmentServices.AnyAsync(item => item.ServiceId == id)
                    || await context.OrderItems.AnyAsync(item => item.ServiceId == id)
                    || await context.ServicePackageServices.AnyAsync(item => item.ServiceId == id)
                    || await context.ServiceAvailabilityChanges.AnyAsync(item => item.ServiceId == id);
                var petSnapshots = await context.PetPackages
                    .Select(item => new { item.EntitlementStatus, item.EntitlementSnapshotJson })
                    .ToListAsync();
                var orderSnapshots = await context.OrderItems.Where(item => item.ServicePackageId != null)
                    .Select(item => item.EntitlementSnapshotJson)
                    .ToListAsync();
                hasHistory |= petSnapshots.Any(item =>
                {
                    var snapshot = PackageEntitlementSnapshots.Deserialize(item.EntitlementSnapshotJson);
                    return item.EntitlementStatus != 1 || snapshot?.Services is null
                        || snapshot.Services.Any(benefit => benefit.ServiceId == id);
                }) || orderSnapshots.Any(json =>
                {
                    var snapshot = PackageEntitlementSnapshots.Deserialize(json);
                    return snapshot?.Services is null || snapshot.Services.Any(benefit => benefit.ServiceId == id);
                });
                if (hasHistory)
                {
                    service.Status = 0;
                    TempData["Success"] = "Dịch vụ có dữ liệu liên quan hoặc quyền lợi chưa thể xác minh nên được ngừng bán, không xóa vật lý.";
                }
                else
                {
                    context.Services.Remove(service);
                    TempData["Success"] = "Xóa dịch vụ thành công!";
                }
                await context.SaveChangesAsync();
            }
            await transaction.CommitAsync();
            return RedirectToAction(nameof(Services));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetServiceUnavailable(int id, bool unavailable, string? reason)
        {
            var service = await context.Services.FirstOrDefaultAsync(item => item.Id == id);
            if (service is null) return NotFound();
            if (unavailable && string.IsNullOrWhiteSpace(reason))
            {
                TempData["Error"] = "Nhập lý do dịch vụ không thể cung cấp.";
                return RedirectToAction(nameof(Services));
            }

            var actorId = User.GetUserId();
            if (actorId is null) return Forbid();
            service.IsUnavailable = unavailable;
            service.UnavailableReason = unavailable ? reason!.Trim() : null;
            service.UnavailableAt = unavailable ? DateTime.Now : null;
            service.UnavailableByUserId = unavailable ? actorId : null;
            context.ServiceAvailabilityChanges.Add(new ServiceAvailabilityChange
            {
                ServiceId = id,
                IsUnavailable = unavailable,
                Reason = unavailable ? reason!.Trim() : "Dịch vụ được xác nhận có thể cung cấp trở lại.",
                ChangedAt = DateTime.Now,
                ChangedByUserId = actorId.Value
            });
            await context.SaveChangesAsync();
            TempData["Success"] = unavailable
                ? "Đã đánh dấu dịch vụ không thể cung cấp. Quyền lợi Combo cũ được giữ nguyên."
                : "Đã xác nhận dịch vụ có thể cung cấp trở lại.";
            return RedirectToAction(nameof(Services));
        }

        [HttpGet]
        public async Task<IActionResult> GetAffectedPetPackages(int serviceId)
        {
            var service = await context.Services.AsNoTracking().FirstOrDefaultAsync(item => item.Id == serviceId);
            if (service is null) return NotFound();
            if (!service.IsUnavailable) return BadRequest(new { message = "Dịch vụ chưa được đánh dấu không thể cung cấp." });

            var candidates = await context.PetPackages.AsNoTracking()
                .Include(package => package.Pet).ThenInclude(pet => pet!.User)
                .Include(package => package.ServicePackage)
                .Where(package => package.Status == 1 && package.EndDate >= DateTime.Today
                    && package.ServicePackage != null
                    && package.ServicePackage.ServicePackageServices.Any(mapping => mapping.ServiceId == serviceId))
                .ToListAsync();
            var affected = candidates.Select(package => new
                {
                    petPackageId = package.Id,
                    petName = package.Pet?.Name ?? "N/A",
                    ownerName = package.Pet?.User?.FullName ?? package.Pet?.User?.Username ?? "N/A",
                    packageName = package.ServicePackage!.Name,
                    package.StartDate,
                    package.EndDate
                }).ToList();
            return Json(new { service = service.Name, affected });
        }

        [Authorize(Policy = "service_packages.view")]
        public async Task<IActionResult> ServicePackages()
        {
            SetNav("Quản lý Gói dịch vụ", "ServicePackages", "ServiceMedical");
            var packages = await context.ServicePackages
                .Include(sp => sp.ServicePackageServices)
                    .ThenInclude(sps => sps.Service)
                .AsNoTracking()
                .ToListAsync();

            ViewBag.AllServices = await context.Services.Where(service => service.Status == 1 && !service.IsUnavailable)
                .AsNoTracking().ToListAsync();
            return View(packages);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "service_packages.create")]
        public async Task<IActionResult> SaveServicePackage(ServicePackage model, List<int>? serviceIds)
        {
            serviceIds ??= new List<int>();
            serviceIds = serviceIds.Distinct().ToList();

            if (!ModelState.IsValid)
            {
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return BadRequest(ModelState);
                }
                SetNav("Quản lý Gói dịch vụ", "ServicePackages", "ServiceMedical");
                var packages = await context.ServicePackages
                    .Include(sp => sp.ServicePackageServices)
                        .ThenInclude(sps => sps.Service)
                    .AsNoTracking()
                    .ToListAsync();
                ViewBag.AllServices = await context.Services.Where(service => service.Status == 1 && !service.IsUnavailable)
                    .AsNoTracking().ToListAsync();
                ViewBag.ShowModal = "packageModal";
                return View("ServicePackages", packages);
            }

            if (model.Status == 1 && serviceIds.Count == 0)
            {
                ModelState.AddModelError(nameof(serviceIds), "Combo phải có ít nhất một dịch vụ đang hoạt động.");
                return SaveServicePackageValidationFailure();
            }

            var selectedServiceCount = await context.Services.CountAsync(service => serviceIds.Contains(service.Id)
                && service.Status == 1 && !service.IsUnavailable);
            if (selectedServiceCount != serviceIds.Count)
            {
                ModelState.AddModelError(nameof(serviceIds), "Combo chỉ được chứa dịch vụ đang hoạt động và có thể cung cấp.");
                return SaveServicePackageValidationFailure();
            }

            await using var transaction = await context.Database.BeginTransactionAsync();
            if (model.Id == 0)
            {
                model.CreatedAt = DateTime.UtcNow;
                model.UsageLimit = null;
                context.ServicePackages.Add(model);
                await context.SaveChangesAsync();

                foreach (var sId in serviceIds)
                {
                    context.ServicePackageServices.Add(new ServicePackageService
                    {
                        PackageId = model.Id,
                        ServiceId = sId
                    });
                }
                TempData["Success"] = "Thêm gói dịch vụ thành công!";
            }
            else
            {
                var existing = await context.ServicePackages
                    .Include(sp => sp.ServicePackageServices)
                    .FirstOrDefaultAsync(sp => sp.Id == model.Id);

                if (existing != null)
                {
                    existing.Name = model.Name;
                    existing.Description = model.Description;
                    existing.Price = model.Price;
                    existing.DurationMinutes = model.DurationMinutes;
                    existing.ValidityDays = model.ValidityDays;
                    existing.Status = model.Status;

                    // Update mapping
                    context.ServicePackageServices.RemoveRange(existing.ServicePackageServices);
                    foreach (var sId in serviceIds)
                    {
                        context.ServicePackageServices.Add(new ServicePackageService
                        {
                            PackageId = existing.Id,
                            ServiceId = sId
                        });
                    }

                    TempData["Success"] = "Cập nhật gói dịch vụ thành công!";
                }
            }

            await context.SaveChangesAsync();
            await transaction.CommitAsync();
            return RedirectToAction(nameof(ServicePackages));

            IActionResult SaveServicePackageValidationFailure()
            {
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return BadRequest(new { errors = ModelState.Where(pair => pair.Value?.Errors.Count > 0)
                        .ToDictionary(pair => pair.Key, pair => pair.Value!.Errors.Select(error => error.ErrorMessage).ToArray()) });
                }

                TempData["Error"] = ModelState.Values.SelectMany(value => value.Errors)
                    .Select(error => error.ErrorMessage).FirstOrDefault() ?? "Dữ liệu Combo không hợp lệ.";
                return RedirectToAction(nameof(ServicePackages));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> CreateServicePackage(ServicePackage model, List<int>? serviceIds) => SaveServicePackage(model, serviceIds);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> EditServicePackage(ServicePackage model, List<int>? serviceIds) => SaveServicePackage(model, serviceIds);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> EditServicePackage(int id, ServicePackage model, List<int>? serviceIds) => SaveServicePackage(model, serviceIds);

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "service_packages.delete")]
        public async Task<IActionResult> DeleteServicePackage(int id)
        {
            var package = await context.ServicePackages.FindAsync(id);
            if (package != null)
            {
                var hasSales = await context.PetPackages.AnyAsync(item => item.PackageId == id)
                    || await context.OrderItems.AnyAsync(item => item.ServicePackageId == id);
                if (hasSales)
                {
                    package.Status = 0;
                    TempData["Success"] = "Combo đã phát sinh giao dịch nên được chuyển sang ngừng bán, không xóa vật lý.";
                }
                else
                {
                    context.ServicePackages.Remove(package);
                    TempData["Success"] = "Xóa gói dịch vụ thành công!";
                }
                await context.SaveChangesAsync();
            }
            return RedirectToAction(nameof(ServicePackages));
        }

        [Authorize(Policy = "pet_packages.view")]
        public async Task<IActionResult> PetPackages(int? petId)
        {
            SetNav("Gói dịch vụ của thú cưng", "PetPackages", "ServiceMedical");
            var petPackages = await context.PetPackages
                .Include(pp => pp.Pet)
                    .ThenInclude(p => p!.User)
                .Include(pp => pp.ServicePackage)
                .AsNoTracking()
                .ToListAsync();

            ViewBag.Pets = await context.Pets.AsNoTracking().ToListAsync();
            var activePetIds = await context.PetPackages.AsNoTracking()
                .Where(pp => pp.Status == 1 && pp.StartDate <= DateTime.Today && pp.EndDate >= DateTime.Today)
                .Select(pp => pp.PetId).Distinct().ToListAsync();
            ViewBag.AvailablePets = ViewBag.Pets;
            ViewBag.ActivePetIds = activePetIds;
            ViewBag.ServicePackages = await context.ServicePackages.AsNoTracking().ToListAsync();

            if (petId is > 0)
            {
                var selectedPet = await context.Pets
                    .AsNoTracking()
                    .FirstOrDefaultAsync(pet => pet.Id == petId.Value);
                if (selectedPet is null)
                {
                    return NotFound();
                }

                var hasActivePackage = activePetIds.Contains(selectedPet.Id);
                ViewBag.InitialPetId = selectedPet.Id;
                ViewBag.SelectedPet = selectedPet;
                ViewBag.SelectedPetHasActivePackage = hasActivePackage;
                if (!hasActivePackage)
                {
                    ViewBag.ShowModal = "petPackageModal";
                }
            }

            return View(petPackages);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "pet_packages.create")]
        public async Task<IActionResult> SavePetPackage(PetPackage model)
        {
            IActionResult SaveFailure(string message)
            {
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return BadRequest(new { success = false, message });
                }
                TempData["Error"] = message;
                return RedirectToAction(nameof(PetPackages));
            }

            if (!ModelState.IsValid)
            {
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return BadRequest(ModelState);
                }
                SetNav("Gói dịch vụ của thú cưng", "PetPackages", "ServiceMedical");
                var petPackages = await context.PetPackages
                    .Include(pp => pp.Pet)
                        .ThenInclude(p => p!.User)
                    .Include(pp => pp.ServicePackage)
                    .AsNoTracking()
                    .ToListAsync();
                ViewBag.Pets = await context.Pets.AsNoTracking().ToListAsync();
                var activePetIds = await context.PetPackages.AsNoTracking()
                    .Where(pp => pp.Status == 1 && pp.StartDate <= DateTime.Today && pp.EndDate >= DateTime.Today)
                    .Select(pp => pp.PetId).Distinct().ToListAsync();
                ViewBag.AvailablePets = ViewBag.Pets;
                ViewBag.ActivePetIds = activePetIds;
                ViewBag.ServicePackages = await context.ServicePackages.AsNoTracking().ToListAsync();
                ViewBag.AllServices = await context.Services.AsNoTracking().OrderBy(service => service.Name).ToListAsync();
                ViewBag.ShowModal = "petPackageModal";
                return View("PetPackages", petPackages);
            }

            await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            PetPackage? existing = null;
            ServicePackage? selectedServicePackage = null;
            if (model.Id == 0)
            {
                selectedServicePackage = await context.ServicePackages
                    .Include(package => package.ServicePackageServices).ThenInclude(mapping => mapping.Service)
                    .AsNoTracking()
                    .FirstOrDefaultAsync(item => item.Id == model.PackageId);
                if (selectedServicePackage is null || selectedServicePackage.Status != 1
                    || selectedServicePackage.ServicePackageServices.Count == 0
                    || selectedServicePackage.ServicePackageServices.Any(mapping =>
                        mapping.Service is not { Status: 1, IsUnavailable: false }))
                {
                    return SaveFailure("Chỉ có thể cấp Combo đang hoạt động và có đầy đủ dịch vụ khả dụng.");
                }

                model.PurchasedAt = null;
                model.VerifiedPurchaseDate = null;
                model.OrderItemId = null;
                model.TotalUses = selectedServicePackage.UsageLimit;
                model.UsedUses = 0;
                model.EntitlementSnapshotJson = PackageEntitlementSnapshots.Serialize(
                    PackageEntitlementSnapshots.Create(selectedServicePackage,
                        selectedServicePackage.ServicePackageServices.Select(mapping => mapping.Service!),
                        DateTime.Now));
                model.EntitlementStatus = 1;
                model.EntitlementVerifiedAt = DateTime.Now;
                model.EntitlementVerifiedByUserId = User.GetUserId();
                model.EntitlementVerificationNote = "Snapshot được chụp khi Admin cấp Combo.";
            }
            else
            {
                existing = await context.PetPackages.FindAsync(model.Id);
                if (existing is null)
                {
                    return NotFound();
                }

                if (existing.PetId != model.PetId || existing.PackageId != model.PackageId)
                {
                    return SaveFailure("Không thể đổi thú cưng hoặc Combo của bản ghi quyền lợi đã cấp.");
                }

                if (existing.StartDate.Date != model.StartDate.Date || existing.EndDate.Date != model.EndDate.Date)
                {
                    return SaveFailure("Không thể thay đổi thời hạn của gói dịch vụ đã cấp.");
                }

                model.TotalUses = existing.TotalUses;
                model.UsedUses = existing.UsedUses;
            }

            var candidateIsActive = model.Status == 1
                && model.EndDate.Date >= DateTime.Today;
            if (candidateIsActive && await petPackageRules.HasActiveSamePackageAsync(
                    model.PetId,
                    model.PackageId,
                    model.Id == 0 ? null : model.Id))
            {
                return SaveFailure("Thú cưng này đã có Combo cùng loại còn hiệu lực.");
            }

            if (existing is null)
            {
                context.PetPackages.Add(model);
                TempData["Success"] = "Đăng ký gói dịch vụ cho thú cưng thành công!";
            }
            else
            {
                existing.Status = model.Status;
                TempData["Success"] = "Cập nhật gói dịch vụ thú cưng thành công!";
            }

            await context.SaveChangesAsync();
            await transaction.CommitAsync();
            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return Json(new { success = true, message = TempData["Success"]?.ToString() });
            }
            return RedirectToAction(nameof(PetPackages));
        }

        [HttpPost]
        [Authorize(Roles = "admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VerifyLegacyPetPackage(int id, List<int>? serviceIds, string? evidenceNote,
            bool confirmedExistingTerms, DateTime? expectedStartDate, DateTime? expectedEndDate,
            int? expectedTotalUses, int? expectedUsedUses, string? usageType, int? verifiedTotalUses,
            int? verifiedUsedUses, DateTime? verifiedPurchaseDate, Dictionary<int, string>? serviceNames,
            Dictionary<int, byte>? serviceTypes, Dictionary<int, int>? serviceDurations)
        {
            await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var package = await context.PetPackages.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
            if (package is null) return NotFound();
            if (package.EntitlementStatus == 1 && package.EntitlementSnapshotJson is not null)
                return BadRequest(new { success = false, message = "Gói đã có snapshot đã xác minh; không thể ghi đè." });
            serviceIds = serviceIds?.Distinct().ToList() ?? [];
            if (serviceIds.Count == 0 || string.IsNullOrWhiteSpace(evidenceNote) || evidenceNote.Trim().Length > 1000 || !confirmedExistingTerms)
                return BadRequest(new { success = false, message = "Chọn dịch vụ, ghi nguồn bằng chứng (tối đa 1000 ký tự) và xác nhận số lượt, thời hạn đang lưu." });
            if (usageType is not ("finite" or "unlimited") || verifiedUsedUses is null or < 0
                || usageType == "finite" && (verifiedTotalUses is null or <= 0 || verifiedUsedUses > verifiedTotalUses)
                || verifiedPurchaseDate?.Date > DateTime.Today)
                return BadRequest(new { success = false, message = "Nhập số lượt theo bằng chứng, chọn loại giới hạn và kiểm tra ngày mua." });
            if (serviceIds.Any(serviceId => serviceNames is null || !serviceNames.TryGetValue(serviceId, out var name)
                    || string.IsNullOrWhiteSpace(name) || name.Trim().Length > 255
                    || serviceTypes is null || !serviceTypes.TryGetValue(serviceId, out var type)
                    || type is not (ServiceTypes.Medical or ServiceTypes.Care)
                    || serviceDurations is null || !serviceDurations.TryGetValue(serviceId, out var duration)
                    || duration is < 1 or > 10000))
                return BadRequest(new { success = false, message = "Nhập tên, loại và thời lượng theo bằng chứng cho từng dịch vụ đã chọn." });
            if (expectedStartDate?.Date != package.StartDate.Date || expectedEndDate?.Date != package.EndDate.Date
                || expectedTotalUses != package.TotalUses || expectedUsedUses != package.UsedUses)
                return Conflict(new { success = false, message = "Số lượt hoặc thời hạn đã thay đổi. Vui lòng tải lại và kiểm tra." });

            var services = await context.Services.Where(service => serviceIds.Contains(service.Id)).ToListAsync();
            if (services.Count != serviceIds.Count)
                return BadRequest(new { success = false, message = "Danh sách dịch vụ có dịch vụ không tồn tại." });
            var actorId = User.GetUserId();
            if (actorId is null) return Forbid();
            var linkedOrderItem = package.OrderItemId is int orderItemId
                ? await context.OrderItems.AsNoTracking().FirstOrDefaultAsync(item => item.Id == orderItemId)
                : null;
            var orderSnapshot = PackageEntitlementSnapshots.Deserialize(linkedOrderItem?.EntitlementSnapshotJson);
            if (linkedOrderItem is not null && !string.IsNullOrWhiteSpace(linkedOrderItem.EntitlementSnapshotJson)
                && (!PackageEntitlementSnapshots.IsComplete(orderSnapshot, package.PackageId, linkedOrderItem.Price)
                    || orderSnapshot!.TotalUses != (usageType == "unlimited" ? null : verifiedTotalUses)
                    || !orderSnapshot.Services.Select(service => service.ServiceId).ToHashSet().SetEquals(serviceIds)
                    || orderSnapshot.Services.Any(service => service.Name != serviceNames![service.ServiceId].Trim()
                        || service.ServiceType != serviceTypes![service.ServiceId]
                        || service.DurationMinutes != serviceDurations![service.ServiceId])))
                return Conflict(new { success = false, message = "Bằng chứng không khớp snapshot đơn hàng; cần kiểm tra riêng, không thể ghi đè." });

            var snapshot = new PackageEntitlementSnapshot
            {
                PackageId = package.PackageId,
                PackageName = $"Combo #{package.PackageId} (đã đối soát)",
                PurchasePrice = linkedOrderItem?.Price,
                ValidityDays = null,
                TotalUses = usageType == "unlimited" ? null : verifiedTotalUses,
                UsageType = usageType == "unlimited" ? PackageEntitlementSnapshots.Unlimited : null,
                DurationMinutes = null,
                CapturedAt = DateTime.Now,
                IsReconciledFromEvidence = true,
                Services = services.OrderBy(service => service.Id).Select(service => new PackageEntitlementServiceSnapshot
                {
                    ServiceId = service.Id,
                    Name = serviceNames![service.Id].Trim(),
                    ServiceType = serviceTypes![service.Id],
                    DurationMinutes = serviceDurations![service.Id],
                    Price = 0
                }).ToList()
            };
            var snapshotJson = PackageEntitlementSnapshots.Serialize(snapshot);
            var verifiedAt = DateTime.Now;
            var updated = await context.PetPackages
                .Where(item => item.Id == id && item.EntitlementStatus == package.EntitlementStatus
                    && item.EntitlementSnapshotJson == package.EntitlementSnapshotJson
                    && item.PetId == package.PetId && item.PackageId == package.PackageId
                    && item.TotalUses == package.TotalUses && item.UsedUses == package.UsedUses
                    && item.StartDate == package.StartDate && item.EndDate == package.EndDate)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(item => item.EntitlementSnapshotJson, snapshotJson)
                    .SetProperty(item => item.EntitlementStatus, (byte)1)
                    .SetProperty(item => item.TotalUses, usageType == "unlimited" ? null : verifiedTotalUses)
                    .SetProperty(item => item.UsedUses, verifiedUsedUses.Value)
                    .SetProperty(item => item.VerifiedPurchaseDate, verifiedPurchaseDate)
                    .SetProperty(item => item.EntitlementVerificationNote, evidenceNote.Trim())
                    .SetProperty(item => item.EntitlementVerifiedAt, verifiedAt)
                    .SetProperty(item => item.EntitlementVerifiedByUserId, actorId.Value));
            if (updated != 1)
                return Conflict(new { success = false, message = "Gói đã thay đổi trong lúc đối soát. Vui lòng tải lại và kiểm tra." });
            context.LegacyEntitlementVerifications.Add(new LegacyEntitlementVerification
            {
                PetPackageId = package.Id,
                PreviousTotalUses = package.TotalUses,
                PreviousUsedUses = package.UsedUses,
                VerifiedTotalUses = usageType == "unlimited" ? null : verifiedTotalUses,
                VerifiedUsedUses = verifiedUsedUses.Value,
                VerifiedPurchaseDate = verifiedPurchaseDate,
                EvidenceNote = evidenceNote.Trim(),
                VerifiedByUserId = actorId.Value,
                VerifiedAt = verifiedAt
            });
            await context.SaveChangesAsync();
            await transaction.CommitAsync();
            TempData["Success"] = "Đã lưu quyền lợi theo bằng chứng và lưu vết số lượt trước khi đối soát.";
            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                return Json(new { success = true });
            return RedirectToAction(nameof(PetPackages));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RecordPetPackageResolution(int petPackageId, int serviceId, string resolutionType, string details)
        {
            var validTypes = new[] { "replacement", "extension", "refund", "other" };
            var actorId = User.GetUserId();
            if (actorId is null) return Forbid();
            var package = await context.PetPackages.AsNoTracking().FirstOrDefaultAsync(item => item.Id == petPackageId);
            var validService = package is not null && await context.ServicePackageServices.AnyAsync(mapping =>
                    mapping.PackageId == package.PackageId && mapping.ServiceId == serviceId)
                && await context.Services.AnyAsync(service => service.Id == serviceId && service.IsUnavailable);
            if (package is null || !validService || !validTypes.Contains(resolutionType)
                || string.IsNullOrWhiteSpace(details))
                return BadRequest(new { success = false, message = "Chỉ có thể lập phương án cho dịch vụ trong Combo hiện không thể cung cấp." });
            if (await context.PetPackageEntitlementResolutions.AnyAsync(resolution => resolution.PetPackageId == petPackageId
                && resolution.ServiceId == serviceId && resolution.Status < 3))
                return BadRequest(new { success = false, message = "Đã có phương án đang chờ hoặc đã xác nhận cho dịch vụ này." });

            context.PetPackageEntitlementResolutions.Add(new PetPackageEntitlementResolution
            {
                PetPackageId = petPackageId,
                ServiceId = serviceId,
                ResolutionType = resolutionType,
                Details = details.Trim(),
                Status = 0,
                CreatedAt = DateTime.Now,
                CreatedByUserId = actorId.Value
            });
            await context.SaveChangesAsync();
            TempData["Success"] = "Đã ghi nhận phương án chờ khách hàng xác nhận.";
            return RedirectToAction(nameof(PetPackages));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ConfirmPetPackageResolution(int id)
        {
            var resolution = await context.PetPackageEntitlementResolutions
                .FirstOrDefaultAsync(item => item.Id == id && item.Status == 1);
            if (resolution is null) return NotFound();
            var actorId = User.GetUserId();
            if (actorId is null) return Forbid();
            resolution.Status = 2;
            resolution.ConfirmedAt = DateTime.Now;
            resolution.ConfirmedByUserId = actorId.Value;
            await context.SaveChangesAsync();
            TempData["Success"] = "Đã xác nhận phương án được khách đồng ý. Quyền lợi và lượt không bị tự động thay đổi.";
            return RedirectToAction(nameof(PetPackages));
        }

        [HttpPost]
        [Authorize(Roles = "admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RetryComboActivation(int orderId)
        {
            var finalized = await orderBillingService.EnsurePaidOrderFinalizedAsync(orderId);
            TempData[finalized ? "Success" : "Error"] = finalized
                ? "Đã kiểm tra quyền lợi và hóa đơn của đơn hàng."
                : "Chưa hoàn tất. Kiểm tra thanh toán, quyền lợi, hóa đơn và các đối chiếu còn chờ trước khi thử lại.";
            return RedirectToAction("OrderDetails", "Commerce", new { id = orderId });
        }

        [HttpPost]
        [Authorize(Roles = "admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReviewLegacyPurchase(int orderItemId, int petPackageId, bool? samePurchase, string? evidenceNote)
        {
            if (!samePurchase.HasValue || string.IsNullOrWhiteSpace(evidenceNote) || evidenceNote.Trim().Length > 1000)
                return BadRequest("Cần chọn kết quả và ghi rõ bằng chứng đối chiếu (tối đa 1000 ký tự).");
            var actorId = User.GetUserId();
            if (actorId is null) return Forbid();
            await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var item = await context.OrderItems.Include(line => line.Order)
                .FirstOrDefaultAsync(line => line.Id == orderItemId);
            var package = await context.PetPackages.FirstOrDefaultAsync(candidate => candidate.Id == petPackageId);
            if (item?.Order is null || item.Order.Status == OrderStatuses.Cancelled || package is null
                || item.PetId != package.PetId || item.ServicePackageId != package.PackageId
                || package.OrderItemId is not null
                || await context.PetPackages.AnyAsync(linked => linked.OrderItemId == item.Id)
                || await context.LegacyPurchaseReviews.AnyAsync(review => review.OrderItemId == item.Id && review.PetPackageId == package.Id))
                return Conflict("Thông tin đã thay đổi hoặc không còn phù hợp để đối chiếu. Vui lòng tải lại.");

            var orderSnapshot = PackageEntitlementSnapshots.Deserialize(item.EntitlementSnapshotJson);
            var packageSnapshot = PackageEntitlementSnapshots.Deserialize(package.EntitlementSnapshotJson);
            if (samePurchase.Value && package.EntitlementStatus == 1 && packageSnapshot is not null
                && PackageEntitlementSnapshots.IsComplete(orderSnapshot, package.PackageId, item.Price)
                && (orderSnapshot!.TotalUses != package.TotalUses
                    || !orderSnapshot.Services.Select(service => service.ServiceId).ToHashSet()
                        .SetEquals(packageSnapshot.Services.Select(service => service.ServiceId))))
                return Conflict("Quyền lợi đã xác minh của đơn và gói không khớp; cần xử lý riêng, không thể liên kết.");

            if (samePurchase.Value) package.OrderItemId = item.Id;
            context.LegacyPurchaseReviews.Add(new LegacyPurchaseReview
            {
                OrderItemId = item.Id,
                PetPackageId = package.Id,
                SamePurchase = samePurchase.Value,
                EvidenceNote = evidenceNote.Trim(),
                ReviewedByUserId = actorId.Value,
                ReviewedAt = DateTime.Now
            });
            await context.SaveChangesAsync();
            var finalized = await orderBillingService.EnsurePaidOrderFinalizedAsync(item.OrderId);
            await transaction.CommitAsync();
            TempData["Success"] = finalized
                ? "Đã lưu kết quả đối chiếu và kiểm tra cấp quyền lợi đơn hàng."
                : "Đã lưu kết quả đối chiếu. Đơn có thể vẫn cần thanh toán hoặc đối soát thêm trước khi cấp.";
            return RedirectToAction("OrderDetails", "Commerce", new { id = item.OrderId });
        }

        [HttpPost]
        [Authorize(Roles = "admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VerifyLegacyComboOrderItem(
            int id,
            List<int>? serviceIds,
            int validityDays,
            int? totalUses,
            bool unlimitedUses,
            string? evidenceNote,
            Dictionary<int, string>? serviceNames,
            Dictionary<int, byte>? serviceTypes,
            Dictionary<int, int>? serviceDurations)
        {
            if (!(await authorizationService.AuthorizeAsync(User, "orders.update")).Succeeded)
                return Forbid();
            serviceIds = serviceIds?.Distinct().ToList() ?? [];
            if (serviceIds.Count == 0 || validityDays < 1 || (!unlimitedUses && totalUses is not > 0)
                || string.IsNullOrWhiteSpace(evidenceNote) || evidenceNote.Trim().Length > 1000
                || serviceIds.Any(serviceId => serviceNames is null || !serviceNames.TryGetValue(serviceId, out var name)
                    || string.IsNullOrWhiteSpace(name) || name.Trim().Length > 255
                    || serviceTypes is null || !serviceTypes.TryGetValue(serviceId, out var type)
                    || type is not (ServiceTypes.Medical or ServiceTypes.Care)
                    || serviceDurations is null || !serviceDurations.TryGetValue(serviceId, out var duration)
                    || duration is < 1 or > 10000))
            {
                TempData["Error"] = "Đối soát cần có ít nhất một dịch vụ, thời hạn, số lượt và nguồn bằng chứng hợp lệ.";
                return RedirectToAction("OrderDetails", "Commerce", new { id = await context.OrderItems
                    .Where(item => item.Id == id).Select(item => item.OrderId).FirstOrDefaultAsync() });
            }

            await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var item = await context.OrderItems
                .Include(orderItem => orderItem.Order).ThenInclude(order => order!.Payments)
                .FirstOrDefaultAsync(orderItem => orderItem.Id == id);
            if (item?.Order is null || item.ServicePackageId is null || item.Order.Status == OrderStatuses.Cancelled)
                return NotFound();
            if (!string.IsNullOrWhiteSpace(item.EntitlementSnapshotJson) || item.EntitlementVerifiedAt.HasValue)
            {
                TempData["Error"] = "Dòng Combo đã có snapshot; không thể ghi đè, cần kiểm tra riêng.";
                await transaction.RollbackAsync();
                return RedirectToAction("OrderDetails", "Commerce", new { id = item.OrderId });
            }

            var services = await context.Services.Where(service => serviceIds.Contains(service.Id)).ToListAsync();
            if (services.Count != serviceIds.Count)
                return BadRequest(new { success = false, message = "Danh sách dịch vụ có mã không tồn tại." });

            var now = DateTime.Now;
            var existingPetPackage = await context.PetPackages.FirstOrDefaultAsync(package => package.OrderItemId == item.Id);
            var existingSnapshot = PackageEntitlementSnapshots.Deserialize(existingPetPackage?.EntitlementSnapshotJson);
            if (existingPetPackage?.EntitlementStatus == 1 && existingSnapshot is not null)
            {
                if (!existingSnapshot.Services.Select(service => service.ServiceId).ToHashSet().SetEquals(serviceIds)
                    || existingPetPackage.TotalUses != (unlimitedUses ? null : totalUses)
                    || existingSnapshot.Services.Any(service => service.Name != serviceNames![service.ServiceId].Trim()
                        || service.ServiceType != serviceTypes![service.ServiceId]
                        || service.DurationMinutes != serviceDurations![service.ServiceId]))
                {
                    TempData["Error"] = "Quyền lợi của gói thú cưng đã xác minh không khớp bằng chứng đơn hàng; không thể ghi đè.";
                    return RedirectToAction("OrderDetails", "Commerce", new { id = item.OrderId });
                }
            }
            var snapshot = new PackageEntitlementSnapshot
            {
                PackageId = item.ServicePackageId.Value,
                PackageName = item.ItemName,
                PurchasePrice = item.Price,
                ValidityDays = validityDays,
                TotalUses = unlimitedUses ? null : totalUses,
                DurationMinutes = null,
                CapturedAt = now,
                IsReconciledFromEvidence = true,
                Services = existingPetPackage?.EntitlementStatus == 1 && existingSnapshot is not null
                    ? existingSnapshot.Services
                    : services.OrderBy(service => service.Id).Select(service => new PackageEntitlementServiceSnapshot
                {
                    ServiceId = service.Id,
                    Name = serviceNames![service.Id].Trim(),
                    ServiceType = serviceTypes![service.Id],
                    DurationMinutes = serviceDurations![service.Id],
                    Price = 0
                }).ToList()
            };
            item.EntitlementSnapshotJson = PackageEntitlementSnapshots.Serialize(snapshot);
            item.EntitlementVerificationNote = evidenceNote.Trim();
            item.EntitlementVerifiedAt = now;
            item.EntitlementVerifiedByUserId = User.GetUserId();
            await context.SaveChangesAsync();
            var paid = item.Order.Payments.Where(payment => payment.Status == PaymentStatuses.Completed)
                .Sum(payment => payment.Amount);
            if (paid >= item.Order.TotalAmount)
            {
                var finalized = await orderBillingService.EnsurePaidOrderFinalizedAsync(item.OrderId);
                if (!finalized)
                {
                    await transaction.RollbackAsync();
                    TempData["Error"] = "Không thể lưu đối soát và cấp quyền lợi; cần kiểm tra đơn hàng trước khi xác nhận lại.";
                    return RedirectToAction("OrderDetails", "Commerce", new { id = item.OrderId });
                }
            }

            await transaction.CommitAsync();
            TempData["Success"] = "Đã đối soát Combo bằng chứng Admin cung cấp. Giá trị đơn hàng không thay đổi.";
            return RedirectToAction("OrderDetails", "Commerce", new { id = item.OrderId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> CreatePetPackage(PetPackage model) => SavePetPackage(model);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> EditPetPackage(PetPackage model) => SavePetPackage(model);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> EditPetPackage(int id, PetPackage model) => SavePetPackage(model);
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "pet_packages.delete")]
        public async Task<IActionResult> DeletePetPackage(int id)
        {
            var pp = await context.PetPackages.FindAsync(id);
            if (pp != null)
            {
                pp.Status = 0;
                TempData["Success"] = "Đã vô hiệu hóa gói thú cưng; lịch sử mua, quyền lợi và lượt sử dụng được giữ nguyên.";
                await context.SaveChangesAsync();
            }
            return RedirectToAction(nameof(PetPackages));
        }

        [HttpGet]
        public async Task<IActionResult> GetActivePetPackage(int petId, int? packageId, DateTime? appointmentDate)
        {
            var serviceDate = (appointmentDate ?? DateTime.Today).Date;
            var activePackages = await context.PetPackages
                .Include(pp => pp.ServicePackage)
                    .ThenInclude(package => package!.ServicePackageServices)
                        .ThenInclude(mapping => mapping.Service)
                .AsNoTracking()
                .Where(pp => pp.PetId == petId && pp.Status == 1)
                .OrderBy(pp => pp.EndDate)
                .ThenBy(pp => pp.StartDate)
                .ToListAsync();

            if (activePackages.Count == 0)
            {
                return Json(new { success = false });
            }

            var serviceCoverage = activePackages
                .SelectMany(pp => (pp.ServicePackage?.ServicePackageServices ?? [])
                    .Where(mapping => mapping.Service is not null).Select(mapping => new
                {
                    serviceId = mapping.ServiceId,
                    petPackageId = pp.Id,
                    packageName = pp.ServicePackage!.Name,
                    endDate = pp.EndDate
                }))
                .GroupBy(item => item.serviceId)
                .Select(group => group.OrderBy(item => item.endDate).First())
                .ToList();

            return Json(new {
                success = true,
                packages = activePackages.Select(pp =>
                {
                    var services = pp.ServicePackage?.ServicePackageServices
                        .Where(mapping => mapping.Service is not null).Select(mapping => mapping.Service!).ToList() ?? [];
                    return new
                    {
                    petPackageId = pp.Id,
                    packageId = pp.PackageId,
                    packageName = pp.ServicePackage?.Name,
                    endDate = pp.EndDate.ToString("dd/MM/yyyy"),
                    isWithinDateRange = pp.StartDate.Date <= serviceDate && pp.EndDate.Date >= serviceDate,
                    endDateValue = pp.EndDate.ToString("yyyy-MM-dd"),
                    startDateValue = pp.StartDate.ToString("yyyy-MM-dd"),
                    totalUses = pp.TotalUses,
                    usedUses = pp.UsedUses,
                    remainingUses = pp.TotalUses.HasValue ? Math.Max(0, pp.TotalUses.Value - pp.UsedUses) : (int?)null,
                    canUse = pp.StartDate.Date <= serviceDate && pp.EndDate.Date >= serviceDate,
                    isUnlimited = true,
                    serviceIds = services.Select(item => item.Id).ToArray(),
                    serviceTypes = services.Select(item => new { serviceId = item.Id, serviceName = item.Name, serviceType = item.ServiceType, durationMinutes = item.DurationMinutes }).ToArray()
                    };
                }),
                serviceCoverage = serviceCoverage.Select(item => new
                {
                    item.serviceId,
                    item.petPackageId,
                    item.packageName,
                    endDate = item.endDate.ToString("dd/MM/yyyy")
                })
            });
        }

        [HttpGet]
        public async Task<IActionResult> GetPetPackageDetails(int id)
        {
            var pp = await context.PetPackages
                .Include(x => x.Pet)
                    .ThenInclude(p => p!.User)
                .Include(x => x.ServicePackage)
                    .ThenInclude(sp => sp!.ServicePackageServices)
                        .ThenInclude(sps => sps.Service)
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id);

            if (pp == null)
            {
                return Json(new { success = false, message = "Không tìm thấy gói dịch vụ thú cưng." });
            }

            var services = pp.ServicePackage?.ServicePackageServices?
                .Where(sps => sps.Service != null)
                .Select(sps => new { sps.ServiceId, name = sps.Service!.Name, duration = sps.Service.DurationMinutes, price = sps.Service.Price })
                .ToList() ?? new();
            var unavailableServiceIds = await context.Services.AsNoTracking()
                .Where(service => service.IsUnavailable && services.Select(item => item.ServiceId).Contains(service.Id))
                .Select(service => service.Id).ToListAsync();
            var resolutions = await context.PetPackageEntitlementResolutions.AsNoTracking()
                .Where(resolution => resolution.PetPackageId == pp.Id)
                .OrderByDescending(resolution => resolution.CreatedAt)
                .Select(resolution => new { resolution.Id, resolution.ServiceId, resolution.ResolutionType, resolution.Details, resolution.Status, resolution.CustomerConsentedAt, resolution.ConfirmedAt })
                .ToListAsync();

            string statusText = pp.Status switch
            {
                1 when pp.EndDate.Date < DateTime.Today => "Hết hạn",
                1 when pp.StartDate.Date > DateTime.Today => "Chưa đến ngày bắt đầu",
                1 => "Hoạt động",
                0 => "Chờ xác nhận",
                _ => "Hết hạn / Ngừng"
            };

            return Json(new {
                success = true,
                petName = pp.Pet?.Name ?? "N/A",
                species = pp.Pet?.Species ?? "N/A",
                ownerName = pp.Pet?.User?.FullName ?? pp.Pet?.User?.Username ?? "N/A",
                packageName = pp.ServicePackage?.Name ?? "N/A",
                status = statusText,
                purchasedAt = pp.VerifiedPurchaseDate?.ToString("dd/MM/yyyy") ?? "Không có thông tin",
                startDate = pp.StartDate.ToString("dd/MM/yyyy"),
                endDate = pp.EndDate.ToString("dd/MM/yyyy"),
                startDateIso = pp.StartDate.ToString("yyyy-MM-dd"),
                endDateIso = pp.EndDate.ToString("yyyy-MM-dd"),
                usedUses = pp.UsedUses,
                totalUses = pp.TotalUses,
                services,
                unavailableServiceIds,
                resolutions
            });
        }

        [HttpGet]
        [Authorize(Policy = "appointments.view")]
        public async Task<IActionResult> Appointments(int? petId, int? packageId, int? status, int? kind, string? search, string? sortOrder)
        {
            SetNav("Quản lý Lịch hẹn", "Appointments", "ServiceMedical");
            sortOrder = string.Equals(sortOrder, "oldest", StringComparison.OrdinalIgnoreCase) ? "oldest" : "newest";
            var pets = await context.Pets
                .Include(p => p.User)
                .AsNoTracking()
                .ToListAsync();
            if (petId is > 0 && pets.All(p => p.Id != petId.Value))
            {
                return NotFound();
            }

            var query = context.Appointments
                .Include(a => a.Pet)
                    .ThenInclude(p => p!.User)
                .Include(a => a.Veterinarian)
                    .ThenInclude(v => v!.User)
                .Include(a => a.AppointmentServices)
                    .ThenInclude(aps => aps.Service)
                .Include(a => a.Deposits)
                .AsNoTracking()
                .AsQueryable();

            if (petId.HasValue)
            {
                query = query.Where(a => a.PetId == petId.Value);
            }

            if (status.HasValue)
            {
                query = query.Where(a => a.Status == status.Value);
            }

            if (kind == AppointmentKinds.Medical)
            {
                query = query.Where(a =>
                    a.AppointmentServices.Any(service => service.Service != null && service.Service.ServiceType == ServiceTypes.Medical) &&
                    !a.AppointmentServices.Any(service => service.Service != null && service.Service.ServiceType == ServiceTypes.Care));
            }
            else if (kind == AppointmentKinds.Care)
            {
                query = query.Where(a =>
                    a.AppointmentServices.Any(service => service.Service != null && service.Service.ServiceType == ServiceTypes.Care) &&
                    !a.AppointmentServices.Any(service => service.Service != null && service.Service.ServiceType == ServiceTypes.Medical));
            }
            else if (kind == AppointmentKinds.Mixed)
            {
                query = query.Where(a =>
                    a.AppointmentServices.Any(service => service.Service != null && service.Service.ServiceType == ServiceTypes.Medical) &&
                    a.AppointmentServices.Any(service => service.Service != null && service.Service.ServiceType == ServiceTypes.Care));
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var s = search.Trim().ToLower();
                query = query.Where(a =>
                    (a.Pet != null && a.Pet.Name.ToLower().Contains(s)) ||
                    (a.Pet != null && a.Pet.User != null && ((a.Pet.User.FullName != null && a.Pet.User.FullName.ToLower().Contains(s)) || a.Pet.User.Username.ToLower().Contains(s))) ||
                    (a.Reason != null && a.Reason.ToLower().Contains(s))
                );
            }

            var orderedQuery = sortOrder == "oldest"
                ? query.OrderBy(a => a.AppointmentDate).ThenBy(a => a.AppointmentTime)
                : query.OrderByDescending(a => a.AppointmentDate).ThenByDescending(a => a.AppointmentTime);
            var appointments = await orderedQuery.ToListAsync();

            ViewBag.Pets = pets;
            ViewBag.SelectedPetId = petId;
            ViewBag.SelectedPackageId = packageId;
            ViewBag.SelectedStatus = status;
            ViewBag.SelectedKind = kind;
            ViewBag.Search = search;
            ViewBag.SelectedSortOrder = sortOrder;
            ViewBag.Veterinarians = await context.Veterinarians.Include(v => v.User).AsNoTracking().ToListAsync();
            ViewBag.ServicePackages = await context.ServicePackages.AsNoTracking().ToListAsync();
            ViewBag.Services = await context.Services.AsNoTracking().ToListAsync();
            ViewBag.CanRefundDeposit = (await authorizationService.AuthorizeAsync(User, "appointments.refund-deposit")).Succeeded;
            ViewBag.CanEditPaidServices = (await authorizationService.AuthorizeAsync(User, "appointments.edit-paid-services")).Succeeded;
            return View(appointments);
        }

        [HttpGet]
        public async Task<IActionResult> AvailableAppointmentSlots(DateTime date, int durationMinutes, bool careOnly, int? excludeAppointmentId)
        {
            if (!(await authorizationService.AuthorizeAsync(User, "appointments.create")).Succeeded &&
                !(await authorizationService.AuthorizeAsync(User, "appointments.update")).Succeeded)
                return StatusCode(403, new { success = false, message = "Bạn không có quyền thực hiện thao tác này." });
            if (date.Date < DateTime.Today || durationMinutes <= 0) return Json(Array.Empty<object>());
            var appointments = await context.Appointments.AsNoTracking()
                .Where(a => a.Id != excludeAppointmentId && a.AppointmentDate == date.Date &&
                    (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed))
                .ToListAsync();
            var vets = await context.Veterinarians.AsNoTracking().Include(v => v.User)
                .Where(v => v.Status == "active").ToListAsync();
            var now = DateTime.Now;
            return Json(AppointmentSlotCatalog.All.Select(slot =>
            {
                var end = slot.Start.Add(TimeSpan.FromMinutes(durationMinutes));
                var overlapping = appointments.Where(a => AppointmentTimeRules.IsHoldingSlot(a, now) &&
                    AppointmentTimeRules.Overlaps(slot.Start, end, a.AppointmentTime, a.EndTime)).ToList();
                var availableVets = vets.Where(v => overlapping.All(a => a.VetId != v.Id))
                    .Select(v => new { id = v.Id, name = v.User?.FullName ?? v.User?.Username ?? $"Bác sĩ #{v.Id}" }).ToList();
                var reason = AppointmentTimeRules.WorkingHoursError(slot.Start, durationMinutes) ??
                    (careOnly ? overlapping.Count(a => a.VetId == null) >= AppointmentSlotCatalog.CareSlotCapacity ? "Kín lịch chăm sóc" : null
                        : availableVets.Count == 0 ? "Không có bác sĩ rảnh" : null);
                return new { value = slot.Start.ToString(@"hh\:mm"), label = $"{slot.Start:hh\\:mm} - {end:hh\\:mm}", available = reason == null, reason, vets = availableVets };
            }));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReceiveAppointmentDeposit(int id)
        {
            if (!(await authorizationService.AuthorizeAsync(User, "appointments.update")).Succeeded)
                return StatusCode(403, "Bạn không có quyền thực hiện thao tác này.");
            var result = await appointmentLifecycle.ReceiveCashAsync(id, User.GetUserId()!.Value);
            TempData[result.Success ? "Success" : "Error"] = result.Success ? "Đã nhận cọc tiền mặt." : result.Error;
            return RedirectToAction(nameof(Appointments));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ConfirmAppointmentRefund(int depositId, string? reference)
        {
            if (!(await authorizationService.AuthorizeAsync(User, "appointments.refund-deposit")).Succeeded)
                return StatusCode(403, "Bạn không có quyền thực hiện thao tác này.");
            var result = await appointmentLifecycle.ConfirmRefundAsync(depositId, User.GetUserId()!.Value, reference?.Trim());
            TempData[result.Success ? "Success" : "Error"] = result.Success ? "Đã xác nhận hoàn cọc." : result.Error;
            return RedirectToAction(nameof(Appointments));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AppointmentNoShow(int id)
        {
            if (!(await authorizationService.AuthorizeAsync(User, "appointments.update")).Succeeded)
                return StatusCode(403, "Bạn không có quyền thực hiện thao tác này.");
            var result = await appointmentLifecycle.CancelAsync(id, User.GetUserId()!.Value, "Admin", "Khách không đến", "no_show");
            TempData[result.Success ? "Success" : "Error"] = result.Success ? "Đã ghi nhận khách không đến." : result.Error;
            return RedirectToAction(nameof(Appointments));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangeAppointmentStatus(int id, byte status, string? reasonType, string? settlementMethod)
        {
            if (!(await authorizationService.AuthorizeAsync(User, "appointments.update")).Succeeded)
                return StatusCode(403, "Bạn không có quyền thực hiện thao tác này.");
            if (status == AppointmentStatus.Cancelled)
            {
                var result = await appointmentLifecycle.CancelAsync(id, User.GetUserId()!.Value, "Admin",
                    reasonType == "customer" ? "Khách yêu cầu hủy" : "Phòng khám hủy", reasonType ?? "");
                TempData[result.Success ? "Success" : "Error"] = result.Success ? "Hủy lịch hẹn thành công!" : result.Error;
                return RedirectToAction(nameof(Appointments));
            }
            if (status == AppointmentStatus.Completed)
            {
                var result = await appointmentLifecycle.CompleteAsync(id, User.GetUserId()!.Value, settlementMethod);
                TempData[result.Success ? "Success" : "Error"] = result.Success ? "Hoàn thành lịch hẹn thành công!" : result.Error;
                return RedirectToAction(nameof(Appointments));
            }
            await using var appointmentStatusTransaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var appt = await context.Appointments
                .Include(appointment => appointment.AppointmentServices)
                .FirstOrDefaultAsync(appointment => appointment.Id == id);
            if (appt == null)
            {
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return Json(new { success = false, message = "Không tìm thấy lịch hẹn." });
                }
                TempData["Error"] = "Không tìm thấy lịch hẹn.";
                return RedirectToAction(nameof(Appointments));
            }

            if (!AppointmentStatus.CanTransition(appt.Status, status))
            {
                const string errorMessage = "Không thể chuyển trạng thái lịch hẹn lùi hoặc bỏ qua bước. Chỉ lịch chờ xác nhận được xác nhận/hủy; lịch đã xác nhận mới được hoàn thành.";
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return Json(new { success = false, message = errorMessage });
                }
                TempData["Error"] = errorMessage;
                return RedirectToAction(nameof(Appointments));
            }

            if (status == AppointmentStatus.Confirmed && appt.DepositAmount > 0 && appt.DepositStatus != DepositStatus.Paid)
            {
                TempData["Error"] = "Không thể xác nhận lịch khi chưa nhận tiền cọc.";
                return RedirectToAction(nameof(Appointments));
            }
            if (appt.AppointmentDate.Date.Add(appt.AppointmentTime) <= DateTime.Now)
            {
                TempData["Error"] = "Không thể xác nhận lịch đã quá giờ hẹn.";
                return RedirectToAction(nameof(Appointments));
            }
            if (status == AppointmentStatus.Confirmed && appt.VetId.HasValue) {
                var others = await context.Appointments.Where(a => a.Id != appt.Id && a.VetId == appt.VetId && a.AppointmentDate.Date == appt.AppointmentDate.Date && (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed)).ToListAsync();
                if (others.Any(a => AppointmentTimeRules.IsHoldingSlot(a, DateTime.Now) && AppointmentTimeRules.Overlaps(appt.AppointmentTime, appt.EndTime, a.AppointmentTime, a.EndTime))) {
                    const string errorMessage = "Bác sĩ đã có lịch đã xác nhận trong khoảng thời gian này.";
                    if (Request.Headers["X-Requested-With"] == "XMLHttpRequest") return Json(new { success = false, message = errorMessage });
                    TempData["Error"] = errorMessage; return RedirectToAction(nameof(Appointments));
                }
            }
            else if (status == AppointmentStatus.Confirmed && appt.VetId == null)
            {
                var overlappingCare = await context.Appointments
                    .Where(a => a.Id != appt.Id && a.VetId == null &&
                        a.AppointmentDate.Date == appt.AppointmentDate.Date &&
                        (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed))
                    .ToListAsync();
                var concurrentCare = overlappingCare.Count(a => AppointmentTimeRules.IsHoldingSlot(a, DateTime.Now) && AppointmentTimeRules.Overlaps(
                    appt.AppointmentTime, appt.EndTime, a.AppointmentTime, a.EndTime));
                if (concurrentCare >= AppointmentSlotCatalog.CareSlotCapacity)
                {
                    const string errorMessage = "Kín lịch chăm sóc trong khoảng thời gian này.";
                    if (Request.Headers["X-Requested-With"] == "XMLHttpRequest") return Json(new { success = false, message = errorMessage });
                    TempData["Error"] = errorMessage;
                    return RedirectToAction(nameof(Appointments));
                }
            }

            appt.Status = status;
            await context.SaveChangesAsync();
            await appointmentStatusTransaction.CommitAsync();
            await emailService.SendAppointmentStatusChangedAsync(appt.Id);

            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return Json(new { success = true, message = "Cập nhật trạng thái lịch hẹn thành công!" });
            }
            TempData["Success"] = "Cập nhật trạng thái lịch hẹn thành công!";
            return RedirectToAction(nameof(Appointments));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "appointments.create")]
        public async Task<IActionResult> SaveAppointment(Appointment model, int? ServicePackageId, List<int>? serviceIds, bool cashDeposit = false, int? petPackageId = null)
        {
            var requiredPolicy = model.Id > 0 ? "appointments.update" : "appointments.create";
            if (!(await authorizationService.AuthorizeAsync(User, requiredPolicy)).Succeeded)
                return StatusCode(403, new { success = false, message = "Bạn không có quyền thực hiện thao tác này." });
            serviceIds ??= new List<int>();
            await using var usageTransaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var existingAppointment = model.Id > 0
                ? await context.Appointments.Include(appointment => appointment.AppointmentServices).Include(appointment => appointment.Deposits)
                    .FirstOrDefaultAsync(appointment => appointment.Id == model.Id)
                : null;
            if (model.Id > 0 && (existingAppointment is null
                || existingAppointment.Status is AppointmentStatus.Completed or AppointmentStatus.Cancelled))
            {
                return Json(new { success = false, message = "Không thể sửa lịch đã hoàn thành, đã hủy hoặc không tồn tại." });
            }
            if (existingAppointment is not null)
            {
                if (existingAppointment.PetId != model.PetId)
                    return Json(new { success = false, message = "Không thể đổi thú cưng của lịch hẹn." });
                if (existingAppointment.DepositStatus == DepositStatus.Paid &&
                    !existingAppointment.AppointmentServices.Select(s => s.ServiceId).ToHashSet().SetEquals(serviceIds) &&
                    !(await authorizationService.AuthorizeAsync(User, "appointments.edit-paid-services")).Succeeded)
                    return StatusCode(403, new { success = false, message = "Bạn không có quyền thực hiện thao tác này." });
                if (existingAppointment.DepositStatus == DepositStatus.Paid &&
                    existingAppointment.Reason != model.Reason &&
                    !(await authorizationService.AuthorizeAsync(User, "appointments.edit-paid-services")).Succeeded)
                    return StatusCode(403, new { success = false, message = "Bạn không có quyền thực hiện thao tác này." });
            }

            var activePetPackages = await context.PetPackages
                .AsNoTracking()
                .Include(package => package.ServicePackage)
                    .ThenInclude(package => package!.ServicePackageServices)
                .Where(package => package.PetId == model.PetId && package.Status == 1
                    && package.StartDate <= model.AppointmentDate.Date && package.EndDate >= model.AppointmentDate.Date)
                .OrderBy(package => package.EndDate).ThenBy(package => package.StartDate).ThenBy(package => package.Id)
                .ToListAsync();

            serviceIds = serviceIds.Distinct().ToList();
            if (serviceIds.Count == 0)
            {
                const string errorMessage = "Vui lòng chọn ít nhất một dịch vụ.";
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return Json(new { success = false, message = errorMessage });
                }
                ModelState.AddModelError("serviceIds", errorMessage);
            }

            var selectedServices = await context.Services
                .Where(service => serviceIds.Contains(service.Id) && !service.IsUnavailable)
                .ToListAsync();
            if (selectedServices.Count != serviceIds.Count)
            {
                const string errorMessage = "Một hoặc nhiều dịch vụ đã chọn không tồn tại.";
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return Json(new { success = false, message = errorMessage });
                }
                ModelState.AddModelError("serviceIds", errorMessage);
            }

            var packageByService = new Dictionary<int, int>();
            var selectedPackage = petPackageId.HasValue
                ? activePetPackages.FirstOrDefault(package => package.Id == petPackageId.Value)
                : null;
            if (petPackageId.HasValue && selectedPackage is null)
                return Json(new { success = false, message = "Combo đã hết hạn hoặc không còn khả dụng. Vui lòng tải lại." });
            if (selectedPackage is not null)
            {
                foreach (var service in selectedServices.Where(service => selectedPackage.ServicePackage!.ServicePackageServices
                             .Any(item => item.ServiceId == service.Id)))
                {
                    packageByService[service.Id] = selectedPackage.Id;
                }
            }
            if (existingAppointment is not null)
            {
                var existingServiceMap = existingAppointment.AppointmentServices.ToDictionary(service => service.ServiceId);
                if (!existingServiceMap.Keys.ToHashSet().SetEquals(serviceIds))
                    return Json(new { success = false, message = "Không thể thay đổi dịch vụ của lịch đã tạo; lịch sử sử dụng phải được giữ nguyên." });
                packageByService.Clear();
                foreach (var service in existingServiceMap.Values.Where(service => service.PetPackageId.HasValue))
                    packageByService[service.ServiceId] = service.PetPackageId!.Value;
            }
            if (selectedServices.Any(service => service.Status != 1 && !packageByService.ContainsKey(service.Id)))
            {
                const string errorMessage = "Dịch vụ đã ngừng bán và không thuộc Combo đang sử dụng.";
                return Json(new { success = false, message = errorMessage });
            }
            if (selectedServices.Count != serviceIds.Count)
            {
                const string errorMessage = "Dịch vụ không thể cung cấp hoặc không tồn tại.";
                return Json(new { success = false, message = errorMessage });
            }
            var needsVet = AppointmentServiceRules.RequiresVet(selectedServices);
            if (needsVet)
            {
                if (!model.VetId.HasValue || model.VetId.Value <= 0)
                {
                    const string errorMessage = "Vui lòng chọn bác sĩ phụ trách.";
                    if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                    {
                        return Json(new { success = false, message = errorMessage });
                    }
                    ModelState.AddModelError("VetId", errorMessage);
                }
                else if (!await context.Veterinarians.AnyAsync(v => v.Id == model.VetId.Value && v.Status == "active"))
                {
                    const string errorMessage = "Bác sĩ không tồn tại hoặc không còn hoạt động.";
                    if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                    {
                        return Json(new { success = false, message = errorMessage });
                    }
                    ModelState.AddModelError("VetId", errorMessage);
                }
            }
            else
            {
                model.VetId = null;
            }

            model.DurationMinutes = existingAppointment?.DurationMinutes ?? AppointmentTimeRules.TotalDuration(selectedServices);
            if (model.AppointmentDate.Date.Add(model.AppointmentTime) <= DateTime.Now &&
                (existingAppointment is null || existingAppointment.AppointmentDate.Date != model.AppointmentDate.Date ||
                 existingAppointment.AppointmentTime != model.AppointmentTime))
                ModelState.AddModelError("AppointmentTime", "Không thể đặt lịch trong quá khứ.");
            if (!AppointmentSlotCatalog.IsValid(model.AppointmentTime))
                ModelState.AddModelError("AppointmentTime", "Vui lòng chọn một khung giờ có sẵn.");
            else if (!AppointmentTimeRules.FitsWorkingHours(model.AppointmentTime, model.DurationMinutes))
                ModelState.AddModelError("AppointmentTime", $"Các dịch vụ đã chọn kéo dài {model.DurationMinutes} phút: {AppointmentTimeRules.WorkingHoursError(model.AppointmentTime, model.DurationMinutes)}.");

            var otherAppointments = await context.Appointments.AsNoTracking()
                .Where(a => a.Id != model.Id && a.AppointmentDate.Date == model.AppointmentDate.Date &&
                    (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed))
                .ToListAsync();
            var endTime = model.AppointmentTime.Add(TimeSpan.FromMinutes(model.DurationMinutes));
            bool petOverlap = otherAppointments.Any(a => a.PetId == model.PetId &&
                AppointmentTimeRules.Overlaps(model.AppointmentTime, endTime, a.AppointmentTime, a.EndTime));
            if (petOverlap) ModelState.AddModelError("AppointmentTime", "Thú cưng này đã có lịch hẹn trùng thời gian.");

            bool doctorOverlap = needsVet && model.VetId.HasValue && otherAppointments.Any(a => a.VetId == model.VetId &&
                AppointmentTimeRules.IsHoldingSlot(a, DateTime.Now) &&
                AppointmentTimeRules.Overlaps(model.AppointmentTime, endTime, a.AppointmentTime, a.EndTime));
            if (doctorOverlap) ModelState.AddModelError("AppointmentTime", "Bác sĩ đã có lịch đã xác nhận trong khoảng thời gian này.");

            bool careCapacityExceeded = !needsVet && otherAppointments.Count(a => a.VetId == null && AppointmentTimeRules.IsHoldingSlot(a, DateTime.Now) &&
                AppointmentTimeRules.Overlaps(model.AppointmentTime, endTime, a.AppointmentTime, a.EndTime)) >= AppointmentSlotCatalog.CareSlotCapacity;
            if (careCapacityExceeded) ModelState.AddModelError("AppointmentTime", "Kín lịch chăm sóc trong khoảng thời gian này.");
            if (!ModelState.IsValid)
            {
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return BadRequest(ModelState);
                }
                SetNav("Quản lý Lịch hẹn", "Appointments", "ServiceMedical");
                var appointments = await context.Appointments
                    .Include(a => a.Pet)
                        .ThenInclude(p => p!.User)
                    .Include(a => a.Veterinarian)
                        .ThenInclude(v => v!.User)
                    .Include(a => a.AppointmentServices)
                        .ThenInclude(asv => asv.Service)
                    .AsNoTracking()
                    .ToListAsync();
                ViewBag.Pets = await context.Pets.AsNoTracking().ToListAsync();
                ViewBag.Veterinarians = await context.Veterinarians.Include(v => v.User).AsNoTracking().ToListAsync();
                ViewBag.ServicePackages = await context.ServicePackages.AsNoTracking().ToListAsync();
                ViewBag.Services = await context.Services.AsNoTracking().ToListAsync();
                ViewBag.ShowModal = "appointmentModal";
                return View("Appointments", appointments);
            }

            var pet = await context.Pets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == model.PetId);
            if (pet != null)
            {
                model.UserId = pet.UserId;
            }

            var oldServices = existingAppointment?.AppointmentServices.ToDictionary(s => s.ServiceId);
            var selectedServiceMap = selectedServices.ToDictionary(service => service.Id);
            var bookedPrices = serviceIds.ToDictionary(serviceId => serviceId, serviceId =>
            {
                var packageId = packageByService.GetValueOrDefault(serviceId);
                if (oldServices is not null && oldServices.TryGetValue(serviceId, out var old) &&
                    (old.PetPackageId ?? 0) == packageId)
                    return old.PriceAtBooking;
                return packageId > 0 ? 0m : selectedServiceMap[serviceId].Price;
            });
            if (existingAppointment?.DepositStatus == DepositStatus.Paid &&
                oldServices is not null && oldServices.Keys.ToHashSet().SetEquals(serviceIds) &&
                serviceIds.Any(id => bookedPrices[id] != oldServices[id].PriceAtBooking ||
                    (oldServices[id].PetPackageId ?? 0) != packageByService.GetValueOrDefault(id)))
                return Json(new { success = false, message = "Không thể thay đổi quyền lợi Combo của lịch đã cọc khi chỉ đổi giờ hoặc bác sĩ." });

            var calculatedDeposit = AppointmentDeposit.Calculate(bookedPrices.Values);
            if (existingAppointment?.Status == AppointmentStatus.Confirmed &&
                existingAppointment.DepositStatus != DepositStatus.Paid && calculatedDeposit > 0)
                return Json(new { success = false, message = "Không thể thêm dịch vụ cần cọc vào lịch đã xác nhận nhưng chưa cọc." });
            var now = DateTime.Now;
            Appointment appointment;
            if (existingAppointment is not null)
            {
                existingAppointment.PetId = model.PetId;
                existingAppointment.UserId = model.UserId;
                existingAppointment.VetId = model.VetId;
                existingAppointment.AppointmentDate = model.AppointmentDate;
                existingAppointment.AppointmentTime = model.AppointmentTime;
                existingAppointment.DurationMinutes = model.DurationMinutes;
                existingAppointment.Reason = model.Reason;
                appointment = existingAppointment;
            }
            else
            {
                appointment = new Appointment
                {
                    PetId = model.PetId,
                    UserId = model.UserId,
                    VetId = model.VetId,
                    AppointmentDate = model.AppointmentDate,
                    AppointmentTime = model.AppointmentTime,
                    DurationMinutes = model.DurationMinutes,
                    Reason = model.Reason,
                    Status = AppointmentStatus.Pending
                };
                context.Appointments.Add(appointment);
                await context.SaveChangesAsync();
            }

            var appointmentId = appointment.Id;
            foreach (var coveredPetPackageId in existingAppointment is null ? packageByService.Values.Distinct() : Enumerable.Empty<int>())
            {
                var eligible = context.PetPackages
                    .Where(package => package.Id == coveredPetPackageId && package.PetId == model.PetId
                        && package.Status == 1
                        && package.StartDate <= model.AppointmentDate.Date && package.EndDate >= model.AppointmentDate.Date);
                var coveredIds = packageByService.Where(item => item.Value == coveredPetPackageId).Select(item => item.Key).ToList();
                var currentCoverage = await context.ServicePackageServices.CountAsync(item =>
                    item.PackageId == selectedPackage!.PackageId && coveredIds.Contains(item.ServiceId));
                if (!await eligible.AnyAsync() || currentCoverage != coveredIds.Count)
                {
                    await usageTransaction.RollbackAsync();
                    return Json(new { success = false, message = "Combo đã hết hạn hoặc dịch vụ trong Combo đã thay đổi. Vui lòng tải lại." });
                }
            }

            foreach (var serviceId in existingAppointment is null ? serviceIds : Enumerable.Empty<int>())
            {
                var service = selectedServiceMap[serviceId];
                packageByService.TryGetValue(serviceId, out var coveredPetPackageId);
                context.AppointmentServices.Add(new AppointmentService
                {
                    AppointmentId = appointmentId,
                    ServiceId = serviceId,
                    PetPackageId = coveredPetPackageId > 0 ? coveredPetPackageId : null,
                    PriceAtBooking = bookedPrices[serviceId]
                });
            }
            if (existingAppointment is null || appointment.DepositStatus is DepositStatus.Pending or DepositStatus.NotRequired)
            {
                if (existingAppointment is not null && appointment.DepositStatus == DepositStatus.Pending &&
                    appointment.DepositDueAt <= now)
                    return Json(new { success = false, message = "Lịch đã quá hạn thanh toán cọc." });
                if (existingAppointment is null || appointment.DepositAmount != calculatedDeposit)
                {
                    foreach (var old in appointment.Deposits.Where(d => d.Status == DepositTransactionStatus.Pending))
                        old.Status = DepositTransactionStatus.Superseded;
                    appointment.DepositAmount = calculatedDeposit;
                    appointment.DepositStatus = calculatedDeposit > 0 ? DepositStatus.Pending : DepositStatus.NotRequired;
                    appointment.DepositDueAt = calculatedDeposit > 0
                        ? appointment.DepositDueAt ?? now.AddMinutes(AppointmentDeposit.PaymentWindowMinutes) : null;
                    if (calculatedDeposit > 0)
                    {
                        var receiveCash = existingAppointment is null && cashDeposit;
                        if (receiveCash)
                        {
                            appointment.DepositStatus = DepositStatus.Paid;
                            appointment.Status = AppointmentStatus.Confirmed;
                        }
                        context.AppointmentDeposits.Add(new AppointmentDeposit
                        {
                            AppointmentId = appointment.Id,
                            Amount = calculatedDeposit,
                            Method = receiveCash ? "cash" : "vnpay",
                            Status = receiveCash ? DepositTransactionStatus.Completed : DepositTransactionStatus.Pending,
                            CreatedAt = now,
                            PaidAt = receiveCash ? now : null,
                            ReceivedBy = receiveCash ? User.GetUserId() : null,
                            TransactionCode = receiveCash ? null : $"DEP{appointment.Id}T{now:yyyyMMddHHmmssfff}"
                        });
                    }
                }
            }
            await context.SaveChangesAsync();
            await usageTransaction.CommitAsync();
            TempData["Success"] = existingAppointment is null ? "Tạo lịch hẹn thành công!" : "Cập nhật lịch hẹn thành công!";

            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return Json(new { success = true, message = TempData["Success"]?.ToString() });
            }
            return RedirectToAction(nameof(Appointments));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> CreateAppointment(Appointment model, int? ServicePackageId, List<int>? serviceIds, bool cashDeposit = false, int? petPackageId = null) => SaveAppointment(model, ServicePackageId, serviceIds, cashDeposit, petPackageId);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> EditAppointment(Appointment model, int? ServicePackageId, List<int>? serviceIds, int? petPackageId = null) => SaveAppointment(model, ServicePackageId, serviceIds, petPackageId: petPackageId);

        [HttpGet]
        public async Task<IActionResult> GetAppointmentById(int id)
        {
            var appt = await context.Appointments
                .Include(a => a.AppointmentServices)
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == id);

            if (appt == null)
            {
                return Json(new { success = false });
            }

            var serviceIds = appt.AppointmentServices.Select(asv => asv.ServiceId).ToList();

            return Json(new {
                success = true,
                id = appt.Id,
                petId = appt.PetId,
                vetId = appt.VetId,
                appointmentDate = appt.AppointmentDate.ToString("yyyy-MM-dd"),
                appointmentTime = appt.AppointmentTime.ToString(@"hh\:mm"),
                durationMinutes = appt.DurationMinutes,
                reason = appt.Reason,
                status = appt.Status,
                depositStatus = appt.DepositStatus,
                serviceIds = serviceIds
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "appointments.delete")]
        public async Task<IActionResult> DeleteAppointment(int id)
        {
            logger.LogInformation("Appointment deletion blocked to preserve history: {AppointmentId}", id);
            TempData["Error"] = await context.Appointments.AnyAsync(appointment => appointment.Id == id)
                ? "Không thể xóa lịch hẹn vì lịch sử cần được lưu giữ."
                : "Không tìm thấy lịch hẹn cần xóa.";
            return RedirectToAction(nameof(Appointments));
        }

        [HttpGet]
        public async Task<IActionResult> GetServicePrice(int serviceId)
        {
            var service = await context.Services.AsNoTracking().FirstOrDefaultAsync(s => s.Id == serviceId);
            if (service == null)
            {
                return Json(new { success = false });
            }
            return Json(new { success = true, price = service.Price });
        }

        [HttpGet]
        [Authorize(Policy = "pet_health_records.view")]
        public async Task<IActionResult> PetHealthRecords(
            int? petId,
            int? ownerId,
            string? search,
            DateTime? visitDateFrom,
            DateTime? visitDateTo)
        {
            SetNav("Hồ sơ sức khỏe", "PetHealthRecords", "ServiceMedical");
            var selectedPet = petId is > 0
                ? await context.Pets
                    .Include(p => p.User)
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Id == petId.Value)
                : null;
            if (petId is > 0 && selectedPet is null)
            {
                return NotFound();
            }

            IQueryable<PetHealthRecord> healthRecordsQuery = context.PetHealthRecords
                .Include(h => h.Pet)
                    .ThenInclude(p => p!.User)
                .Include(h => h.Veterinarian)
                    .ThenInclude(v => v!.User)
                .AsNoTracking();
            if (selectedPet is not null)
            {
                healthRecordsQuery = healthRecordsQuery.Where(h => h.PetId == selectedPet.Id);
            }
            else if (ownerId.HasValue)
            {
                healthRecordsQuery = healthRecordsQuery.Where(h => h.Pet != null && h.Pet.UserId == ownerId.Value);
            }
            if (!string.IsNullOrWhiteSpace(search))
            {
                var keyword = search.Trim();
                healthRecordsQuery = healthRecordsQuery.Where(record =>
                    (record.Pet != null &&
                        ((record.Pet.Name != null && record.Pet.Name.Contains(keyword)) ||
                         (record.Pet.User != null && record.Pet.User.FullName != null && record.Pet.User.FullName.Contains(keyword)))) ||
                    record.Diagnosis!.Contains(keyword) ||
                    record.Treatment!.Contains(keyword));
            }
            if (visitDateFrom.HasValue)
            {
                healthRecordsQuery = healthRecordsQuery.Where(record => record.VisitDate >= visitDateFrom.Value.Date);
            }
            if (visitDateTo.HasValue)
            {
                healthRecordsQuery = healthRecordsQuery.Where(record => record.VisitDate <= visitDateTo.Value.Date);
            }

            var healthRecords = await healthRecordsQuery
                .OrderByDescending(record => record.VisitDate)
                .ToListAsync();
            ViewBag.Pets = await context.Pets
                .Include(p => p.User)
                .AsNoTracking()
                .ToListAsync();
            ViewBag.Veterinarians = await context.Veterinarians.Include(v => v.User).AsNoTracking().ToListAsync();
            ViewBag.SelectedPet = selectedPet;
            ViewBag.SelectedPetId = selectedPet?.Id;
            ViewBag.SelectedOwnerId = ownerId;
            ViewBag.Search = search;
            ViewBag.VisitDateFrom = visitDateFrom?.ToString("yyyy-MM-dd");
            ViewBag.VisitDateTo = visitDateTo?.ToString("yyyy-MM-dd");
            return View(healthRecords);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "pet_health_records.create")]
        public async Task<IActionResult> SavePetHealthRecord(PetHealthRecord model)
        {
            if (model.Id == 0 && model.VisitDate.Date < DateTime.Today)
            {
                ModelState.AddModelError(nameof(model.VisitDate), "Ngày khám không được là ngày trong quá khứ.");
            }

            if (!ModelState.IsValid)
            {
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return BadRequest(ModelState);
                }
                SetNav("Hồ sơ sức khỏe", "PetHealthRecords", "ServiceMedical");
                var healthRecords = await context.PetHealthRecords
                    .Include(h => h.Pet)
                        .ThenInclude(p => p!.User)
                    .Include(h => h.Veterinarian)
                        .ThenInclude(v => v!.User)
                    .AsNoTracking()
                    .ToListAsync();
                ViewBag.Pets = await context.Pets.Include(p => p.User).AsNoTracking().ToListAsync();
                ViewBag.Veterinarians = await context.Veterinarians.Include(v => v.User).AsNoTracking().ToListAsync();
                ViewBag.ShowModal = "healthRecordModal";
                return View("PetHealthRecords", healthRecords);
            }

            if (model.Id == 0)
            {
                context.PetHealthRecords.Add(model);
                TempData["Success"] = "Thêm hồ sơ sức khỏe thành công!";
            }
            else
            {
                var record = await context.PetHealthRecords.FindAsync(model.Id);
                if (record == null) return NotFound();

                record.PetId = model.PetId;
                record.VetId = model.VetId;
                record.AppointmentId = model.AppointmentId;
                record.VisitDate = model.VisitDate;
                record.WeightKg = model.WeightKg;
                record.Temperature = model.Temperature;
                record.Diagnosis = model.Diagnosis;
                record.Treatment = model.Treatment;

                context.PetHealthRecords.Update(record);
                TempData["Success"] = "Cập nhật hồ sơ sức khỏe thành công!";
            }

            await context.SaveChangesAsync();
            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return Json(new { success = true, message = TempData["Success"]?.ToString() });
            }
            return RedirectToAction(nameof(PetHealthRecords));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> CreatePetHealthRecord(PetHealthRecord model) => SavePetHealthRecord(model);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> EditPetHealthRecord(PetHealthRecord model) => SavePetHealthRecord(model);

        [HttpGet]
        public async Task<IActionResult> CreatePetHealthRecord()
        {
            var pets = await context.Pets.AsNoTracking().ToListAsync();
            var vets = await context.Veterinarians.Include(v => v.User).AsNoTracking().ToListAsync();
            return Json(new { success = true, pets, veterinarians = vets });
        }

        [HttpGet]
        public async Task<IActionResult> EditPetHealthRecord(int id) => await GetPetHealthRecordById(id);

        [HttpGet]
        public async Task<IActionResult> GetPetHealthRecordById(int id)
        {
            var hr = await context.PetHealthRecords.AsNoTracking().FirstOrDefaultAsync(h => h.Id == id);
            if (hr == null)
            {
                return Json(new { success = false });
            }
            return Json(new {
                success = true,
                id = hr.Id,
                petId = hr.PetId,
                vetId = hr.VetId,
                weightKg = hr.WeightKg,
                temperature = hr.Temperature,
                diagnosis = hr.Diagnosis,
                treatment = hr.Treatment,
                visitDate = hr.VisitDate.ToString("yyyy-MM-dd")
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "pet_health_records.delete")]
        public async Task<IActionResult> DeletePetHealthRecord(int id)
        {
            var hr = await context.PetHealthRecords.FindAsync(id);
            if (hr != null)
            {
                context.PetHealthRecords.Remove(hr);
                await context.SaveChangesAsync();
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return Json(new { success = true, message = "Xóa hồ sơ sức khỏe thành công!" });
                }
                TempData["Success"] = "Xóa hồ sơ sức khỏe thành công!";
            }
            return RedirectToAction(nameof(PetHealthRecords));
        }

        [HttpGet]
        [Authorize(Policy = "vaccination_records.view")]
        public async Task<IActionResult> VaccinationRecords(int? petId, int? ownerId, DateTime? administeredDateFrom, DateTime? administeredDateTo)
        {
            SetNav("Lịch sử tiêm phòng", "VaccinationRecords", "ServiceMedical");
            var pets = await context.Pets
                .Include(p => p.User)
                .AsNoTracking()
                .ToListAsync();
            if (petId is > 0 && pets.All(p => p.Id != petId.Value))
            {
                return NotFound();
            }

            var vaccinationRecordsQuery = context.VaccinationRecords
                .Include(v => v.Pet)
                    .ThenInclude(p => p!.User)
                .Include(v => v.Veterinarian)
                    .ThenInclude(vt => vt!.User)
                .AsNoTracking()
                .AsQueryable();
            if (petId.HasValue)
            {
                vaccinationRecordsQuery = vaccinationRecordsQuery.Where(v => v.PetId == petId.Value);
            }
            else if (ownerId.HasValue)
            {
                vaccinationRecordsQuery = vaccinationRecordsQuery.Where(v => v.Pet != null && v.Pet.UserId == ownerId.Value);
            }
            if (administeredDateFrom.HasValue)
            {
                vaccinationRecordsQuery = vaccinationRecordsQuery.Where(v => v.AdministeredDate >= administeredDateFrom.Value.Date);
            }
            if (administeredDateTo.HasValue)
            {
                vaccinationRecordsQuery = vaccinationRecordsQuery.Where(v => v.AdministeredDate <= administeredDateTo.Value.Date);
            }
            var vaccinationRecords = await vaccinationRecordsQuery
                .OrderByDescending(v => v.AdministeredDate)
                .ToListAsync();

            ViewBag.Pets = pets;
            ViewBag.Veterinarians = await context.Veterinarians.Include(v => v.User).AsNoTracking().ToListAsync();
            ViewBag.SelectedPetId = petId;
            ViewBag.SelectedOwnerId = ownerId;
            ViewBag.AdministeredDateFrom = administeredDateFrom?.ToString("yyyy-MM-dd");
            ViewBag.AdministeredDateTo = administeredDateTo?.ToString("yyyy-MM-dd");
            return View(vaccinationRecords);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "vaccination_records.create")]
        public async Task<IActionResult> SaveVaccinationRecord(VaccinationRecord model)
        {
            if (model.Id == 0 && model.AdministeredDate.Date < DateTime.Today)
            {
                ModelState.AddModelError(nameof(model.AdministeredDate), "Ngày tiêm không được là ngày trong quá khứ.");
            }

            if (model.NextDueDate <= model.AdministeredDate)
            {
                ModelState.AddModelError("NextDueDate", "Ngày tiêm tiếp theo phải sau ngày tiêm hiện tại!");
            }

            if (!ModelState.IsValid)
            {
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return BadRequest(ModelState);
                }
                SetNav("Lịch sử tiêm phòng", "VaccinationRecords", "ServiceMedical");
                var vaccinationRecords = await context.VaccinationRecords
                    .Include(v => v.Pet)
                        .ThenInclude(p => p!.User)
                    .Include(v => v.Veterinarian)
                        .ThenInclude(vt => vt!.User)
                    .AsNoTracking()
                    .ToListAsync();
                ViewBag.Pets = await context.Pets.Include(p => p.User).AsNoTracking().ToListAsync();
                ViewBag.Veterinarians = await context.Veterinarians.Include(v => v.User).AsNoTracking().ToListAsync();
                ViewBag.ShowModal = "vaccinationRecordModal";
                return View("VaccinationRecords", vaccinationRecords);
            }

            if (model.Id == 0)
            {
                context.VaccinationRecords.Add(model);
                TempData["Success"] = "Thêm lịch sử tiêm phòng thành công!";
            }
            else
            {
                var existing = await context.VaccinationRecords.FindAsync(model.Id);
                if (existing != null)
                {
                    existing.PetId = model.PetId;
                    existing.VaccineName = model.VaccineName;
                    existing.BatchNumber = model.BatchNumber;
                    existing.AdministeredDate = model.AdministeredDate;
                    existing.NextDueDate = model.NextDueDate;
                    existing.VetId = model.VetId;
                    TempData["Success"] = "Cập nhật lịch sử tiêm phòng thành công!";
                }
            }

            await context.SaveChangesAsync();
            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return Json(new { success = true, message = TempData["Success"]?.ToString() });
            }
            return RedirectToAction(nameof(VaccinationRecords));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> CreateVaccinationRecord(VaccinationRecord model) => SaveVaccinationRecord(model);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> EditVaccinationRecord(VaccinationRecord model) => SaveVaccinationRecord(model);

        [HttpGet]
        public async Task<IActionResult> GetVaccinationRecordById(int id)
        {
            var vr = await context.VaccinationRecords.AsNoTracking().FirstOrDefaultAsync(v => v.Id == id);
            if (vr == null)
            {
                return Json(new { success = false });
            }
            return Json(new {
                success = true,
                id = vr.Id,
                petId = vr.PetId,
                vaccineName = vr.VaccineName,
                batchNumber = vr.BatchNumber,
                administeredDate = vr.AdministeredDate.ToString("yyyy-MM-dd"),
                nextDueDate = vr.NextDueDate.ToString("yyyy-MM-dd"),
                vetId = vr.VetId
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "vaccination_records.delete")]
        public async Task<IActionResult> DeleteVaccinationRecord(int id)
        {
            var vr = await context.VaccinationRecords.FindAsync(id);
            if (vr != null)
            {
                context.VaccinationRecords.Remove(vr);
                await context.SaveChangesAsync();
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return Json(new { success = true, message = "Xóa lịch sử tiêm phòng thành công!" });
                }
                TempData["Success"] = "Xóa lịch sử tiêm phòng thành công!";
            }
            return RedirectToAction(nameof(VaccinationRecords));
        }

        [HttpGet]
        [Authorize(Policy = "medical_prescriptions.view")]
        public async Task<IActionResult> MedicalPrescriptions(int? petId, int? ownerId, DateTime? visitDateFrom, DateTime? visitDateTo)
        {
            SetNav("Đơn thuốc", "MedicalPrescriptions", "ServiceMedical");
            var pets = await context.Pets
                .Include(pet => pet.User)
                .AsNoTracking()
                .ToListAsync();
                ViewBag.Pets = await context.Pets
                    .Include(p => p.User)
                    .AsNoTracking()
                    .ToListAsync();
            if (petId is > 0 && pets.All(pet => pet.Id != petId.Value))
            {
                return NotFound();
            }

            var prescriptionsQuery = context.MedicalPrescriptions
                .Include(m => m.PetHealthRecord)
                    .ThenInclude(r => r!.Pet)
                        .ThenInclude(p => p!.User)
                .Include(m => m.PetHealthRecord)
                    .ThenInclude(r => r!.Veterinarian)
                        .ThenInclude(v => v!.User)
                .AsNoTracking()
                .AsQueryable();
            if (petId.HasValue)
            {
                prescriptionsQuery = prescriptionsQuery
                    .Where(prescription => prescription.PetHealthRecord != null &&
                        prescription.PetHealthRecord.PetId == petId.Value);
            }
            else if (ownerId.HasValue)
            {
                prescriptionsQuery = prescriptionsQuery.Where(prescription => prescription.PetHealthRecord != null &&
                    prescription.PetHealthRecord.Pet != null && prescription.PetHealthRecord.Pet.UserId == ownerId.Value);
            }
            if (visitDateFrom.HasValue)
            {
                prescriptionsQuery = prescriptionsQuery.Where(prescription => prescription.PetHealthRecord != null &&
                    prescription.PetHealthRecord.VisitDate >= visitDateFrom.Value.Date);
            }
            if (visitDateTo.HasValue)
            {
                prescriptionsQuery = prescriptionsQuery.Where(prescription => prescription.PetHealthRecord != null &&
                    prescription.PetHealthRecord.VisitDate <= visitDateTo.Value.Date);
            }

            var prescriptions = await prescriptionsQuery
                .OrderByDescending(prescription => prescription.PetHealthRecord!.VisitDate)
                .ToListAsync();

            var healthRecordsQuery = context.PetHealthRecords
                .Include(r => r.Pet)
                    .ThenInclude(p => p!.User)
                .AsNoTracking()
                .AsQueryable();
            if (petId.HasValue)
            {
                healthRecordsQuery = healthRecordsQuery.Where(record => record.PetId == petId.Value);
            }

            ViewBag.Pets = pets;
            ViewBag.SelectedPetId = petId;
            ViewBag.SelectedOwnerId = ownerId;
            ViewBag.VisitDateFrom = visitDateFrom?.ToString("yyyy-MM-dd");
            ViewBag.VisitDateTo = visitDateTo?.ToString("yyyy-MM-dd");
            ViewBag.HealthRecords = await healthRecordsQuery.ToListAsync();
            return View(prescriptions);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "medical_prescriptions.create")]
        public async Task<IActionResult> SaveMedicalPrescription(
            MedicalPrescription model,
            string[]? medicationNames = null,
            string[]? dosages = null,
            string[]? frequencies = null,
            int[]? durationDaysList = null)
        {
            if (model.Id == 0)
            {
                var medicationCount = medicationNames?.Length ?? 0;
                if (medicationCount == 0 || dosages?.Length != medicationCount || frequencies?.Length != medicationCount || durationDaysList?.Length != medicationCount)
                {
                    ModelState.AddModelError(nameof(model.MedicationName), "Vui lòng nhập danh sách thuốc hợp lệ.");
                }
                else
                {
                    for (var index = 0; index < medicationCount; index++)
                    {
                        if (string.IsNullOrWhiteSpace(medicationNames![index]) || medicationNames[index].Length > 255)
                            ModelState.AddModelError(nameof(model.MedicationName), $"Tên thuốc thứ {index + 1} không hợp lệ.");
                        if (string.IsNullOrWhiteSpace(dosages![index]) || dosages[index].Length > 100)
                            ModelState.AddModelError(nameof(model.Dosage), $"Liều dùng của thuốc thứ {index + 1} không hợp lệ.");
                        if (string.IsNullOrWhiteSpace(frequencies![index]) || frequencies[index].Length > 100)
                            ModelState.AddModelError(nameof(model.Frequency), $"Tần suất của thuốc thứ {index + 1} không hợp lệ.");
                        if (durationDaysList![index] < 1 || durationDaysList[index] > 365)
                            ModelState.AddModelError(nameof(model.DurationDays), $"Số ngày dùng của thuốc thứ {index + 1} phải từ 1 đến 365.");
                    }
                }
            }

            if (!ModelState.IsValid)
            {
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return BadRequest(ModelState);
                }
                SetNav("Đơn thuốc", "MedicalPrescriptions", "ServiceMedical");
                var prescriptions = await context.MedicalPrescriptions
                    .Include(m => m.PetHealthRecord)
                        .ThenInclude(r => r!.Pet)
                            .ThenInclude(p => p!.User)
                    .Include(m => m.PetHealthRecord)
                        .ThenInclude(r => r!.Veterinarian)
                            .ThenInclude(v => v!.User)
                    .AsNoTracking()
                    .ToListAsync();
                ViewBag.HealthRecords = await context.PetHealthRecords
                    .Include(r => r.Pet)
                        .ThenInclude(p => p!.User)
                    .AsNoTracking()
                    .ToListAsync();
                ViewBag.ShowModal = "prescriptionModal";
                return View("MedicalPrescriptions", prescriptions);
            }

            if (model.Id == 0)
            {
                for (var index = 0; index < medicationNames!.Length; index++)
                {
                    context.MedicalPrescriptions.Add(new MedicalPrescription
                    {
                        RecordId = model.RecordId,
                        MedicationName = medicationNames[index].Trim(),
                        Dosage = dosages![index].Trim(),
                        Frequency = frequencies![index].Trim(),
                        DurationDays = durationDaysList![index]
                    });
                }
                TempData["Success"] = "Thêm đơn thuốc thành công!";
            }
            else
            {
                var existing = await context.MedicalPrescriptions.FindAsync(model.Id);
                if (existing != null)
                {
                    existing.RecordId = model.RecordId;
                    existing.MedicationName = model.MedicationName;
                    existing.Dosage = model.Dosage;
                    existing.Frequency = model.Frequency;
                    existing.DurationDays = model.DurationDays;
                    TempData["Success"] = "Cập nhật đơn thuốc thành công!";
                }
            }

            await context.SaveChangesAsync();
            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return Json(new { success = true, message = TempData["Success"]?.ToString() });
            }
            return RedirectToAction(nameof(MedicalPrescriptions));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> CreateMedicalPrescription(
            MedicalPrescription model,
            string[]? medicationNames = null,
            string[]? dosages = null,
            string[]? frequencies = null,
            int[]? durationDaysList = null) => SaveMedicalPrescription(model, medicationNames, dosages, frequencies, durationDaysList);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> EditMedicalPrescription(
            MedicalPrescription model,
            string[]? medicationNames = null,
            string[]? dosages = null,
            string[]? frequencies = null,
            int[]? durationDaysList = null) => SaveMedicalPrescription(model, medicationNames, dosages, frequencies, durationDaysList);

        [HttpGet]
        public async Task<IActionResult> GetMedicalPrescriptionById(int id)
        {
            var mp = await context.MedicalPrescriptions.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id);
            if (mp == null)
            {
                return Json(new { success = false });
            }
            return Json(new {
                success = true,
                id = mp.Id,
                recordId = mp.RecordId,
                medicationName = mp.MedicationName,
                dosage = mp.Dosage,
                frequency = mp.Frequency,
                durationDays = mp.DurationDays
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "medical_prescriptions.delete")]
        public async Task<IActionResult> DeleteMedicalPrescription(int id)
        {
            var mp = await context.MedicalPrescriptions.FindAsync(id);
            if (mp != null)
            {
                context.MedicalPrescriptions.Remove(mp);
                await context.SaveChangesAsync();
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return Json(new { success = true, message = "Xóa đơn thuốc thành công!" });
                }
                TempData["Success"] = "Xóa đơn thuốc thành công!";
            }
            return RedirectToAction(nameof(MedicalPrescriptions));
        }

        private void SetNav(string title, string active, string activeParent)
        {
            ViewData["Title"] = title;
            ViewData["Active"] = active;
            ViewData["ActiveParent"] = activeParent;
        }

    }
}
