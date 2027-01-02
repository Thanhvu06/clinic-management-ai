using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClinicManagement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HardenBillingAndPharmacyIntegrity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Backfill legacy HealthPackage invoice items to reference HealthPackageRegistrationId instead of HealthPackageId.
            migrationBuilder.Sql("""
                UPDATE ii
                SET ii.ReferenceId = i.HealthPackageRegistrationId
                FROM InvoiceItems ii
                INNER JOIN Invoices i ON i.Id = ii.InvoiceId
                WHERE ii.ReferenceType = N'HealthPackage'
                  AND i.HealthPackageRegistrationId IS NOT NULL
                  AND ii.ReferenceId <> i.HealthPackageRegistrationId
                  AND NOT EXISTS (
                      SELECT 1
                      FROM InvoiceItems other
                      WHERE other.Id <> ii.Id
                        AND other.IsCancelled = 0
                        AND other.ReferenceType = N'HealthPackage'
                        AND other.ReferenceId = i.HealthPackageRegistrationId
                  );
                """);

            // Normalize legacy appointment-linked consultation items onto the shared ('Appointment', AppointmentId) key when safe.
            migrationBuilder.Sql("""
                UPDATE ii
                SET ii.ReferenceType = N'Appointment',
                    ii.ReferenceId = pv.AppointmentId
                FROM InvoiceItems ii
                INNER JOIN PatientVisits pv ON pv.Id = ii.ReferenceId
                WHERE ii.ReferenceType = N'Consultation'
                  AND ii.IsCancelled = 0
                  AND pv.AppointmentId IS NOT NULL
                  AND NOT EXISTS (
                      SELECT 1
                      FROM InvoiceItems other
                      WHERE other.Id <> ii.Id
                        AND other.IsCancelled = 0
                        AND other.ReferenceType = N'Appointment'
                        AND other.ReferenceId = pv.AppointmentId
                  );
                """);

            // Clamp any legacy invalid medicine values before enforcing database check constraints.
            migrationBuilder.Sql("""
                UPDATE Medicines SET StockQuantity = 0 WHERE StockQuantity < 0;
                UPDATE Medicines SET ReorderLevel = 0 WHERE ReorderLevel < 0;
                UPDATE Medicines SET UnitPrice = NULL WHERE UnitPrice IS NOT NULL AND UnitPrice <= 0;
                """);

            migrationBuilder.DropIndex(
                name: "IX_Invoices_AppointmentId",
                table: "Invoices");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Medicines_ReorderLevel_NonNegative",
                table: "Medicines",
                sql: "[ReorderLevel] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Medicines_StockQuantity_NonNegative",
                table: "Medicines",
                sql: "[StockQuantity] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Medicines_UnitPrice_Positive",
                table: "Medicines",
                sql: "[UnitPrice] IS NULL OR [UnitPrice] > 0");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_AppointmentId",
                table: "Invoices",
                column: "AppointmentId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Medicines_ReorderLevel_NonNegative",
                table: "Medicines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Medicines_StockQuantity_NonNegative",
                table: "Medicines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Medicines_UnitPrice_Positive",
                table: "Medicines");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_AppointmentId",
                table: "Invoices");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_AppointmentId",
                table: "Invoices",
                column: "AppointmentId",
                unique: true,
                filter: "[AppointmentId] IS NOT NULL AND [Status] <> 3");
        }
    }
}
