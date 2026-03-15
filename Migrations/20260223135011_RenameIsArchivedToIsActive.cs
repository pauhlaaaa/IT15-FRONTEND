using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BookEase.Migrations
{
    /// <inheritdoc />
    public partial class RenameIsArchivedToIsActive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "IsArchived",
                table: "Users",
                newName: "IsActive");

            migrationBuilder.RenameColumn(
                name: "IsArchived",
                table: "SupportRequests",
                newName: "IsActive");

            migrationBuilder.RenameColumn(
                name: "IsArchived",
                table: "Payments",
                newName: "IsActive");

            migrationBuilder.RenameColumn(
                name: "IsArchived",
                table: "Orders",
                newName: "IsActive");

            migrationBuilder.RenameColumn(
                name: "IsArchived",
                table: "Invoices",
                newName: "IsActive");

            migrationBuilder.RenameColumn(
                name: "IsArchived",
                table: "Books",
                newName: "IsActive");

            // Invert all values: IsArchived=0 (not archived) → IsActive=1 (active)
            migrationBuilder.Sql("UPDATE Users SET IsActive = 1 - IsActive");
            migrationBuilder.Sql("UPDATE SupportRequests SET IsActive = 1 - IsActive");
            migrationBuilder.Sql("UPDATE Payments SET IsActive = 1 - IsActive");
            migrationBuilder.Sql("UPDATE Orders SET IsActive = 1 - IsActive");
            migrationBuilder.Sql("UPDATE Invoices SET IsActive = 1 - IsActive");
            migrationBuilder.Sql("UPDATE Books SET IsActive = 1 - IsActive");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Invert values back while column is still named IsActive
            migrationBuilder.Sql("UPDATE Users SET IsActive = 1 - IsActive");
            migrationBuilder.Sql("UPDATE SupportRequests SET IsActive = 1 - IsActive");
            migrationBuilder.Sql("UPDATE Payments SET IsActive = 1 - IsActive");
            migrationBuilder.Sql("UPDATE Orders SET IsActive = 1 - IsActive");
            migrationBuilder.Sql("UPDATE Invoices SET IsActive = 1 - IsActive");
            migrationBuilder.Sql("UPDATE Books SET IsActive = 1 - IsActive");

            migrationBuilder.RenameColumn(
                name: "IsActive",
                table: "Users",
                newName: "IsArchived");

            migrationBuilder.RenameColumn(
                name: "IsActive",
                table: "SupportRequests",
                newName: "IsArchived");

            migrationBuilder.RenameColumn(
                name: "IsActive",
                table: "Payments",
                newName: "IsArchived");

            migrationBuilder.RenameColumn(
                name: "IsActive",
                table: "Orders",
                newName: "IsArchived");

            migrationBuilder.RenameColumn(
                name: "IsActive",
                table: "Invoices",
                newName: "IsArchived");

            migrationBuilder.RenameColumn(
                name: "IsActive",
                table: "Books",
                newName: "IsArchived");
        }
    }
}
