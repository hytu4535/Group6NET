using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PetManagementSystem.Migrations
{
    /// <inheritdoc />
    public partial class AddPetPackageUsageAndBookingReservations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "usage_limit",
                table: "service_packages",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "order_item_id",
                table: "pet_packages",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "purchased_at",
                table: "pet_packages",
                type: "datetime2",
                nullable: true);

            migrationBuilder.Sql("UPDATE [pet_packages] SET [purchased_at] = CAST([start_date] AS datetime2) WHERE [purchased_at] IS NULL");

            migrationBuilder.AddColumn<int>(
                name: "total_uses",
                table: "pet_packages",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "used_uses",
                table: "pet_packages",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "pet_package_id",
                table: "appointments_services",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_pet_packages_order_item_id",
                table: "pet_packages",
                column: "order_item_id",
                unique: true,
                filter: "[order_item_id] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_appointments_services_pet_package_id",
                table: "appointments_services",
                column: "pet_package_id");

            migrationBuilder.AddForeignKey(
                name: "FK_appointments_services_pet_packages_pet_package_id",
                table: "appointments_services",
                column: "pet_package_id",
                principalTable: "pet_packages",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_pet_packages_order_items_order_item_id",
                table: "pet_packages",
                column: "order_item_id",
                principalTable: "order_items",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_appointments_services_pet_packages_pet_package_id",
                table: "appointments_services");

            migrationBuilder.DropForeignKey(
                name: "FK_pet_packages_order_items_order_item_id",
                table: "pet_packages");

            migrationBuilder.DropIndex(
                name: "IX_pet_packages_order_item_id",
                table: "pet_packages");

            migrationBuilder.DropIndex(
                name: "IX_appointments_services_pet_package_id",
                table: "appointments_services");

            migrationBuilder.DropColumn(
                name: "usage_limit",
                table: "service_packages");

            migrationBuilder.DropColumn(
                name: "order_item_id",
                table: "pet_packages");

            migrationBuilder.DropColumn(
                name: "purchased_at",
                table: "pet_packages");

            migrationBuilder.DropColumn(
                name: "total_uses",
                table: "pet_packages");

            migrationBuilder.DropColumn(
                name: "used_uses",
                table: "pet_packages");

            migrationBuilder.DropColumn(
                name: "pet_package_id",
                table: "appointments_services");
        }
    }
}
