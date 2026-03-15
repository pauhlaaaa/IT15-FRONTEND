using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BookEase.Migrations
{
    /// <inheritdoc />
    public partial class RefreshInventoryStatusForReturnsAndCancellations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW IF EXISTS [dbo].[View_InventoryStatus];");

            migrationBuilder.Sql(@"
CREATE VIEW [dbo].[View_InventoryStatus] AS
SELECT
    b.Id AS BookId,
    b.Title,
    b.Author,
    b.ISBN,
    b.Category,
    b.Price,
    b.Stock AS StocksLeft,
    b.ImageUrl,
    ISNULL(SUM(CASE
        WHEN o.Id IS NOT NULL AND o.ShippingStatus NOT IN ('Cancelled', 'Returned') THEN oi.Quantity
        ELSE 0
    END), 0) AS TotalSold,
    CASE
        WHEN b.Stock = 0 THEN 'Out of Stock'
        WHEN b.Stock <= 5 THEN 'Low Stock'
        ELSE 'In Stock'
    END AS [Status]
FROM Books b
LEFT JOIN OrderItems oi ON b.Id = oi.BookId
LEFT JOIN Orders o ON o.Id = oi.OrderId AND o.IsActive = 1
WHERE b.IsActive = 1
GROUP BY b.Id, b.Title, b.Author, b.ISBN, b.Category, b.Price, b.Stock, b.ImageUrl;
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW IF EXISTS [dbo].[View_InventoryStatus];");

            migrationBuilder.Sql(@"
CREATE VIEW [dbo].[View_InventoryStatus] AS
SELECT
    b.Id AS BookId,
    b.Title,
    b.Author,
    b.ISBN,
    b.Category,
    b.Price,
    b.Stock AS StocksLeft,
    b.ImageUrl,
    ISNULL(SUM(oi.Quantity), 0) AS TotalSold,
    CASE
        WHEN b.Stock = 0 THEN 'Out of Stock'
        WHEN b.Stock <= 5 THEN 'Low Stock'
        ELSE 'In Stock'
    END AS [Status]
FROM Books b
LEFT JOIN OrderItems oi ON b.Id = oi.BookId
WHERE b.IsActive = 1
GROUP BY b.Id, b.Title, b.Author, b.ISBN, b.Category, b.Price, b.Stock, b.ImageUrl;
");
        }
    }
}
