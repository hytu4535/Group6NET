namespace PetManagementSystem.Services;

public sealed class PetGalleryImageStorage(IWebHostEnvironment environment)
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg",
        ".jpeg",
        ".png",
        ".webp"
    };

    private readonly string _galleryDirectory = Path.GetFullPath(
        Path.Combine(environment.ContentRootPath, "..", "Storage", "gallery"));

    public async Task<(string Url, string FilePath)> SaveAsync(int petId, IFormFile file)
    {
        var petCode = $"PET{petId:000}";
        var directory = Path.Combine(_galleryDirectory, petCode);
        Directory.CreateDirectory(directory);

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var fileName = $"{Guid.NewGuid():N}{extension}";
        var filePath = Path.Combine(directory, fileName);
        try
        {
            await using var stream = new FileStream(filePath, FileMode.CreateNew, FileAccess.Write);
            await file.CopyToAsync(stream);
        }
        catch
        {
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }

            throw;
        }

        return ($"/gallery/{petCode}/{fileName}", filePath);
    }

    public List<(int PetId, string ImageKey, string ImageUrl, DateTime UploadedAt)> GetGalleryImageFiles()
    {
        var images = new List<(int PetId, string ImageKey, string ImageUrl, DateTime UploadedAt)>();
        if (!Directory.Exists(_galleryDirectory))
        {
            return images;
        }

        foreach (var directory in Directory.EnumerateDirectories(_galleryDirectory))
        {
            var petCode = Path.GetFileName(directory);
            if (!IsPetCode(petCode) ||
                !int.TryParse(petCode.AsSpan(3), out var petId) ||
                !string.Equals(petCode, $"PET{petId:000}", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var filePath in Directory.EnumerateFiles(directory))
            {
                var imageKey = Path.GetFileName(filePath);
                if (!IsSafeGalleryFileName(imageKey))
                {
                    continue;
                }

                images.Add((
                    petId,
                    imageKey,
                    $"/gallery/{petCode}/{Uri.EscapeDataString(imageKey)}",
                    File.GetLastWriteTimeUtc(filePath)));
            }
        }

        return images;
    }

    public bool TryGetFilePath(string imageUrl, out string filePath)
    {
        filePath = string.Empty;
        if (!TryGetGalleryImageKeyFromUrl(imageUrl, out var petId, out var imageKey))
        {
            return false;
        }

        var candidate = Path.GetFullPath(
            Path.Combine(_galleryDirectory, $"PET{petId:000}", imageKey));
        var galleryRoot = _galleryDirectory + Path.DirectorySeparatorChar;
        if (!candidate.StartsWith(galleryRoot, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        filePath = candidate;
        return true;
    }

    public bool TryGetGalleryImageKey(int petId, string imageUrl, out string imageKey)
    {
        imageKey = string.Empty;
        if (!TryGetGalleryImageKeyFromUrl(imageUrl, out var imagePetId, out var parsedImageKey) ||
            imagePetId != petId)
        {
            return false;
        }

        imageKey = parsedImageKey;
        return true;
    }

    public bool TryGetGalleryUrlForLegacyImage(int petId, string imageUrl, out string galleryUrl)
    {
        galleryUrl = string.Empty;
        if (!TryGetGalleryImageKey(petId, imageUrl, out var imageKey) ||
            !imageUrl.StartsWith("/PetImages/File?", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var petCode = $"PET{petId:000}";
        var candidate = Path.GetFullPath(Path.Combine(_galleryDirectory, petCode, imageKey));
        var galleryRoot = _galleryDirectory + Path.DirectorySeparatorChar;
        if (!candidate.StartsWith(galleryRoot, StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(candidate))
        {
            return false;
        }

        galleryUrl = $"/gallery/{petCode}/{Uri.EscapeDataString(imageKey)}";
        return true;
    }

    public bool TryDeleteFile(string imageUrl)
    {
        if (!TryGetFilePath(imageUrl, out var filePath) || !File.Exists(filePath))
        {
            return false;
        }

        File.Delete(filePath);
        return true;
    }

    private static bool IsPetCode(string value) =>
        value.StartsWith("PET", StringComparison.Ordinal) &&
        int.TryParse(value.AsSpan(3), out var petId) &&
        petId > 0;

    private bool TryGetGalleryImageKeyFromUrl(
        string imageUrl,
        out int petId,
        out string imageKey)
    {
        petId = 0;
        imageKey = string.Empty;

        var segments = imageUrl.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 3 &&
            string.Equals(segments[0], "gallery", StringComparison.Ordinal) &&
            IsPetCode(segments[1]) &&
            IsImageFileName(segments[2]) &&
            int.TryParse(segments[1].AsSpan(3), out petId) &&
            string.Equals(segments[1], $"PET{petId:000}", StringComparison.Ordinal))
        {
            imageKey = segments[2];
            return true;
        }

        const string legacyRoute = "/PetImages/File?";
        if (!imageUrl.StartsWith(legacyRoute, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        foreach (var pair in imageUrl[legacyRoute.Length..].Split('&'))
        {
            var parts = pair.Split('=', 2);
            if (parts.Length != 2)
            {
                continue;
            }

            var key = Uri.UnescapeDataString(parts[0]);
            var value = Uri.UnescapeDataString(parts[1]);
            if (string.Equals(key, "petId", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(value, out var parsedPetId))
            {
                petId = parsedPetId;
            }
            else if (string.Equals(key, "imageKey", StringComparison.OrdinalIgnoreCase))
            {
                imageKey = value;
            }
        }

        return petId > 0 &&
            string.Equals(imageKey, Path.GetFileName(imageKey), StringComparison.Ordinal) &&
            IsSafeGalleryFileName(imageKey);
    }

    private static bool IsImageFileName(string value)
    {
        return IsSafeGalleryFileName(value);
    }

    private static bool IsSafeGalleryFileName(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        string.Equals(Path.GetFileName(value), value, StringComparison.Ordinal) &&
        AllowedExtensions.Contains(Path.GetExtension(value));
}
