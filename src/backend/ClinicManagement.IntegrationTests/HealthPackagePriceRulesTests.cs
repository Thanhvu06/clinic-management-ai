using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Application.Common.Models;

namespace ClinicManagement.IntegrationTests;

public class HealthPackagePriceRulesTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string AdminPackages = "/api/v1/admin/health-packages";

    public static TheoryData<decimal?> InvalidPrices => new() { -1m, 0m, null, 0.009m };

    [Theory]
    [MemberData(nameof(InvalidPrices))]
    public async Task Create_and_update_reject_non_positive_or_missing_price(decimal? price)
    {
        await AuthenticateAsync("admin@test.com");
        var code = NewCode();

        using var create = await Client.PostAsJsonAsync(AdminPackages, Payload(code, price, ["Khám nội"]));
        await AssertErrorAsync(create, "INVALID_PACKAGE_PRICE");

        var id = await CreateValidAsync(code, 750000m);
        using var update = await Client.PutAsJsonAsync($"{AdminPackages}/{id}", Payload(null, price, ["Khám nội"], "Tên không được lưu"));
        await AssertErrorAsync(update, "INVALID_PACKAGE_PRICE");

        var saved = await GetAsync(id);
        Assert.Equal(750000m, saved.GetProperty("price").GetDecimal());
        Assert.Equal("Gói kiểm thử giá", saved.GetProperty("name").GetString());
    }

    public static TheoryData<string[]?> InvalidServices => new() { Array.Empty<string>(), new[] { "", "   ", "\t" }, null };

    [Theory]
    [MemberData(nameof(InvalidServices))]
    public async Task Create_and_update_reject_packages_without_services(string[]? services)
    {
        await AuthenticateAsync("admin@test.com");
        var code = NewCode();

        using var create = await Client.PostAsJsonAsync(AdminPackages, Payload(code, 500000m, services));
        await AssertErrorAsync(create, "INVALID_PACKAGE_SERVICES");

        var id = await CreateValidAsync(code, 500000m);
        using var update = await Client.PutAsJsonAsync($"{AdminPackages}/{id}", Payload(null, 500000m, services));
        await AssertErrorAsync(update, "INVALID_PACKAGE_SERVICES");

        var saved = await GetAsync(id);
        Assert.Equal(["Khám nội", "Xét nghiệm máu"], saved.GetProperty("includedServices").EnumerateArray().Select(s => s.GetString()));
    }

    [Fact]
    public async Task Services_are_trimmed_and_deduplicated_and_minimum_price_is_accepted()
    {
        await AuthenticateAsync("admin@test.com");
        using var create = await Client.PostAsJsonAsync(AdminPackages, Payload(NewCode(), 0.01m, [" Khám nội ", "khám nội", "", "Xét nghiệm máu"]));

        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        using var json = JsonDocument.Parse(await create.Content.ReadAsStringAsync());
        var data = json.RootElement.GetProperty("data");
        Assert.Equal(0.01m, data.GetProperty("price").GetDecimal());
        Assert.Equal(["Khám nội", "Xét nghiệm máu"], data.GetProperty("includedServices").EnumerateArray().Select(s => s.GetString()));
    }

    private static string NewCode() => $"PKG-PR-{Guid.NewGuid():N}"[..18];

    private static object Payload(string? code, decimal? price, string[]? services, string name = "Gói kiểm thử giá") => new
    {
        code, name, description = "Mô tả gói", targetAudience = "Người lớn", price,
        includedServices = services, imageUrl = "", isActive = true
    };

    private async Task<long> CreateValidAsync(string code, decimal price)
    {
        using var response = await Client.PostAsJsonAsync(AdminPackages, Payload(code, price, ["Khám nội", "Xét nghiệm máu"]));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("data").GetProperty("id").GetInt64();
    }

    private async Task<JsonElement> GetAsync(long id)
    {
        using var json = JsonDocument.Parse(await Client.GetStringAsync($"/api/v1/health-packages/{id}"));
        return json.RootElement.GetProperty("data").Clone();
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, string errorCode)
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ApiErrorResponse>();
        Assert.Equal(errorCode, error?.ErrorCode);
    }
}
