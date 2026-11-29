using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace incidenskezelo_backend.Migrations
{
    /// <inheritdoc />
    public partial class AllowDuplicateRejectedEventReason : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_RejectedEvent_Reason",
                table: "RejectedEvent");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RejectedEvent_Reason",
                table: "RejectedEvent",
                sql: "[Reason] IN ('Malformed', 'Invalid', 'Duplicate')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_RejectedEvent_Reason",
                table: "RejectedEvent");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RejectedEvent_Reason",
                table: "RejectedEvent",
                sql: "[Reason] IN ('Malformed', 'Invalid')");
        }
    }
}
