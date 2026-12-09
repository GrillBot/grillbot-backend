using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GrillBot.Database.Migrations
{
    /// <summary>
    /// The legacy public API V2 UserMeasuresController was removed, because its last client (Rubbergod)
    /// moved to InfractionsController. Its method names are dropped from every API client's allowed methods.
    /// The InfractionsController permissions granted by GrantInfractionsApiMethods stay.
    /// </summary>
    public partial class RemoveLegacyUserMeasuresApiMethods : Migration
    {
        private static readonly string[] LegacyMethods =
        [
            "UserMeasuresController.CreateUserMeasuresTimeoutAsync",
            "UserMeasuresController.DeleteUserMeasureTimeoutAsync"
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var legacy in LegacyMethods)
            {
                migrationBuilder.Sql($"""
                    UPDATE "ApiClients"
                    SET "AllowedMethods" = "AllowedMethods" - '{legacy}'
                    WHERE "AllowedMethods" @> '["{legacy}"]'::jsonb;
                    """);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to restore: the legacy endpoints no longer exist, so their permissions would grant nothing.
        }
    }
}
