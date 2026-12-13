using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PetManagementSystem.Models;

namespace PetManagementSystem.Data;

public static class DevelopmentDataSeeder
{
    private static readonly SeedDoctor[] Doctors =
    [
        new("doctor01", "Nguyễn Minh Anh", "Nội khoa thú cưng", 12, "0901000001", "minhanh.vet@example.com"),
        new("doctor02", "Trần Quốc Bảo", "Ngoại khoa", 10, "0901000002", "quocbao.vet@example.com"),
        new("doctor03", "Lê Hoàng Yến", "Da liễu", 8, "0901000003", "hoangyen.vet@example.com"),
        new("doctor04", "Phạm Gia Huy", "Chẩn đoán hình ảnh", 9, "0901000004", "giahuy.vet@example.com"),
        new("doctor05", "Võ Khánh Linh", "Tiêm phòng và phòng bệnh", 7, "0901000005", "khanhlinh.vet@example.com"),
        new("doctor06", "Đặng Nhật Nam", "Răng miệng thú cưng", 6, "0901000006", "nhatnam.vet@example.com"),
        new("doctor07", "Huỳnh Mai Chi", "Dinh dưỡng thú cưng", 5, "0901000007", "maichi.vet@example.com"),
        new("doctor08", "Bùi Đức Thành", "Tim mạch", 11, "0901000008", "ducthanh.vet@example.com"),
        new("doctor09", "Ngô Thùy Dương", "Sản khoa và sinh sản", 8, "0901000009", "thuyduong.vet@example.com"),
        new("doctor10", "Đỗ Minh Khang", "Cấp cứu thú y", 13, "0901000010", "minhkhang.vet@example.com"),
        new("doctor11", "Phan Ngọc Hà", "Nội khoa thú cưng", 4, "0901000011", "ngocha.vet@example.com"),
        new("doctor12", "Nguyễn Thanh Tùng", "Ngoại khoa", 7, "0901000012", "thanhtung.vet@example.com"),
        new("doctor13", "Trương Mỹ Linh", "Da liễu", 6, "0901000013", "mylinh.vet@example.com"),
        new("doctor14", "Lý Tuấn Kiệt", "Vật lý trị liệu", 5, "0901000014", "tuankiet.vet@example.com"),
        new("doctor15", "Cao Bảo Ngọc", "Thú y chó mèo", 3, "0901000015", "baongoc.vet@example.com"),
        new("doctor16", "Mai Thành Đạt", "Thú y thú nhỏ", 4, "0901000016", "thanhdat.vet@example.com"),
        new("doctor17", "Vũ Ngọc Diệp", "Xét nghiệm thú y", 9, "0901000017", "ngocdiep.vet@example.com"),
        new("doctor18", "Dương Anh Tú", "Nhận diện và chăm sóc giống", 6, "0901000018", "anhtu.vet@example.com")
    ];

    private static readonly SeedStaff[] StaffMembers =
    [
        new("staff01", "Nguyễn Hoài Nam", "Lễ tân", "0911000001", "hoainam.staff@example.com"),
        new("staff02", "Trần Ngọc Mai", "Điều phối lịch hẹn", "0911000002", "ngocmai.staff@example.com"),
        new("staff03", "Lê Minh Quân", "Chăm sóc khách hàng", "0911000003", "minhquan.staff@example.com"),
        new("staff04", "Phạm Thu Hà", "Quản lý hồ sơ", "0911000004", "thuha.staff@example.com"),
        new("staff05", "Võ Đức Anh", "Kỹ thuật viên chăm sóc", "0911000005", "ducanh.staff@example.com"),
        new("staff06", "Đặng Thùy Linh", "Tư vấn dịch vụ", "0911000006", "thuylinh.staff@example.com"),
        new("staff07", "Huỳnh Quốc Huy", "Điều phối chăm sóc", "0911000007", "quochuy.staff@example.com"),
        new("staff08", "Bùi Khánh Vy", "Nhân viên tiếp nhận", "0911000008", "khanhvy.staff@example.com"),
        new("staff09", "Ngô Thành Đạt", "Quản lý dịch vụ", "0911000009", "thanhdat.staff@example.com"),
        new("staff10", "Cao Mỹ Duyên", "Chăm sóc thú cưng", "0911000010", "myduyen.staff@example.com")
    ];

