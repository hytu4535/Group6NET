using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PetManagementSystem.Migrations;

public partial class AddServiceComboOrderItems : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<int>(name: "product_id", table: "order_items", type: "int", nullable: true, oldClrType: typeof(int), oldType: "int");
        migrationBuilder.AddColumn<int>(name: "service_id", table: "order_items", type: "int", nullable: true);
        migrationBuilder.AddColumn<int>(name: "service_package_id", table: "order_items", type: "int", nullable: true);
        migrationBuilder.AddColumn<int>(name: "pet_id", table: "order_items", type: "int", nullable: true);
        migrationBuilder.AddColumn<string>(name: "item_name", table: "order_items", type: "nvarchar(255)", maxLength: 255, nullable: true);

        migrationBuilder.Sql("UPDATE oi SET item_name = p.product_name FROM order_items oi LEFT JOIN products p ON p.id = oi.product_id;");
        migrationBuilder.AlterColumn<string>(name: "item_name", table: "order_items", type: "nvarchar(255)", maxLength: 255, nullable: false, oldClrType: typeof(string), oldType: "nvarchar(255)", oldMaxLength: 255, oldNullable: true);
        migrationBuilder.CreateIndex(name: "IX_order_items_service_id", table: "order_items", column: "service_id");
        migrationBuilder.CreateIndex(name: "IX_order_items_service_package_id", table: "order_items", column: "service_package_id");
        migrationBuilder.CreateIndex(name: "IX_order_items_pet_id", table: "order_items", column: "pet_id");
        migrationBuilder.AddForeignKey(name: "FK_order_items_services_service_id", table: "order_items", column: "service_id", principalTable: "services", principalColumn: "id", onDelete: ReferentialAction.Restrict);
        migrationBuilder.AddForeignKey(name: "FK_order_items_service_packages_service_package_id", table: "order_items", column: "service_package_id", principalTable: "service_packages", principalColumn: "id", onDelete: ReferentialAction.Restrict);
        migrationBuilder.AddForeignKey(name: "FK_order_items_pets_pet_id", table: "order_items", column: "pet_id", principalTable: "pets", principalColumn: "id", onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(name: "FK_order_items_services_service_id", table: "order_items");
        migrationBuilder.DropForeignKey(name: "FK_order_items_service_packages_service_package_id", table: "order_items");
        migrationBuilder.DropForeignKey(name: "FK_order_items_pets_pet_id", table: "order_items");
        migrationBuilder.DropIndex(name: "IX_order_items_service_id", table: "order_items");
        migrationBuilder.DropIndex(name: "IX_order_items_service_package_id", table: "order_items");
        migrationBuilder.DropIndex(name: "IX_order_items_pet_id", table: "order_items");
        migrationBuilder.DropColumn(name: "service_id", table: "order_items");
        migrationBuilder.DropColumn(name: "service_package_id", table: "order_items");
        migrationBuilder.DropColumn(name: "pet_id", table: "order_items");
        migrationBuilder.DropColumn(name: "item_name", table: "order_items");
        migrationBuilder.AlterColumn<int>(name: "product_id", table: "order_items", type: "int", nullable: false, defaultValue: 0, oldClrType: typeof(int), oldType: "int", oldNullable: true);
    }
}
