using Microsoft.AspNetCore.Mvc.Rendering;
using PetManagementSystem.Models;

namespace PetManagementSystem.ViewModels.Appointment;

public sealed class MyAppointmentsViewModel
{
    public int? Kind { get; set; }
    public byte? Status { get; set; }
    public DateTime? FromDate { get; set; }
    public DateTime? ToDate { get; set; }
    public int? PetId { get; set; }
    public int? VetId { get; set; }
    public int TotalCount { get; set; }
    public List<PetManagementSystem.Models.Appointment> Appointments { get; set; } = [];
    public List<SelectListItem> Pets { get; set; } = [];
    public List<SelectListItem> Veterinarians { get; set; } = [];
}
