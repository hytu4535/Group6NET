using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PetManagementSystem.Migrations
{
    /// <inheritdoc />
    public partial class AllowAdminPetRecognitionConfirmation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
IF OBJECT_ID(N'dbo.pet_recognition_history', N'U') IS NULL
BEGIN
        CREATE TABLE [dbo].[pet_recognition_history] (
            [id] int NOT NULL IDENTITY(1,1),
            [staff_id] int NOT NULL,
            [image_url] nvarchar(500) NOT NULL,
            [selected_pet_id] int NULL,
            [detected_species] nvarchar(50) NULL,
            [detected_breed] nvarchar(100) NULL,
            [top_similarity] decimal(5,4) NULL,
            [execution_time_ms] int NULL,
            [created_at] datetime2 NOT NULL,
            CONSTRAINT [PK_pet_recognition_history] PRIMARY KEY ([id]),
            CONSTRAINT [FK_pet_recognition_history_staff] FOREIGN KEY ([staff_id])
                REFERENCES [dbo].[staff] ([id]),
            CONSTRAINT [FK_pet_recognition_history_pet] FOREIGN KEY ([selected_pet_id])
                REFERENCES [dbo].[pets] ([id])
        );
END;");

            migrationBuilder.AlterColumn<int>(
                name: "staff_id",
                table: "pet_recognition_history",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<int>(
                name: "user_id",
                table: "pet_recognition_history",
                type: "int",
                nullable: true);

            migrationBuilder.Sql(@"
UPDATE recognitionHistory
SET user_id = staff.user_id
FROM dbo.pet_recognition_history AS recognitionHistory
INNER JOIN dbo.staff AS staff ON staff.id = recognitionHistory.staff_id;

IF EXISTS (
    SELECT 1
    FROM dbo.pet_recognition_history
    WHERE user_id IS NULL
)
    THROW 51000, 'Unable to associate existing pet recognition history with its user.', 1;");

            migrationBuilder.AlterColumn<int>(
                name: "user_id",
                table: "pet_recognition_history",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_pet_recognition_history_user_id",
                table: "pet_recognition_history",
                column: "user_id");

            migrationBuilder.AddForeignKey(
                name: "FK_pet_recognition_history_users_user_id",
                table: "pet_recognition_history",
                column: "user_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
IF EXISTS (
    SELECT 1
    FROM dbo.pet_recognition_history
    WHERE staff_id IS NULL
)
    THROW 51001, 'Admin recognition history cannot be downgraded without losing its actor.', 1;");

            migrationBuilder.DropForeignKey(
                name: "FK_pet_recognition_history_users_user_id",
                table: "pet_recognition_history");

            migrationBuilder.DropIndex(
                name: "IX_pet_recognition_history_user_id",
                table: "pet_recognition_history");

            migrationBuilder.DropColumn(
                name: "user_id",
                table: "pet_recognition_history");

            migrationBuilder.AlterColumn<int>(
                name: "staff_id",
                table: "pet_recognition_history",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);
        }
    }
}
