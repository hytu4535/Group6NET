using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using PetManagementSystem.Data;

#nullable disable

namespace PetManagementSystem.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261206230000_AddAdminReplyToFeedback")]
public partial class AddAdminReplyToFeedback : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "admin_reply",
            table: "feedbacks",
            type: "nvarchar(2000)",
            maxLength: 2000,
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "admin_reply",
            table: "feedbacks");
    }
}
