using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EduTwin.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAiUsageCenterAttribution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "center_id",
                table: "platform_ai_calls",
                type: "varchar(36)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_platform_ai_calls_center_id_started_at",
                table: "platform_ai_calls",
                columns: new[] { "center_id", "started_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_platform_ai_calls_center_id_started_at",
                table: "platform_ai_calls");

            migrationBuilder.DropColumn(
                name: "center_id",
                table: "platform_ai_calls");
        }
    }
}
