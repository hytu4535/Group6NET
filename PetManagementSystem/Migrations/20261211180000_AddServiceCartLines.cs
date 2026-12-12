using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PetManagementSystem.Migrations;

public partial class AddServiceCartLines : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<int>(name: "product_id", table: "cart_items", type: "int", nullable: true, oldClrType: typeof(int), oldType: "int");
        migrationBuilder.AddColumn<int>(name: "service_id", table: "cart_items", type: "int", nullable: true);
        migrationBuilder.AddColumn<int>(name: "service_package_id", table: "cart_items", type: "int", nullable: true);
        migrationBuilder.AddColumn<int>(name: "pet_id", table: "cart_items", type: "int", nullable: true);

        migrationBuilder.CreateIndex(name: "IX_cart_items_service_id", table: "cart_items", column: "service_id");
        migrationBuilder.CreateIndex(name: "IX_cart_items_service_package_id", table: "cart_items", column: "service_package_id");
        migrationBuilder.CreateIndex(name: "IX_cart_items_pet_id", table: "cart_items", column: "pet_id");

        migrationBuilder.AddForeignKey(name: "FK_cart_items_services_service_id", table: "cart_items", column: "service_id", principalTable: "services", principalColumn: "id", onDelete: ReferentialAction.Restrict);
        migrationBuilder.AddForeignKey(name: "FK_cart_items_service_packages_service_package_id", table: "cart_items", column: "service_package_id", principalTable: "service_packages", principalColumn: "id", onDelete: ReferentialAction.Restrict);
        migrationBuilder.AddForeignKey(name: "FK_cart_items_pets_pet_id", table: "cart_items", column: "pet_id", principalTable: "pets", principalColumn: "id", onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(name: "FK_cart_items_services_service_id", table: "cart_items");
        migrationBuilder.DropForeignKey(name: "FK_cart_items_service_packages_service_package_id", table: "cart_items");
        migrationBuilder.DropForeignKey(name: "FK_cart_items_pets_pet_id", table: "cart_items");
        migrationBuilder.DropIndex(name: "IX_cart_items_service_id", table: "cart_items");
        migrationBuilder.DropIndex(name: "IX_cart_items_service_package_id", table: "cart_items");
        migrationBuilder.DropIndex(name: "IX_cart_items_pet_id", table: "cart_items");
        migrationBuilder.DropColumn(name: "service_id", table: "cart_items");
        migrationBuilder.DropColumn(name: "service_package_id", table: "cart_items");
        migrationBuilder.DropColumn(name: "pet_id", table: "cart_items");
        migrationBuilder.AlterColumn<int>(name: "product_id", table: "cart_items", type: "int", nullable: false, defaultValue: 0, oldClrType: typeof(int), oldType: "int", oldNullable: true);
    }
}
