using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using PetManagementSystem.Data;

#nullable disable

namespace PetManagementSystem.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261207173600_RestoreServicePackageServices")]
public partial class RestoreServicePackageServices : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(@"
IF OBJECT_ID(N'[dbo].[service_package_services]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[service_package_services] (
        [package_id] int NOT NULL,
        [service_id] int NOT NULL,
        CONSTRAINT [PK_service_package_services] PRIMARY KEY ([package_id], [service_id]),
        CONSTRAINT [FK_service_package_services_service_packages_package_id]
            FOREIGN KEY ([package_id]) REFERENCES [dbo].[service_packages] ([id]) ON DELETE CASCADE,
        CONSTRAINT [FK_service_package_services_services_service_id]
            FOREIGN KEY ([service_id]) REFERENCES [dbo].[services] ([id]) ON DELETE CASCADE
    );

    CREATE INDEX [IX_service_package_services_service_id]
        ON [dbo].[service_package_services] ([service_id]);
END;");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // This repair may find the table already present; dropping it could destroy existing mappings.
    }
}
