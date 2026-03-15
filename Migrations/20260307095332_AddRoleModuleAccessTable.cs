using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BookEase.Migrations
{
    /// <inheritdoc />
    public partial class AddRoleModuleAccessTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DamagedInventory_SupportRequests_TicketId",
                table: "DamagedInventory");

            migrationBuilder.CreateTable(
                name: "RoleModuleAccesses",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Role = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ModuleKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    IsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RoleModuleAccesses", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RoleModuleAccesses_Role_ModuleKey",
                table: "RoleModuleAccesses",
                columns: new[] { "Role", "ModuleKey" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_DamagedInventory_SupportRequests_TicketId",
                table: "DamagedInventory",
                column: "TicketId",
                principalTable: "SupportRequests",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DamagedInventory_SupportRequests_TicketId",
                table: "DamagedInventory");

            migrationBuilder.DropTable(
                name: "RoleModuleAccesses");

            migrationBuilder.AddForeignKey(
                name: "FK_DamagedInventory_SupportRequests_TicketId",
                table: "DamagedInventory",
                column: "TicketId",
                principalTable: "SupportRequests",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }
    }
}
