using Microsoft.EntityFrameworkCore;
using PetManagementSystem.Data;
using PetManagementSystem.Models;

namespace PetManagementSystem.Repositories;

public class PetRepository(AppDbContext dbContext) : IPetRepository
{
    public async Task<List<Pet>> GetAllAsync(string? searchKeyword = null)
    {
        var query = dbContext.Pets
            .Include(x => x.User)
            .Include(x => x.PetImages)
            .AsNoTracking();

        if (!string.IsNullOrWhiteSpace(searchKeyword))
        {
            var keyword = searchKeyword.Trim().ToLower();
            query = query.Where(x =>
                x.Name.ToLower().Contains(keyword) ||
                x.Species.ToLower().Contains(keyword) ||
                (x.Breed != null && x.Breed.ToLower().Contains(keyword)));
        }

        return await query.OrderBy(x => x.Id).ToListAsync();
    }

    public async Task<PagedResult<Pet>> GetPagedAsync(string? searchKeyword, string? species, string? gender, int? ownerId, bool? hasImages, int page, int pageSize)
    {
        var query = dbContext.Pets
            .Include(x => x.User)
            .Include(x => x.PetImages)
            .AsNoTracking();

        if (!string.IsNullOrWhiteSpace(searchKeyword))
        {
            var keyword = searchKeyword.Trim().ToLower();
            query = query.Where(x =>
                x.Name.ToLower().Contains(keyword) ||
                x.Species.ToLower().Contains(keyword) ||
                (x.Breed != null && x.Breed.ToLower().Contains(keyword)));
        }

        if (!string.IsNullOrWhiteSpace(species)) query = query.Where(x => x.Species == species);
        if (!string.IsNullOrWhiteSpace(gender)) query = query.Where(x => x.Gender == gender);
        if (ownerId.HasValue) query = query.Where(x => x.UserId == ownerId.Value);
        if (hasImages == true) query = query.Where(x => x.PetImages.Any());
        if (hasImages == false) query = query.Where(x => !x.PetImages.Any());

        var totalItems = await query.CountAsync();
        var items = await query
            .OrderBy(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return new PagedResult<Pet>(items, totalItems, page, pageSize);
    }

    public async Task<Pet?> GetByIdAsync(int id)
    {
        return await dbContext.Pets
            .Include(x => x.User)
            .Include(x => x.PetImages)
            .Include(x => x.PetPackages)
                .ThenInclude(pp => pp.ServicePackage)
                    .ThenInclude(sp => sp!.ServicePackageServices)
                        .ThenInclude(sps => sps.Service)
            .FirstOrDefaultAsync(x => x.Id == id);
    }

    public Task<Pet?> GetPetForImageUploadAsync(int id)
    {
        return dbContext.Pets.FirstOrDefaultAsync(pet => pet.Id == id);
    }

    public async Task<Pet?> GetByTokenAsync(string token)
    {
        var pet = await dbContext.Pets
            .Include(x => x.User)
            .Include(x => x.PetImages)
            .FirstOrDefaultAsync(x => x.QrToken == token);

        if (pet != null && string.IsNullOrWhiteSpace(pet.QrToken))
        {
            pet.QrToken = Guid.NewGuid().ToString("N");
            dbContext.Pets.Update(pet);
            await dbContext.SaveChangesAsync();
        }

        return pet;
    }

    public async Task<List<Pet>> GetByUserIdAsync(int userId)
    {
        return await dbContext.Pets
            .Include(x => x.User)
            .Include(x => x.PetImages)
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync();
    }

    public async Task AddAsync(Pet pet, string? avatarUrl = null)
    {
        pet.CreatedAt = DateTime.Now;
        if (string.IsNullOrEmpty(pet.QrToken))
        {
            pet.QrToken = Guid.NewGuid().ToString("N");
        }
        if (!string.IsNullOrWhiteSpace(avatarUrl))
        {
            pet.PetImages.Add(new PetImage
            {
                ImageUrl = avatarUrl,
                IsAvatar = true,
                UploadedAt = DateTime.UtcNow
            });
        }

        await dbContext.Pets.AddAsync(pet);
        await dbContext.SaveChangesAsync();
    }

    public async Task UpdateAsync(Pet pet, string? avatarUrl = null)
    {
        pet.UpdatedAt = DateTime.Now;
        if (!string.IsNullOrWhiteSpace(avatarUrl))
        {
            foreach (var existingAvatar in pet.PetImages.Where(image => image.IsAvatar))
            {
                existingAvatar.IsAvatar = false;
            }

            pet.PetImages.Add(new PetImage
            {
                PetId = pet.Id,
                ImageUrl = avatarUrl,
                IsAvatar = true,
                UploadedAt = DateTime.UtcNow
            });
        }

        await dbContext.SaveChangesAsync();
    }

    public async Task<bool> SetAvatarAsync(int petId, int imageId)
    {
        var images = await dbContext.PetImages
            .Where(image => image.PetId == petId)
            .ToListAsync();
        if (images.All(image => image.Id != imageId))
        {
            return false;
        }

        foreach (var image in images)
        {
            image.IsAvatar = image.Id == imageId;
        }

        await dbContext.SaveChangesAsync();
        return true;
    }

    public async Task DeleteAsync(int id)
    {
        var pet = await dbContext.Pets.FindAsync(id);
        if (pet != null)
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync();
            await ClearLostPetReferencesAsync(id);
            dbContext.Pets.Remove(pet);
            await dbContext.SaveChangesAsync();
            await transaction.CommitAsync();
        }
    }

