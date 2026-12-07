using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PetManagementSystem.Data;

namespace PetManagementSystem.Services;

public class PersonalAiContextService(AppDbContext dbContext) : IPersonalAiContextService
{
    public async Task<string> BuildContextAsync(
        int userId,
        string question,
        CancellationToken cancellationToken = default)
    {
        var normalized = Normalize(question);
        var wantsPets = ContainsAny(normalized,
            "thu cung", "pet", "giong", "tuoi", "gioi tinh", "can nang");
        var wantsAppointments = ContainsAny(normalized,
            "lich hen", "hen kham", "dat lich", "lich kham", "bac si");
        var wantsVaccinations = ContainsAny(normalized,
            "tiem phong", "vaccin", "vaccine", "lan tiem", "lich tiem");
        var wantsHealth = ContainsAny(normalized,
            "ho so suc khe", "lan kham", "chuan doan", "dieu tri", "benh", "suc khoe",
            "toa thuoc", "thuoc", "nhiet do");
        var wantsOrders = ContainsAny(normalized,
            "don hang", "lich su mua", "trang thai don", "thanh toan");
        var wantsProducts = ContainsAny(normalized,
            "san pham", "shop co", "thuc an", "do choi", "ton kho", "con hang");
        var wantsServices = ContainsAny(normalized,
            "dich vu", "gia dich vu", "goi dich vu", "spa", "tam", "cat tia", "kham");
        var wantsVeterinarians = ContainsAny(normalized,
            "bac si", "thu y", "chuyen mon", "chuyen khoa", "sieu am", "ngoai khoa",
            "noi khoa", "da lieu", "tim mach", "tiem phong", "kham tong quat", "chan doan hinh anh");

        var wantsPersonalData = wantsPets || wantsAppointments || wantsVaccinations ||
                                wantsHealth || wantsOrders;

        var context = new Dictionary<string, object>
        {
            ["AsOfUtc"] = DateTime.UtcNow,
            ["UserId"] = userId
        };

        if (wantsPersonalData)
        {
            var pets = await dbContext.Pets
                .AsNoTracking()
                .Where(pet => pet.UserId == userId)
                .Select(pet => new
                {
                    pet.Id,
                    pet.Name,
                    pet.Species,
                    pet.Breed,
                    pet.Gender,
                    pet.WeightKg,
                    pet.CreatedAt
                })
                .Take(50)
                .ToListAsync(cancellationToken);

            var matchingPets = pets
                .Where(pet => normalized.Contains(Normalize(pet.Name), StringComparison.Ordinal))
                .ToList();

            if (matchingPets.Count > 0)
            {
                pets = matchingPets;
            }
            else
            {
                var asksAboutAllPets = ContainsAny(
                    normalized,
                    "thu cung cua toi",
                     "toi dang co nhung thu cung",
                     "toi co nhung thu cung",
                     "co nhung thu cung nao",
                     "bao nhieu thu cung",
                     "co bao nhieu thu cung",
                    "cac thu cung",
                    "tat ca thu cung",
                    "lich hen cua toi",
                    "lan kham gan day",
                    "lich su kham",
                    "lich hen sap toi",
                    "tat ca lich hen",
                    "cac lich hen",
                    "lich tiep theo",
                    "tiem vaccine tiep theo",
                    "vaccine cua toi",
                    "vaccin cua toi",
                    "lich tiem cua toi",
                    "tat ca vaccine",
                    "tat ca vaccin",
                    "cac lich tiem",
                    "ho so suc khe cua toi",
                    "don hang");

                if (!asksAboutAllPets)
                {
                    pets.Clear();
                }
            }

            var petIds = pets.Select(pet => pet.Id).ToHashSet();

            if (wantsPets)
            {
                context["Pets"] = pets.Select(pet => new
                {
                    pet.Id,
                    pet.Name,
                    pet.Species,
                    pet.Breed,
                    pet.Gender,
                    WeightKg = pet.WeightKg,
                    BirthDateAvailable = false
                }).ToList();
            }

            if (wantsAppointments)
            {
                var appointments = await dbContext.Appointments
                    .AsNoTracking()
                    .Where(appointment =>
                        appointment.UserId == userId &&
                        petIds.Contains(appointment.PetId))
                    .OrderBy(appointment => appointment.AppointmentDate)
                    .ThenBy(appointment => appointment.AppointmentTime)
                    .Take(20)
                    .Select(appointment => new
                    {
                        appointment.Id,
                        PetName = appointment.Pet != null ? appointment.Pet.Name : null,
                        Services = appointment.AppointmentServices
                            .Select(item => item.Service.Name)
                            .ToList(),
                        appointment.AppointmentDate,
                        appointment.AppointmentTime,
                        appointment.Status,
                        VeterinarianName = appointment.Veterinarian != null &&
                                           appointment.Veterinarian.User != null
                            ? appointment.Veterinarian.User.FullName ??
                              appointment.Veterinarian.User.Username
                            : null,
                        appointment.Reason
                    })
                    .ToListAsync(cancellationToken);

                context["Appointments"] = appointments
                    .Select(appointment => new
                    {
                        appointment.Id,
                        appointment.PetName,
                        appointment.Services,
                        appointment.AppointmentDate,
                        appointment.AppointmentTime,
                        Status = appointment.Status switch
                        {
                            0 => "Pending",
                            1 => "Confirmed",
                            2 => "Completed",
                            3 => "Cancelled",
                            _ => "Unknown"
                        },
                        appointment.VeterinarianName,
                        appointment.Reason
                    }).ToList();
            }

            if (wantsVaccinations)
            {
                var vaccinations = await dbContext.VaccinationRecords
                    .AsNoTracking()
                    .Where(record => petIds.Contains(record.PetId))
                    .OrderBy(record => record.NextDueDate)
                    .Take(20)
                    .Select(record => new
                    {
                        record.Id,
                        PetName = record.Pet != null ? record.Pet.Name : null,
                        record.VaccineName,
                        record.BatchNumber,
                        record.AdministeredDate,
                        record.NextDueDate,
                        VeterinarianName = record.Veterinarian != null &&
                                           record.Veterinarian.User != null
                            ? record.Veterinarian.User.FullName ??
                              record.Veterinarian.User.Username
                            : null
                    })
                    .ToListAsync(cancellationToken);

                context["Vaccinations"] = vaccinations;
            }

            if (wantsHealth)
            {
                var healthRecords = await dbContext.PetHealthRecords
                    .AsNoTracking()
                    .Where(record => petIds.Contains(record.PetId))
                    .OrderByDescending(record => record.VisitDate)
                    .Take(20)
                    .Select(record => new
                    {
                        record.Id,
                        PetName = record.Pet != null ? record.Pet.Name : null,
                        record.VisitDate,
                        record.WeightKg,
                        record.Temperature,
                        record.Diagnosis,
                        record.Treatment,
                        VeterinarianName = record.Veterinarian != null &&
                                           record.Veterinarian.User != null
                            ? record.Veterinarian.User.FullName ??
                              record.Veterinarian.User.Username
                            : null,
                        Prescriptions = record.MedicalPrescriptions
                            .Select(prescription => new
                            {
                                prescription.MedicationName,
                                prescription.Dosage,
                                prescription.Frequency,
                                prescription.DurationDays
                            })
                            .ToList()
                    })
                    .ToListAsync(cancellationToken);

                context["HealthRecords"] = healthRecords;
            }

            if (wantsOrders)
            {
                var orders = await dbContext.Orders
                    .AsNoTracking()
                    .Where(order => order.UserId == userId)
                    .OrderByDescending(order => order.OrderDate)
                    .Take(10)
                    .Select(order => new
                    {
                        order.Id,
                        order.OrderDate,
                        order.TotalAmount,
                        order.Status,
                        Items = order.Items.Select(item => new
                        {
                            ProductName = item.Product != null
                                ? item.Product.ProductName
                                : null,
                            item.Quantity,
                            item.Price,
                            item.Subtotal
                        }).ToList()
                    })
                    .ToListAsync(cancellationToken);

                context["Orders"] = orders;
            }
        }

        if (wantsProducts)
        {
            var products = await dbContext.Products
                .AsNoTracking()
                .Where(product => product.Status == "active")
                .OrderBy(product => product.ProductName)
                .Take(30)
                .Select(product => new
                {
                    product.Id,
                    product.ProductName,
                    product.Description,
                    product.SellPrice,
                    product.StockQuantity,
                    product.Unit,
                    CategoryName = product.Category != null
                        ? product.Category.CategoryName
                        : null
                })
                .ToListAsync(cancellationToken);

            context["Products"] = products;
        }

        if (wantsServices)
        {
            var services = await dbContext.Services
                .AsNoTracking()
                .Where(service => service.Status == 1)
                .OrderBy(service => service.Name)
                .Take(30)
                .Select(service => new
                {
                    service.Id,
                    service.Name,
                    service.Description,
                    service.Price,
                    service.DurationMinutes
                })
                .ToListAsync(cancellationToken);

            context["Services"] = services;
        }

        if (wantsVeterinarians || wantsPets || wantsAppointments)
        {
            var veterinarians = await dbContext.Veterinarians
                .AsNoTracking()
                .Where(veterinarian => veterinarian.Status == "active"
                    && veterinarian.User != null
                    && veterinarian.User.Status == "active")
                .OrderByDescending(veterinarian => veterinarian.YearsOfExperience)
                .ThenBy(veterinarian => veterinarian.User!.FullName)
                .Take(50)
                .Select(veterinarian => new
                {
                    Name = veterinarian.User!.FullName ?? veterinarian.User.Username,
                    veterinarian.Specialty,
                    veterinarian.YearsOfExperience,
                    veterinarian.LicenseNo
                })
                .ToListAsync(cancellationToken);

            context["Veterinarians"] = veterinarians;
        }

        return JsonSerializer.Serialize(context, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = false
        });
    }

    private static bool ContainsAny(string text, params string[] phrases)
    {
        return phrases.Any(phrase => text.Contains(phrase, StringComparison.Ordinal));
    }

    private static string Normalize(string value)
    {
        var decomposed = value.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var withoutDiacritics = new string(decomposed
            .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            .ToArray())
            .Replace('đ', 'd');
        var normalized = Regex.Replace(withoutDiacritics, @"[^a-z0-9\s]", " ");
        return Regex.Replace(normalized, @"\s+", " ").Trim();
    }
}
