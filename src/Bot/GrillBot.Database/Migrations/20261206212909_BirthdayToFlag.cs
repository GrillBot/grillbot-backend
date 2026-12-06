using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GrillBot.Database.Migrations
{
    /// <summary>
    /// The birth date moved to UserManagementService. The bot keeps only the fact that a user has one,
    /// as the HaveBirthday user flag (1024), so the V1 user list can still show and filter it.
    /// The dates must be copied to UserManagementService before this migration runs; it drops them.
    /// </summary>
    public partial class BirthdayToFlag : Migration
    {
        private const int HaveBirthdayFlag = 1024;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($"UPDATE public.\"Users\" SET \"Flags\" = \"Flags\" | {HaveBirthdayFlag} WHERE \"Birthday\" IS NOT NULL;");

            migrationBuilder.DropColumn(
                name: "Birthday",
                table: "Users");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The dates themselves stay in UserManagementService; only the column comes back, empty.
            migrationBuilder.AddColumn<DateTime>(
                name: "Birthday",
                table: "Users",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.Sql($"UPDATE public.\"Users\" SET \"Flags\" = \"Flags\" & ~{HaveBirthdayFlag};");
        }
    }
}