    public async Task<PagedResult<Pet>> GetPagedByUserIdAsync(int userId, int page, int pageSize)
    {
        var query = dbContext.Pets
            .AsNoTracking()
            .Where(pet => pet.UserId == userId || pet.UserId == 0);
        var totalItems = await query.CountAsync();
        var items = await query
            .Include(pet => pet.PetImages)
            .OrderByDescending(pet => pet.CreatedAt)
            .ThenByDescending(pet => pet.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return new PagedResult<Pet>(items, totalItems, page, pageSize);
    }

    public Task<Pet?> GetByIdAndUserIdAsync(int petId, int userId)
    {
        return dbContext.Pets
            .Include(pet => pet.PetImages)
            .FirstOrDefaultAsync(pet => pet.Id == petId && (pet.UserId == userId || pet.UserId == 0));
    }

    public Task<List<Pet>> GetAdminPetImagePetsAsync()
    {
        return dbContext.Pets
            .AsNoTracking()
            .Include(pet => pet.User)
            .OrderBy(pet => pet.Name)
            .ThenBy(pet => pet.Id)
            .ToListAsync();
    }

    public Task<List<PetImage>> GetAdminPetImagesAsync()
    {
        return dbContext.PetImages.ToListAsync();
    }

    public async Task SaveGalleryReconciliationAsync(IReadOnlyCollection<PetImage> newImages)
    {
        if (newImages.Count > 0)
        {
            await dbContext.PetImages.AddRangeAsync(newImages);
        }

        await dbContext.SaveChangesAsync();
    }

    public async Task<PagedResult<PetImage>> GetAdminPetImagesPagedAsync(
        int? petId,
        string? searchKeyword,
        bool? isAvatar,
        int page,
        int pageSize)
    {
        var query = dbContext.PetImages
            .AsNoTracking()
            .Include(image => image.Pet)
                .ThenInclude(pet => pet!.User)
            .AsQueryable();

        if (petId.HasValue)
        {
            query = query.Where(image => image.PetId == petId.Value);
        }

        if (isAvatar.HasValue)
        {
            query = query.Where(image => image.IsAvatar == isAvatar.Value);
        }

        if (!string.IsNullOrWhiteSpace(searchKeyword))
        {
            var keyword = searchKeyword.Trim();
            query = query.Where(image => image.Pet != null &&
                (image.Pet.Name.Contains(keyword) ||
                 image.Pet.Species.Contains(keyword) ||
                 (image.Pet.Breed != null && image.Pet.Breed.Contains(keyword)) ||
                 (image.Pet.User != null &&
                  ((image.Pet.User.FullName != null && image.Pet.User.FullName.Contains(keyword)) ||
                   (image.Pet.User.Username != null && image.Pet.User.Username.Contains(keyword))))));
        }

        var totalItems = await query.CountAsync();
        var items = await query
            .OrderByDescending(image => image.UploadedAt)
            .ThenByDescending(image => image.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return new PagedResult<PetImage>(items, totalItems, page, pageSize);
    }

    public Task<PetImage?> GetAdminPetImageAsync(int petId, int imageId)
    {
        return dbContext.PetImages
            .Include(image => image.Pet)
                .ThenInclude(pet => pet!.User)
            .FirstOrDefaultAsync(image => image.PetId == petId && image.Id == imageId);
    }

    public Task<bool> HasAppointmentsAsync(int petId)
    {
        return dbContext.Appointments.AnyAsync(appointment => appointment.PetId == petId);
    }

    public async Task AddClientPetAsync(Pet pet)
    {
        pet.CreatedAt = DateTime.UtcNow;
        pet.QrToken = Guid.NewGuid().ToString("N");
        await dbContext.Pets.AddAsync(pet);
        await dbContext.SaveChangesAsync();
    }

    public async Task UpdateClientPetAsync(Pet pet)
    {
        pet.UpdatedAt = DateTime.UtcNow;
        await dbContext.SaveChangesAsync();
    }

    public async Task DeleteClientPetAsync(Pet pet)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync();
        await ClearLostPetReferencesAsync(pet.Id);
        dbContext.Pets.Remove(pet);
        await dbContext.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private async Task ClearLostPetReferencesAsync(int petId)
    {
        await dbContext.Notifications
            .Where(notification => notification.PetId == petId)
            .ExecuteUpdateAsync(update => update.SetProperty(notification => notification.PetId, (int?)null));
        await dbContext.PetSightings
            .Where(sighting => sighting.PetId == petId)
            .ExecuteDeleteAsync();

        foreach (var notification in dbContext.Notifications.Local.Where(item => item.PetId == petId))
        {
            notification.PetId = null;
        }
        foreach (var sighting in dbContext.PetSightings.Local.Where(item => item.PetId == petId).ToList())
        {
            dbContext.PetSightings.Remove(sighting);
        }
    }

    public async Task AddPetImageAsync(PetImage image, bool setAsAvatar)
    {
        var petImages = await dbContext.PetImages
            .Where(existing => existing.PetId == image.PetId)
            .ToListAsync();
        if (setAsAvatar || petImages.All(existing => !existing.IsAvatar))
        {
            foreach (var existing in petImages)
            {
                existing.IsAvatar = false;
            }
            image.IsAvatar = true;
        }

        await dbContext.PetImages.AddAsync(image);
        await dbContext.SaveChangesAsync();
    }

    public Task<PetImage?> GetPetImageAsync(int imageId, int petId, int userId)
    {
        return dbContext.PetImages
            .Include(image => image.Pet)
            .FirstOrDefaultAsync(image =>
                image.Id == imageId &&
                image.PetId == petId &&
                image.Pet != null &&
                image.Pet.UserId == userId);
    }

    public async Task DeletePetImageAsync(PetImage image)
    {
        dbContext.PetImages.Remove(image);
        if (image.IsAvatar)
        {
            var nextAvatar = await dbContext.PetImages
                .Where(existing => existing.PetId == image.PetId && existing.Id != image.Id)
                .OrderBy(existing => existing.UploadedAt)
                .FirstOrDefaultAsync();
            if (nextAvatar is not null)
            {
                nextAvatar.IsAvatar = true;
            }
        }
        await dbContext.SaveChangesAsync();
    }

    public async Task SetPetImageAsAvatarAsync(PetImage image)
    {
        var petImages = await dbContext.PetImages
            .Where(existing => existing.PetId == image.PetId)
            .ToListAsync();
        foreach (var existing in petImages)
        {
            existing.IsAvatar = existing.Id == image.Id;
        }
        await dbContext.SaveChangesAsync();
    }
}
