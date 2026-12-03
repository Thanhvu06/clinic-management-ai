using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClinicManagement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAiUnansweredQuestions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AiUnansweredQuestions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Channel = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Role = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Outcome = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    IntentGroup = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    MaskedQuestion = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Fingerprint = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AiUnansweredQuestions", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AiUnansweredQuestions_Fingerprint_OccurredAtUtc",
                table: "AiUnansweredQuestions",
                columns: new[] { "Fingerprint", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AiUnansweredQuestions_OccurredAtUtc",
                table: "AiUnansweredQuestions",
                column: "OccurredAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AiUnansweredQuestions");
        }
    }
}
