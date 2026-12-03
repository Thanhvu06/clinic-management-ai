using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClinicManagement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPatientProfileCreatedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAtUtc",
                table: "Patients",
                type: "datetime2",
                nullable: true);

            migrationBuilder.Sql("""
                EXEC(N'
                    UPDATE p
                    SET p.CreatedAtUtc = u.CreatedAt
                    FROM [Patients] p
                    INNER JOIN [AspNetUsers] u ON u.Id = p.UserId
                    WHERE u.CreatedAt > ''0001-01-01'';
                ');
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Patients_CreatedAtUtc",
                table: "Patients",
                column: "CreatedAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Patients_CreatedAtUtc",
                table: "Patients");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "Patients");
        }
    }
}
