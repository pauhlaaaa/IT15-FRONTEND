using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BookEase.Migrations
{
    /// <inheritdoc />
    public partial class AddSupportRequestMessageAndStaffReplyColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Message",
                table: "SupportRequests",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "StaffReply",
                table: "SupportRequests",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.Sql(@"
                UPDATE SupportRequests
                SET Message = ISNULL(NULLIF(Message, ''), Description);
            ");

            migrationBuilder.Sql(@"
                UPDATE SupportRequests
                SET Status = CASE
                    WHEN Status = 'Open' THEN 'Pending'
                    WHEN Status = 'In Progress' THEN 'Replied'
                    WHEN Status = 'Resolved' THEN 'Closed'
                    ELSE Status
                END;
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                UPDATE SupportRequests
                SET Status = CASE
                    WHEN Status = 'Pending' THEN 'Open'
                    WHEN Status = 'Replied' THEN 'In Progress'
                    WHEN Status = 'Closed' THEN 'Resolved'
                    ELSE Status
                END;
            ");

            migrationBuilder.DropColumn(
                name: "Message",
                table: "SupportRequests");

            migrationBuilder.DropColumn(
                name: "StaffReply",
                table: "SupportRequests");
        }
    }
}
