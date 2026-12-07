using PetManagementSystem.Models;

namespace PetManagementSystem.ViewModels;

public static class DoctorDirectorySorts
{
    public const string ExperienceDesc = "experience_desc";
    public const string ExperienceAsc = "experience_asc";
    public const string NameAsc = "name_asc";
    public const string NameDesc = "name_desc";
}

public class DoctorDirectoryViewModel
{
    public IReadOnlyList<Veterinarian> Doctors { get; init; } = [];
    public IReadOnlyList<string> Specialties { get; init; } = [];
    public string? Search { get; init; }
    public string? Specialty { get; init; }
    public int? MinExperience { get; init; }
    public int? MaxExperience { get; init; }
    public string Sort { get; init; } = DoctorDirectorySorts.ExperienceDesc;
    public int ActiveDoctorCount { get; init; }
    public int ExperiencedDoctorCount { get; init; }
    public int SpecialtyCount { get; init; }

    public bool HasFilters =>
        !string.IsNullOrWhiteSpace(Search) ||
        !string.IsNullOrWhiteSpace(Specialty) ||
        MinExperience.HasValue ||
        MaxExperience.HasValue ||
        Sort != DoctorDirectorySorts.ExperienceDesc;
}
