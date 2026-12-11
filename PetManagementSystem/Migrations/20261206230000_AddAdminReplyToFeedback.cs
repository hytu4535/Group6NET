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
        migrationBuilder.Sql("IF COL_LENGTH(N'dbo.feedbacks', N'admin_reply') IS NULL ALTER TABLE [dbo].[feedbacks] ADD [admin_reply] nvarchar(2000) NULL;");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "admin_reply",
            table: "feedbacks");
    }
}
