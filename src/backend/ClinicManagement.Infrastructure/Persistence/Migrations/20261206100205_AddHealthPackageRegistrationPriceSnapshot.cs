using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClinicManagement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddHealthPackageRegistrationPriceSnapshot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PackagePrice",
                table: "HealthPackageRegistrations",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            // Older registrations never stored a price, so the best available snapshot is the package price at migration time.
            // EXEC defers compilation: idempotent scripts put this UPDATE in the same batch as the ALTER that adds the column.
            migrationBuilder.Sql(
                "EXEC(N'UPDATE r SET r.PackagePrice = p.Price " +
                "FROM HealthPackageRegistrations r INNER JOIN HealthPackages p ON p.Id = r.HealthPackageId;');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PackagePrice",
                table: "HealthPackageRegistrations");
        }
    }
}
