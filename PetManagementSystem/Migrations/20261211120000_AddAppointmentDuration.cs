using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PetManagementSystem.Migrations;

public partial class AddAppointmentDuration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(name: "duration_minutes", table: "appointments", type: "int", nullable: false, defaultValue: 60);
        migrationBuilder.Sql(@"
UPDATE appointments
SET duration_minutes = COALESCE((
    SELECT SUM(s.duration_minutes)
    FROM appointments_services aps
    INNER JOIN services s ON s.id = aps.service_id
    WHERE aps.appointment_id = appointments.id
), 60);");
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "duration_minutes", table: "appointments");
}
