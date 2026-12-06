using System.Net;
using System.Net.Http.Json;
using ClinicManagement.Application.Common.Models;
using ClinicManagement.Application.Medicines.DTOs;
using Xunit;

namespace ClinicManagement.IntegrationTests;

public class MedicinePriceValidationTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string Medicines = "/api/v1/admin/medicines";

    [Theory]
    [InlineData(-5000)]
    [InlineData(0)]
    [InlineData(null)]
    public async Task CreateAndUpdateRejectInvalidPricesWithoutSavingChanges(int? invalidPrice)
    {
        await AuthenticateAsync("admin@test.com");
        var code = "PRICE-" + Guid.NewGuid().ToString("N");
        var invalidCreate = await Client.PostAsJsonAsync(Medicines, new { code, name = "Thuốc kiểm thử", unit = "Viên", unitPrice = invalidPrice });
        await AssertInvalidPriceAsync(invalidCreate);

        var validCreate = await Client.PostAsJsonAsync(Medicines, new { code, name = "Thuốc kiểm thử", unit = "Viên", unitPrice = 5000 });
        validCreate.EnsureSuccessStatusCode();
        var created = await validCreate.Content.ReadFromJsonAsync<ApiResponse<MedicineDto>>();
        Assert.NotNull(created?.Data);
        var url = $"{Medicines}/{created.Data.Id}";
        var invalidUpdate = await Client.PutAsJsonAsync(url, new { name = "Tên không được lưu", unit = "Viên", unitPrice = invalidPrice });
        await AssertInvalidPriceAsync(invalidUpdate);

        var saved = await Client.GetFromJsonAsync<ApiResponse<MedicineDto>>(url);
        Assert.NotNull(saved?.Data);
        Assert.Equal(5000m, saved.Data.UnitPrice);
        Assert.Equal("Thuốc kiểm thử", saved.Data.Name);
    }

    private static async Task AssertInvalidPriceAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ApiErrorResponse>();
        Assert.NotNull(error);
        Assert.Equal("INVALID_MEDICINE_PRICE", error.ErrorCode);
        Assert.Contains("Đơn giá bán phải lớn hơn 0", error.Message);
    }
}
