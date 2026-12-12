using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PetManagementSystem.Migrations;

public partial class FixCartItemProductUniqueness : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The legacy unique constraint covers (cart_id, product_id). SQL Server treats NULL
        // as a value in a unique index, so it incorrectly limits each cart to one service line.
        migrationBuilder.Sql("""
            DECLARE @constraintName sysname, @indexName sysname, @sql nvarchar(max);

            SELECT TOP (1) @constraintName = kc.name
            FROM sys.key_constraints AS kc
            WHERE kc.parent_object_id = OBJECT_ID(N'dbo.cart_items')
              AND kc.type = N'UQ'
              AND EXISTS (
                  SELECT 1 FROM sys.index_columns AS ic
                  JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                  WHERE ic.object_id = kc.parent_object_id AND ic.index_id = kc.unique_index_id
                    AND ic.key_ordinal > 0 AND c.name = N'cart_id')
              AND EXISTS (
                  SELECT 1 FROM sys.index_columns AS ic
                  JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                  WHERE ic.object_id = kc.parent_object_id AND ic.index_id = kc.unique_index_id
                    AND ic.key_ordinal > 0 AND c.name = N'product_id')
              AND (SELECT COUNT(*) FROM sys.index_columns AS ic
                   WHERE ic.object_id = kc.parent_object_id AND ic.index_id = kc.unique_index_id
                     AND ic.key_ordinal > 0) = 2;

            IF @constraintName IS NOT NULL
            BEGIN
                SET @sql = N'ALTER TABLE dbo.cart_items DROP CONSTRAINT ' + QUOTENAME(@constraintName);
                EXEC sys.sp_executesql @sql;
            END
            ELSE
            BEGIN
                SELECT TOP (1) @indexName = i.name
                FROM sys.indexes AS i
                WHERE i.object_id = OBJECT_ID(N'dbo.cart_items')
                  AND i.is_unique = 1 AND i.is_primary_key = 0 AND i.is_unique_constraint = 0
                  AND i.has_filter = 0
                  AND EXISTS (
                      SELECT 1 FROM sys.index_columns AS ic
                      JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                      WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id
                        AND ic.key_ordinal > 0 AND c.name = N'cart_id')
                  AND EXISTS (
                      SELECT 1 FROM sys.index_columns AS ic
                      JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                      WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id
                        AND ic.key_ordinal > 0 AND c.name = N'product_id')
                  AND (SELECT COUNT(*) FROM sys.index_columns AS ic
                       WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id
                         AND ic.key_ordinal > 0) = 2;

                IF @indexName IS NOT NULL
                BEGIN
                    SET @sql = N'DROP INDEX ' + QUOTENAME(@indexName) + N' ON dbo.cart_items';
                    EXEC sys.sp_executesql @sql;
                END
            END;
            """);

        migrationBuilder.CreateIndex(
            name: "IX_cart_items_cart_id_product_id",
            table: "cart_items",
            columns: new[] { "cart_id", "product_id" },
            unique: true,
            filter: "[product_id] IS NOT NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_cart_items_cart_id_product_id",
            table: "cart_items");

        migrationBuilder.AddUniqueConstraint(
            name: "UQ_cart_items_cart_id_product_id",
            table: "cart_items",
            columns: new[] { "cart_id", "product_id" });
    }
}
