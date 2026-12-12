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
      IAuthorizationService authorizationService) : Controller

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
            var query = context.Services.AsNoTracking().AsQueryable();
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
                query = query.Where(service => service.Status == status.Value);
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
        public async Task<IActionResult> SaveService(Service model, List<int>? selectedServiceIds)
        {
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

            if (model.Id == 0)
            {
                model.CreatedAt = DateTime.UtcNow;
                context.Services.Add(model);
                TempData["Success"] = "Thêm dịch vụ thành công!";
            }
            else
            {
                var existing = await context.Services.FindAsync(model.Id);
                if (existing != null)
                {
                    existing.Name = model.Name;
                    existing.Description = model.Description;
                    existing.Price = model.Price;
                    existing.DurationMinutes = model.DurationMinutes;
                    existing.ServiceType = model.ServiceType;
                    existing.Status = model.Status;
                    TempData["Success"] = "Cập nhật dịch vụ thành công!";
                }
            }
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
        public async Task<IActionResult> DeleteService(int id)
        {
            var service = await context.Services.FindAsync(id);
            if (service != null)
            {
                context.Services.Remove(service);
                await context.SaveChangesAsync();
                TempData["Success"] = "Xóa dịch vụ thành công!";
            }
            return RedirectToAction(nameof(Services));
        }

        public async Task<IActionResult> ServicePackages()
        {
            SetNav("Quản lý Gói dịch vụ", "ServicePackages", "ServiceMedical");
            var packages = await context.ServicePackages
                .Include(sp => sp.ServicePackageServices)
                    .ThenInclude(sps => sps.Service)
                .AsNoTracking()
                .ToListAsync();

            ViewBag.AllServices = await context.Services.AsNoTracking().ToListAsync();
            return View(packages);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveServicePackage(ServicePackage model, List<int>? serviceIds)
        {
            serviceIds ??= new List<int>();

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
                ViewBag.AllServices = await context.Services.AsNoTracking().ToListAsync();
                ViewBag.ShowModal = "packageModal";
                return View("ServicePackages", packages);
            }

            if (model.Id == 0)
            {
                model.CreatedAt = DateTime.UtcNow;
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
                    existing.UsageLimit = model.UsageLimit;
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
            return RedirectToAction(nameof(ServicePackages));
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
        public async Task<IActionResult> DeleteServicePackage(int id)
        {
            var package = await context.ServicePackages.FindAsync(id);
            if (package != null)
            {
                context.ServicePackages.Remove(package);
                await context.SaveChangesAsync();
                TempData["Success"] = "Xóa gói dịch vụ thành công!";
            }
            return RedirectToAction(nameof(ServicePackages));
        }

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
                ViewBag.ShowModal = "petPackageModal";
                return View("PetPackages", petPackages);
            }

            PetPackage? existing = null;
            if (model.Id == 0)
            {
                var package = await context.ServicePackages.AsNoTracking()
                    .FirstOrDefaultAsync(item => item.Id == model.PackageId);
                if (package is null)
                {
                    return SaveFailure("Gói dịch vụ không tồn tại.");
                }

                model.PurchasedAt ??= DateTime.Now;
                model.TotalUses = package.UsageLimit;
                model.UsedUses = 0;
            }
            else
            {
                existing = await context.PetPackages.FindAsync(model.Id);
                if (existing is null)
                {
                    return NotFound();
                }

                if (existing.UsedUses > 0
                    && (existing.PetId != model.PetId || existing.PackageId != model.PackageId))
                {
                    return SaveFailure("Không thể đổi thú cưng hoặc loại Combo vì gói này đã có lượt sử dụng.");
                }

                model.TotalUses = existing.TotalUses;
                model.UsedUses = existing.UsedUses;
            }

            var candidateIsActive = model.Status == 1
                && model.EndDate.Date >= DateTime.Today
                && (model.TotalUses is null || model.UsedUses < model.TotalUses);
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
                existing.PetId = model.PetId;
                existing.PackageId = model.PackageId;
                existing.StartDate = model.StartDate;
                existing.EndDate = model.EndDate;
                existing.Status = model.Status;
                TempData["Success"] = "Cập nhật gói dịch vụ thú cưng thành công!";
            }

            await context.SaveChangesAsync();
            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return Json(new { success = true, message = TempData["Success"]?.ToString() });
            }
            return RedirectToAction(nameof(PetPackages));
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
        public async Task<IActionResult> DeletePetPackage(int id)
        {
            var pp = await context.PetPackages.FindAsync(id);
            if (pp != null)
            {
                var isReferencedByAppointment = await context.AppointmentServices
                    .AnyAsync(appointmentService => appointmentService.PetPackageId == id);
                if (isReferencedByAppointment || pp.OrderItemId.HasValue)
                {
                    pp.Status = 0;
                    TempData["Success"] = "Combo đã được vô hiệu hóa vì đang được lịch hẹn hoặc đơn hàng tham chiếu.";
                }
                else
                {
                    context.PetPackages.Remove(pp);
                    TempData["Success"] = "Xóa gói dịch vụ thú cưng thành công!";
                }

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
                        .ThenInclude(servicePackageService => servicePackageService.Service)
                .AsNoTracking()
                .Where(pp => pp.PetId == petId && pp.Status == 1
                    && pp.StartDate <= serviceDate && pp.EndDate >= serviceDate)
                .OrderBy(pp => pp.EndDate)
                .ThenBy(pp => pp.StartDate)
                .ToListAsync();

            if (activePackages.Count == 0)
            {
                return Json(new { success = false });
            }

            var serviceCoverage = activePackages
                .Where(pp => !pp.TotalUses.HasValue || pp.UsedUses < pp.TotalUses.Value)
                .Where(pp => pp.ServicePackage is not null)
                .SelectMany(pp => pp.ServicePackage!.ServicePackageServices.Select(sps => new
                {
                    serviceId = sps.ServiceId,
                    petPackageId = pp.Id,
                    packageName = pp.ServicePackage!.Name,
                    endDate = pp.EndDate
                }))
                .GroupBy(item => item.serviceId)
                .Select(group => group.OrderBy(item => item.endDate).First())
                .ToList();

            return Json(new {
                success = true,
                packages = activePackages.Select(pp => new
                {
                    petPackageId = pp.Id,
                    packageId = pp.PackageId,
                    packageName = pp.ServicePackage?.Name,
                    endDate = pp.EndDate.ToString("dd/MM/yyyy"),
                    endDateValue = pp.EndDate.ToString("yyyy-MM-dd"),
                    startDateValue = pp.StartDate.ToString("yyyy-MM-dd"),
                    totalUses = pp.TotalUses,
                    usedUses = pp.UsedUses,
                    remainingUses = pp.TotalUses.HasValue ? Math.Max(0, pp.TotalUses.Value - pp.UsedUses) : (int?)null,
                    canUse = !pp.TotalUses.HasValue || pp.UsedUses < pp.TotalUses.Value,
                    serviceIds = pp.ServicePackage?.ServicePackageServices.Select(item => item.ServiceId).ToArray() ?? Array.Empty<int>()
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
                .Select(sps => new {
                    name = sps.Service!.Name,
                    duration = sps.Service.DurationMinutes,
                    price = sps.Service.Price
                }).ToList() ?? new();

            string statusText = pp.Status switch
            {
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
                purchasedAt = (pp.PurchasedAt ?? pp.StartDate).ToString("dd/MM/yyyy"),
                startDate = pp.StartDate.ToString("dd/MM/yyyy"),
                endDate = pp.EndDate.ToString("dd/MM/yyyy"),
                usedUses = pp.UsedUses,
                totalUses = pp.TotalUses,
                services = services
            });
        }

        [HttpGet]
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
                var available = AppointmentTimeRules.FitsInShift(slot.Start, durationMinutes) &&
                    (careOnly ? overlapping.Count(a => a.VetId == null) < AppointmentSlotCatalog.CareSlotCapacity : availableVets.Count > 0);
                return new { value = slot.Start.ToString(@"hh\:mm"), label = $"{slot.Start:hh\\:mm} - {end:hh\\:mm}", available, vets = availableVets };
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
        public async Task<IActionResult> SaveAppointment(Appointment model, int? ServicePackageId, List<int>? serviceIds, bool cashDeposit = false)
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

            var previouslyReservedPackageIds = existingAppointment?.AppointmentServices
                .Where(service => service.PetPackageId.HasValue)
                .Select(service => service.PetPackageId!.Value)
                .ToHashSet() ?? new HashSet<int>();

            var activePetPackages = await context.PetPackages
                .Include(package => package.ServicePackage).ThenInclude(package => package!.ServicePackageServices)
                .AsNoTracking()
                .Where(package => package.PetId == model.PetId && package.Status == 1
                    && package.StartDate <= model.AppointmentDate.Date && package.EndDate >= model.AppointmentDate.Date
                    && (package.TotalUses == null || package.UsedUses < package.TotalUses
                        || previouslyReservedPackageIds.Contains(package.Id)))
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
                .Where(service => serviceIds.Contains(service.Id))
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
            var selectedPackage = activePetPackages
                .Where(package => package.ServicePackage?.ServicePackageServices.Any(item => serviceIds.Contains(item.ServiceId)) == true)
                .OrderBy(package => package.EndDate).ThenBy(package => package.StartDate).ThenBy(package => package.Id)
                .FirstOrDefault();
            if (selectedPackage is not null)
            {
                foreach (var service in selectedServices.Where(service => selectedPackage.ServicePackage!.ServicePackageServices
                             .Any(item => item.ServiceId == service.Id)))
                {
                    packageByService[service.Id] = selectedPackage.Id;
                }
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

            model.DurationMinutes = AppointmentTimeRules.TotalDuration(selectedServices);
            if (model.AppointmentDate.Date.Add(model.AppointmentTime) <= DateTime.Now &&
                (existingAppointment is null || existingAppointment.AppointmentDate.Date != model.AppointmentDate.Date ||
                 existingAppointment.AppointmentTime != model.AppointmentTime))
                ModelState.AddModelError("AppointmentTime", "Không thể đặt lịch trong quá khứ.");
            if (!AppointmentTimeRules.FitsInShift(model.AppointmentTime, model.DurationMinutes))
                ModelState.AddModelError("AppointmentTime", $"Các dịch vụ đã chọn kéo dài {model.DurationMinutes} phút, vượt quá ca làm việc.");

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
                foreach (var petPackageId in previouslyReservedPackageIds)
                {
                    await context.PetPackages
                        .Where(package => package.Id == petPackageId && package.UsedUses > 0)
                        .ExecuteUpdateAsync(update => update.SetProperty(package => package.UsedUses, package => package.UsedUses - 1));
                }

                existingAppointment.PetId = model.PetId;
                existingAppointment.UserId = model.UserId;
                existingAppointment.VetId = model.VetId;
                existingAppointment.AppointmentDate = model.AppointmentDate;
                existingAppointment.AppointmentTime = model.AppointmentTime;
                existingAppointment.DurationMinutes = model.DurationMinutes;
                existingAppointment.Reason = model.Reason;
                context.AppointmentServices.RemoveRange(existingAppointment.AppointmentServices);
                await context.SaveChangesAsync();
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
            foreach (var petPackageId in packageByService.Values.Distinct())
            {
                var reserved = await context.PetPackages
                    .Where(package => package.Id == petPackageId && package.PetId == model.PetId
                        && package.Status == 1 && package.StartDate <= model.AppointmentDate.Date && package.EndDate >= model.AppointmentDate.Date
                        && (package.TotalUses == null || package.UsedUses < package.TotalUses))
                    .ExecuteUpdateAsync(update => update.SetProperty(package => package.UsedUses, package => package.UsedUses + 1));
                if (reserved != 1)
                {
                    await usageTransaction.RollbackAsync();
                    return Json(new { success = false, message = "Một Combo vừa hết lượt hoặc hết hạn. Tải lại danh sách rồi thử lại." });
                }
            }

            foreach (var serviceId in serviceIds)
            {
                var service = selectedServiceMap[serviceId];
                packageByService.TryGetValue(serviceId, out var petPackageId);
                context.AppointmentServices.Add(new AppointmentService
                {
                    AppointmentId = appointmentId,
                    ServiceId = serviceId,
                    PetPackageId = petPackageId > 0 ? petPackageId : null,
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
        public Task<IActionResult> CreateAppointment(Appointment model, int? ServicePackageId, List<int>? serviceIds, bool cashDeposit = false) => SaveAppointment(model, ServicePackageId, serviceIds, cashDeposit);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> EditAppointment(Appointment model, int? ServicePackageId, List<int>? serviceIds) => SaveAppointment(model, ServicePackageId, serviceIds);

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
                reason = appt.Reason,
                status = appt.Status,
                depositStatus = appt.DepositStatus,
                serviceIds = serviceIds
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteAppointment(int id)
        {
            var appt = await context.Appointments.FindAsync(id);
            if (appt is null)
            {
                TempData["Error"] = "Không tìm thấy lịch hẹn cần xóa.";
                return RedirectToAction(nameof(Appointments));
            }

            if (appt.Status != AppointmentStatus.Cancelled)
            {
                TempData["Error"] = "Chỉ có thể xóa lịch hẹn đã hủy.";
                return RedirectToAction(nameof(Appointments));
            }
            if (await context.AppointmentDeposits.AnyAsync(deposit => deposit.AppointmentId == id))
            {
                TempData["Error"] = "Không thể xóa lịch có lịch sử giao dịch cọc.";
                return RedirectToAction(nameof(Appointments));
            }

            await using var transaction = await context.Database.BeginTransactionAsync();
            try
            {
                var healthRecords = await context.PetHealthRecords
                    .Where(record => record.AppointmentId == id)
                    .ToListAsync();
                foreach (var record in healthRecords)
                {
                    record.AppointmentId = null;
                }

                var notifications = await context.Notifications
                    .Where(notification => notification.AppointmentId == id)
                    .ToListAsync();
                foreach (var notification in notifications)
                {
                    notification.AppointmentId = null;
                }

                await context.SaveChangesAsync();

                var appointmentServices = await context.AppointmentServices
                    .Where(service => service.AppointmentId == id)
                    .ToListAsync();
                context.AppointmentServices.RemoveRange(appointmentServices);
                context.Appointments.Remove(appt);
                await context.SaveChangesAsync();
                await transaction.CommitAsync();

                TempData["Success"] = "Xóa lịch hẹn thành công!";
            }
            catch (DbUpdateException ex)
            {
                await transaction.RollbackAsync();
                logger.LogError(ex, "Lỗi cơ sở dữ liệu khi xóa lịch hẹn ID {AppointmentId}.", id);
                TempData["Error"] = "Không thể xóa lịch hẹn do còn dữ liệu liên quan. Vui lòng kiểm tra và thử lại.";
            }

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
        public async Task<IActionResult> PetHealthRecords(
            int? petId,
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
            ViewBag.Search = search;
            ViewBag.VisitDateFrom = visitDateFrom?.ToString("yyyy-MM-dd");
            ViewBag.VisitDateTo = visitDateTo?.ToString("yyyy-MM-dd");
            return View(healthRecords);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SavePetHealthRecord(PetHealthRecord model)
        {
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
                ViewBag.Pets = await context.Pets.AsNoTracking().ToListAsync();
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
        public async Task<IActionResult> VaccinationRecords(int? petId)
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
            var vaccinationRecords = await vaccinationRecordsQuery
                .OrderByDescending(v => v.AdministeredDate)
                .ToListAsync();

            ViewBag.Pets = pets;
            ViewBag.Veterinarians = await context.Veterinarians.Include(v => v.User).AsNoTracking().ToListAsync();
            ViewBag.SelectedPetId = petId;
            return View(vaccinationRecords);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveVaccinationRecord(VaccinationRecord model)
        {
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
                ViewBag.Pets = await context.Pets.AsNoTracking().ToListAsync();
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
        public async Task<IActionResult> MedicalPrescriptions(int? petId)
        {
            SetNav("Đơn thuốc", "MedicalPrescriptions", "ServiceMedical");
            var pets = await context.Pets
                .Include(pet => pet.User)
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
            ViewBag.HealthRecords = await healthRecordsQuery.ToListAsync();
            return View(prescriptions);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveMedicalPrescription(MedicalPrescription model)
        {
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
                context.MedicalPrescriptions.Add(model);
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
        public Task<IActionResult> CreateMedicalPrescription(MedicalPrescription model) => SaveMedicalPrescription(model);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> EditMedicalPrescription(MedicalPrescription model) => SaveMedicalPrescription(model);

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
