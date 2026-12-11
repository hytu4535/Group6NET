using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PetManagementSystem.Migrations
{
    /// <inheritdoc />
    public partial class AddServiceTypeToServices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte>(
                name: "service_type",
                table: "services",
                type: "tinyint",
                nullable: false,
                defaultValue: (byte)1);

            migrationBuilder.Sql(
                @"UPDATE [services]
                  SET [service_type] = 2
                  WHERE LOWER([name]) LIKE N'%tắm%'
                     OR LOWER([name]) LIKE N'%cắt tỉa%'
                     OR LOWER([name]) LIKE N'%vệ sinh%'
                     OR LOWER([name]) LIKE N'%spa%'
                     OR LOWER([name]) LIKE N'%chải lông%'
                     OR LOWER([name]) LIKE N'%cạo vôi%';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "service_type",
                table: "services");
        }
    }
}
