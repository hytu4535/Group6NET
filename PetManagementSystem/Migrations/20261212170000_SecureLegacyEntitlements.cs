using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PetManagementSystem.Migrations
{
    /// <inheritdoc />
    public partial class SecureLegacyEntitlements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "verified_purchase_date",
                table: "pet_packages",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "legacy_entitlement_verifications",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    pet_package_id = table.Column<int>(type: "int", nullable: false),
                    previous_total_uses = table.Column<int>(type: "int", nullable: true),
                    previous_used_uses = table.Column<int>(type: "int", nullable: false),
                    verified_total_uses = table.Column<int>(type: "int", nullable: true),
                    verified_used_uses = table.Column<int>(type: "int", nullable: false),
                    verified_purchase_date = table.Column<DateTime>(type: "date", nullable: true),
                    evidence_note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    verified_by_user_id = table.Column<int>(type: "int", nullable: false),
                    verified_at = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_legacy_entitlement_verifications", x => x.id);
                    table.ForeignKey(
                        name: "FK_legacy_entitlement_verifications_pet_packages_pet_package_id",
                        column: x => x.pet_package_id,
                        principalTable: "pet_packages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "legacy_purchase_reviews",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    order_item_id = table.Column<int>(type: "int", nullable: false),
                    pet_package_id = table.Column<int>(type: "int", nullable: false),
                    same_purchase = table.Column<bool>(type: "bit", nullable: false),
                    evidence_note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    reviewed_by_user_id = table.Column<int>(type: "int", nullable: false),
                    reviewed_at = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_legacy_purchase_reviews", x => x.id);
                    table.ForeignKey(
                        name: "FK_legacy_purchase_reviews_order_items_order_item_id",
                        column: x => x.order_item_id,
                        principalTable: "order_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_legacy_purchase_reviews_pet_packages_pet_package_id",
                        column: x => x.pet_package_id,
                        principalTable: "pet_packages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_legacy_entitlement_verifications_pet_package_id",
                table: "legacy_entitlement_verifications",
                column: "pet_package_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_legacy_purchase_reviews_order_item_id_pet_package_id",
                table: "legacy_purchase_reviews",
                columns: new[] { "order_item_id", "pet_package_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_legacy_purchase_reviews_pet_package_id",
                table: "legacy_purchase_reviews",
                column: "pet_package_id");

            migrationBuilder.Sql(@"EXEC(N'CREATE TRIGGER [TR_pet_packages_entitlement_immutable]
ON [pet_packages] AFTER UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d LEFT JOIN inserted i ON i.id = d.id
        WHERE d.entitlement_status = 1 AND d.entitlement_snapshot_json IS NOT NULL
          AND (i.id IS NULL OR i.entitlement_status <> 1 OR i.entitlement_snapshot_json IS NULL
               OR CONVERT(varbinary(max), i.entitlement_snapshot_json) <> CONVERT(varbinary(max), d.entitlement_snapshot_json))
    )
        THROW 51001, ''Verified package snapshot is immutable.'', 1;
END')");

            migrationBuilder.Sql(@"EXEC(N'CREATE TRIGGER [TR_order_items_entitlement_immutable]
ON [order_items] AFTER UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d LEFT JOIN inserted i ON i.id = d.id
        WHERE d.entitlement_snapshot_json IS NOT NULL
          AND (i.id IS NULL OR i.entitlement_snapshot_json IS NULL
               OR CONVERT(varbinary(max), i.entitlement_snapshot_json) <> CONVERT(varbinary(max), d.entitlement_snapshot_json))
    )
        THROW 51002, ''Order snapshot is immutable.'', 1;
END')");

            migrationBuilder.Sql(@"EXEC(N'CREATE TRIGGER [TR_legacy_entitlement_verifications_immutable]
ON [legacy_entitlement_verifications] AFTER UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    THROW 51003, ''Legacy verification audit is immutable.'', 1;
END')");

            migrationBuilder.Sql(@"EXEC(N'CREATE TRIGGER [TR_legacy_purchase_reviews_immutable]
ON [legacy_purchase_reviews] AFTER UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    THROW 51004, ''Legacy purchase review is immutable.'', 1;
END')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER [TR_pet_packages_entitlement_immutable]");
            migrationBuilder.Sql("DROP TRIGGER [TR_order_items_entitlement_immutable]");
            migrationBuilder.Sql("DROP TRIGGER [TR_legacy_entitlement_verifications_immutable]");
            migrationBuilder.Sql("DROP TRIGGER [TR_legacy_purchase_reviews_immutable]");

            migrationBuilder.DropTable(
                name: "legacy_entitlement_verifications");

            migrationBuilder.DropTable(
                name: "legacy_purchase_reviews");

            migrationBuilder.DropColumn(
                name: "verified_purchase_date",
                table: "pet_packages");
        }
    }
}
