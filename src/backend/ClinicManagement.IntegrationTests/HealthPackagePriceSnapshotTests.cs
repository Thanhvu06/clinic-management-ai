using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClinicManagement.IntegrationTests;

public class HealthPackagePriceSnapshotTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task Price_change_applies_only_to_new_registrations_and_invoices_keep_the_registered_price()
    {
        using var admin = await CreateAuthenticatedClientAsync("admin@test.com");
        using var create = await admin.PostAsJsonAsync("/api/v1/admin/health-packages", new
        {
            code = $"PKG-SNAP-{Guid.NewGuid():N}"[..18], name = "Gói giá chụp lại", description = "Mô tả", targetAudience = "Người lớn",
            price = 500000m, includedServices = new[] { "Khám nội" }, imageUrl = "", isActive = true
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var packageId = (await DataAsync(create)).GetProperty("id").GetInt64();

        using var patient1 = await CreateAuthenticatedClientAsync("pat1@test.com");
        var oldRegistration = await RegisterAsync(patient1, packageId, 6);
        Assert.Equal(500000m, oldRegistration.GetProperty("healthPackagePrice").GetDecimal());
        var oldId = oldRegistration.GetProperty("id").GetInt64();

        using var reception = await CreateAuthenticatedClientAsync("rec@test.com");
        (await reception.PostAsJsonAsync($"/api/v1/reception/health-package-registrations/{oldId}/confirm", new { notes = "OK" })).EnsureSuccessStatusCode();

        using var update = await admin.PutAsJsonAsync($"/api/v1/admin/health-packages/{packageId}", new
        {
            name = "Gói giá chụp lại", description = "Mô tả", targetAudience = "Người lớn",
            price = 900000m, includedServices = new[] { "Khám nội" }, imageUrl = "", isActive = true
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        using var invoice = await reception.PostAsJsonAsync("/api/v1/reception/billing/invoices/health-package", new { healthPackageRegistrationId = oldId });
        Assert.Equal(HttpStatusCode.Created, invoice.StatusCode);
        var invoiceData = await DataAsync(invoice);
        Assert.Equal(500000m, invoiceData.GetProperty("totalAmount").GetDecimal());
        Assert.Equal(500000m, invoiceData.GetProperty("items")[0].GetProperty("unitPrice").GetDecimal());

        using var detail = await patient1.GetAsync($"/api/v1/patient/health-package-registrations/{oldId}");
        Assert.Equal(500000m, (await DataAsync(detail)).GetProperty("healthPackagePrice").GetDecimal());
        using var mine = await patient1.GetAsync("/api/v1/patient/health-package-registrations");
        var listed = (await DataAsync(mine)).EnumerateArray().Single(r => r.GetProperty("id").GetInt64() == oldId);
        Assert.Equal(500000m, listed.GetProperty("healthPackagePrice").GetDecimal());
        var code = oldRegistration.GetProperty("registrationCode").GetString();
        using var receptionList = await reception.GetAsync($"/api/v1/reception/health-package-registrations?search={code}");
        var receptionItem = (await DataAsync(receptionList)).GetProperty("items").EnumerateArray().Single(r => r.GetProperty("id").GetInt64() == oldId);
        Assert.Equal(500000m, receptionItem.GetProperty("healthPackagePrice").GetDecimal());

        using var patient2 = await CreateAuthenticatedClientAsync("pat2@test.com");
        var newRegistration = await RegisterAsync(patient2, packageId, 7);
        Assert.Equal(900000m, newRegistration.GetProperty("healthPackagePrice").GetDecimal());

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(500000m, (await db.HealthPackageRegistrations.AsNoTracking().SingleAsync(r => r.Id == oldId)).PackagePrice);
        Assert.Equal(900000m, (await db.HealthPackageRegistrations.AsNoTracking().SingleAsync(r => r.Id == newRegistration.GetProperty("id").GetInt64())).PackagePrice);
    }

    private static async Task<JsonElement> RegisterAsync(HttpClient client, long packageId, int daysAhead)
    {
        using var response = await client.PostAsJsonAsync("/api/v1/patient/health-package-registrations", new
        {
            healthPackageId = packageId, preferredDate = GetFutureWorkingDate(daysAhead), contactPhone = "0901234567"
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await DataAsync(response);
    }

    private static async Task<JsonElement> DataAsync(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("data").Clone();
    }
}
