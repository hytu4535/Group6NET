using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PetManagementSystem.Migrations
{
    /// <inheritdoc />
    public partial class ProtectPackageEntitlements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_unavailable",
                table: "services",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "unavailable_at",
                table: "services",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "unavailable_by_user_id",
                table: "services",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "unavailable_reason",
                table: "services",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "entitlement_snapshot_json",
                table: "pet_packages",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<byte>(
                name: "entitlement_status",
                table: "pet_packages",
                type: "tinyint",
                nullable: false,
                defaultValue: (byte)0);

            migrationBuilder.AddColumn<string>(
                name: "entitlement_verification_note",
                table: "pet_packages",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "entitlement_verified_at",
                table: "pet_packages",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "entitlement_verified_by_user_id",
                table: "pet_packages",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "entitlement_snapshot_json",
                table: "order_items",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "entitlement_verification_note",
                table: "order_items",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "entitlement_verified_at",
                table: "order_items",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "entitlement_verified_by_user_id",
                table: "order_items",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "pet_package_entitlement_resolutions",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    pet_package_id = table.Column<int>(type: "int", nullable: false),
                    service_id = table.Column<int>(type: "int", nullable: false),
                    resolution_type = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    details = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    status = table.Column<byte>(type: "tinyint", nullable: false, defaultValue: (byte)0),
                    created_at = table.Column<DateTime>(type: "datetime2", nullable: false),
                    created_by_user_id = table.Column<int>(type: "int", nullable: false),
                    confirmed_at = table.Column<DateTime>(type: "datetime2", nullable: true),
                    confirmed_by_user_id = table.Column<int>(type: "int", nullable: true),
                    customer_consented_at = table.Column<DateTime>(type: "datetime2", nullable: true),
                    customer_consented_by_user_id = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pet_package_entitlement_resolutions", x => x.id);
                    table.ForeignKey(
                        name: "FK_pet_package_entitlement_resolutions_pet_packages_pet_package_id",
                        column: x => x.pet_package_id,
                        principalTable: "pet_packages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pet_package_entitlement_resolutions_services_service_id",
                        column: x => x.service_id,
                        principalTable: "services",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "service_availability_changes",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    service_id = table.Column<int>(type: "int", nullable: false),
                    is_unavailable = table.Column<bool>(type: "bit", nullable: false),
                    reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    changed_at = table.Column<DateTime>(type: "datetime2", nullable: false),
                    changed_by_user_id = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_service_availability_changes", x => x.id);
                    table.ForeignKey(
                        name: "FK_service_availability_changes_services_service_id",
                        column: x => x.service_id,
                        principalTable: "services",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_service_availability_changes_users_changed_by_user_id",
                        column: x => x.changed_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_pet_package_entitlement_resolutions_pet_package_id_service_id",
                table: "pet_package_entitlement_resolutions",
                columns: new[] { "pet_package_id", "service_id" },
                unique: true,
                filter: "[status] IN (0, 1, 2)");

            migrationBuilder.CreateIndex(
                name: "IX_pet_package_entitlement_resolutions_service_id",
                table: "pet_package_entitlement_resolutions",
                column: "service_id");

            migrationBuilder.CreateIndex(
                name: "IX_service_availability_changes_changed_by_user_id",
                table: "service_availability_changes",
                column: "changed_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_service_availability_changes_service_id",
                table: "service_availability_changes",
                column: "service_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "pet_package_entitlement_resolutions");

            migrationBuilder.DropTable(
                name: "service_availability_changes");

            migrationBuilder.DropColumn(
                name: "is_unavailable",
                table: "services");

            migrationBuilder.DropColumn(
                name: "unavailable_at",
                table: "services");

            migrationBuilder.DropColumn(
                name: "unavailable_by_user_id",
                table: "services");

            migrationBuilder.DropColumn(
                name: "unavailable_reason",
                table: "services");

            migrationBuilder.DropColumn(
                name: "entitlement_snapshot_json",
                table: "pet_packages");

            migrationBuilder.DropColumn(
                name: "entitlement_status",
                table: "pet_packages");

            migrationBuilder.DropColumn(
                name: "entitlement_verification_note",
                table: "pet_packages");

            migrationBuilder.DropColumn(
                name: "entitlement_verified_at",
                table: "pet_packages");

            migrationBuilder.DropColumn(
                name: "entitlement_verified_by_user_id",
                table: "pet_packages");

            migrationBuilder.DropColumn(
                name: "entitlement_snapshot_json",
                table: "order_items");

            migrationBuilder.DropColumn(
                name: "entitlement_verification_note",
                table: "order_items");

            migrationBuilder.DropColumn(
                name: "entitlement_verified_at",
                table: "order_items");

            migrationBuilder.DropColumn(
                name: "entitlement_verified_by_user_id",
                table: "order_items");
        }
    }
}
