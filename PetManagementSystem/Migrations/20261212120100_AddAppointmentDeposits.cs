using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PetManagementSystem.Migrations
{
    /// <inheritdoc />
    public partial class AddAppointmentDeposits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "cancel_reason",
                table: "appointments",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cancel_reason_type",
                table: "appointments",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cancelled_by",
                table: "appointments",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "deposit_amount",
                table: "appointments",
                type: "decimal(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTime>(
                name: "deposit_due_at",
                table: "appointments",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "deposit_refund_amount",
                table: "appointments",
                type: "decimal(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<byte>(
                name: "deposit_status",
                table: "appointments",
                type: "tinyint",
                nullable: false,
                defaultValue: (byte)0);

            migrationBuilder.AddColumn<decimal>(
                name: "remaining_amount",
                table: "appointments",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "service_total",
                table: "appointments",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "settled_at",
                table: "appointments",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "settled_by",
                table: "appointments",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "settlement_method",
                table: "appointments",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "appointment_deposits",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    appointment_id = table.Column<int>(type: "int", nullable: false),
                    amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    method = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    transaction_code = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2", nullable: false),
                    url_issued_at = table.Column<DateTime>(type: "datetime2", nullable: true),
                    paid_at = table.Column<DateTime>(type: "datetime2", nullable: true),
                    received_by = table.Column<int>(type: "int", nullable: true),
                    note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    refund_status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    refund_amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false, defaultValue: 0m),
                    refunded_by = table.Column<int>(type: "int", nullable: true),
                    refunded_at = table.Column<DateTime>(type: "datetime2", nullable: true),
                    refund_reference = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_appointment_deposits", x => x.id);
                    table.ForeignKey(
                        name: "FK_appointment_deposits_appointments_appointment_id",
                        column: x => x.appointment_id,
                        principalTable: "appointments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_appointment_deposits_appointment_id",
                table: "appointment_deposits",
                column: "appointment_id");

            migrationBuilder.CreateIndex(
                name: "IX_appointment_deposits_transaction_code",
                table: "appointment_deposits",
                column: "transaction_code",
                unique: true,
                filter: "[transaction_code] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "appointment_deposits");

            migrationBuilder.DropColumn(
                name: "cancel_reason",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "cancel_reason_type",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "cancelled_by",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "deposit_amount",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "deposit_due_at",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "deposit_refund_amount",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "deposit_status",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "remaining_amount",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "service_total",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "settled_at",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "settled_by",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "settlement_method",
                table: "appointments");

        }
    }
}
