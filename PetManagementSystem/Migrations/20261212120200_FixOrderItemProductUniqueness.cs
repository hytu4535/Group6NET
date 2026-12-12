using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PetManagementSystem.Migrations
{
    /// <inheritdoc />
    public partial class FixOrderItemProductUniqueness : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DECLARE @constraintName sysname, @indexName sysname, @sql nvarchar(max);

                SELECT TOP (1) @constraintName = kc.name
                FROM sys.key_constraints AS kc
                WHERE kc.parent_object_id = OBJECT_ID(N'dbo.order_items')
                  AND kc.type = N'UQ'
                  AND EXISTS (
                      SELECT 1 FROM sys.index_columns AS ic
                      JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                      WHERE ic.object_id = kc.parent_object_id AND ic.index_id = kc.unique_index_id
                        AND ic.key_ordinal > 0 AND c.name = N'order_id')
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
                    SET @sql = N'ALTER TABLE dbo.order_items DROP CONSTRAINT ' + QUOTENAME(@constraintName);
                    EXEC sys.sp_executesql @sql;
                END
                ELSE
                BEGIN
                    SELECT TOP (1) @indexName = i.name
                    FROM sys.indexes AS i
                    WHERE i.object_id = OBJECT_ID(N'dbo.order_items')
                      AND i.is_unique = 1 AND i.is_primary_key = 0 AND i.is_unique_constraint = 0
                      AND i.has_filter = 0
                      AND EXISTS (
                          SELECT 1 FROM sys.index_columns AS ic
                          JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                          WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id
                            AND ic.key_ordinal > 0 AND c.name = N'order_id')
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
                        SET @sql = N'DROP INDEX ' + QUOTENAME(@indexName) + N' ON dbo.order_items';
                        EXEC sys.sp_executesql @sql;
                    END
                END;

                IF NOT EXISTS (SELECT 1 FROM sys.indexes
                    WHERE object_id = OBJECT_ID(N'dbo.order_items') AND name = N'IX_order_items_order_id')
                    CREATE INDEX [IX_order_items_order_id] ON [dbo].[order_items] ([order_id]);
                """);

            migrationBuilder.CreateIndex(
                name: "IX_order_items_order_id_product_id",
                table: "order_items",
                columns: new[] { "order_id", "product_id" },
                unique: true,
                filter: "[product_id] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM dbo.order_items WHERE product_id IS NULL
                           GROUP BY order_id HAVING COUNT(*) > 1)
                    THROW 50000, 'Cannot restore the legacy constraint while an order contains multiple non-product lines.', 1;
                """);

            migrationBuilder.DropIndex(
                name: "IX_order_items_order_id_product_id",
                table: "order_items");

            migrationBuilder.AddUniqueConstraint(
                name: "UQ_order_items_order_id_product_id",
                table: "order_items",
                columns: new[] { "order_id", "product_id" });
        }
    }
}