    public static async Task SeedVeterinariansAsync(
        AppDbContext dbContext,
        IPasswordHasher<User> passwordHasher,
        IHostEnvironment environment)
    {
        if (!environment.IsDevelopment())
        {
            return;
        }

        var staffRole = await dbContext.Roles
            .FirstOrDefaultAsync(role => role.Name == "staff" && role.Status == "active");
        if (staffRole is null)
        {
            return;
        }

        var createdUsers = new List<(User User, SeedDoctor Doctor)>();
        foreach (var doctor in Doctors)
        {
            if (await dbContext.Users.AnyAsync(user => user.Username == doctor.Username))
            {
                continue;
            }

            var user = new User
            {
                RoleId = staffRole.Id,
                Username = doctor.Username,
                FullName = doctor.FullName,
                Email = doctor.Email,
                PhoneNumber = doctor.PhoneNumber,
                Address = "TP. Hồ Chí Minh",
                Status = "active",
                CreatedAt = DateTime.UtcNow
            };
            user.PasswordHash = passwordHasher.HashPassword(user, "Doctor@123");
            createdUsers.Add((user, doctor));
            dbContext.Users.Add(user);
        }

        if (createdUsers.Count == 0)
        {
            return;
        }

        await dbContext.SaveChangesAsync();

        foreach (var (user, doctor) in createdUsers)
        {
            dbContext.Veterinarians.Add(new Veterinarian
            {
                UserId = user.Id,
                Specialty = doctor.Specialty,
                LicenseNo = $"VET-DEMO-{doctor.Username[6..].ToUpperInvariant()}",
                YearsOfExperience = doctor.YearsOfExperience,
                Status = "active",
                CreatedAt = DateTime.UtcNow
            });
        }

        await dbContext.SaveChangesAsync();
    }

    public static async Task SeedStaffAsync(
        AppDbContext dbContext,
        IPasswordHasher<User> passwordHasher,
        IHostEnvironment environment)
    {
        if (!environment.IsDevelopment())
        {
            return;
        }

        var staffRole = await dbContext.Roles
            .FirstOrDefaultAsync(role => role.Name == "staff" && role.Status == "active");
        if (staffRole is null)
        {
            return;
        }

        var createdUsers = new List<(User User, SeedStaff Staff)>();
        foreach (var staffMember in StaffMembers)
        {
            if (await dbContext.Users.AnyAsync(user => user.Username == staffMember.Username))
            {
                continue;
            }

            var user = new User
            {
                RoleId = staffRole.Id,
                Username = staffMember.Username,
                FullName = staffMember.FullName,
                Email = staffMember.Email,
                PhoneNumber = staffMember.PhoneNumber,
                Address = "TP. Hồ Chí Minh",
                Status = "active",
                CreatedAt = DateTime.UtcNow
            };
            user.PasswordHash = passwordHasher.HashPassword(user, "Staff@123");
            createdUsers.Add((user, staffMember));
            dbContext.Users.Add(user);
        }

        if (createdUsers.Count == 0)
        {
            return;
        }

        await dbContext.SaveChangesAsync();

        foreach (var (user, staffMember) in createdUsers)
        {
            dbContext.Staff.Add(new Staff
            {
                UserId = user.Id,
                Position = staffMember.Position,
                HireDate = DateTime.Today,
                Status = "active",
                CreatedAt = DateTime.UtcNow
            });
        }

        await dbContext.SaveChangesAsync();
    }

    private sealed record SeedDoctor(
        string Username,
        string FullName,
        string Specialty,
        int YearsOfExperience,
        string PhoneNumber,
        string Email);

    private sealed record SeedStaff(
        string Username,
        string FullName,
        string Position,
        string PhoneNumber,
        string Email);
}
