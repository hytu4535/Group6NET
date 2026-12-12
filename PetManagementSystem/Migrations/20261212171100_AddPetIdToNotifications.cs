using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PetManagementSystem.Migrations;

public partial class AddPetIdToNotifications : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "pet_id",
            table: "notifications",
            type: "int",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_notifications_pet_id",
            table: "notifications",
            column: "pet_id");

        migrationBuilder.AddForeignKey(
            name: "FK_notifications_pets_pet_id",
            table: "notifications",
            column: "pet_id",
            principalTable: "pets",
            principalColumn: "id",
            onDelete: ReferentialAction.NoAction);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(name: "FK_notifications_pets_pet_id", table: "notifications");
        migrationBuilder.DropIndex(name: "IX_notifications_pet_id", table: "notifications");
        migrationBuilder.DropColumn(name: "pet_id", table: "notifications");
    }
}
