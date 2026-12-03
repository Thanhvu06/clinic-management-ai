using System.Text.RegularExpressions;
using ClinicManagement.Infrastructure.Persistence;
using ClinicManagement.Infrastructure.Persistence.Survey;
using Microsoft.Data.SqlClient;

namespace ClinicManagement.Api;

public static partial class SurveyDatabaseCommand
{
    public const string Argument = "--create-survey-db";

    [GeneratedRegex(@"^ClinicCare_QA_Survey_\d{8}$")]
    private static partial Regex SurveyDatabaseName();

    public static SqlConnectionStringBuilder Validate(string environment, bool surveyDatasetEnabled, string connectionString)
    {
        var target = new SqlConnectionStringBuilder(connectionString);
        if (!string.Equals(environment, "Development", StringComparison.Ordinal))
            throw new InvalidOperationException("Từ chối tạo DB khảo sát: chỉ cho phép môi trường Development.");
        if (!surveyDatasetEnabled)
            throw new InvalidOperationException($"Từ chối tạo DB khảo sát: cần bật {SurveyDatasetSeed.ConfigurationKey}=true.");
        if (!SurveyDatabaseName().IsMatch(target.InitialCatalog))
            throw new InvalidOperationException("Từ chối tạo DB khảo sát: tên DB phải có dạng ClinicCare_QA_Survey_yyyyMMdd.");
        return target;
    }

    public static async Task<bool> DatabaseExistsAsync(SqlConnectionStringBuilder target, CancellationToken ct = default)
    {
        var master = new SqlConnectionStringBuilder(target.ConnectionString) { InitialCatalog = "master" };
        await using var connection = new SqlConnection(master.ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT DB_ID(@name)";
        command.Parameters.AddWithValue("@name", target.InitialCatalog);
        return await command.ExecuteScalarAsync(ct) is not (null or DBNull);
    }

    public static async Task RunAsync(WebApplication app, string connectionString)
    {
        var target = Validate(app.Environment.EnvironmentName, app.Configuration.GetValue<bool>(SurveyDatasetSeed.ConfigurationKey), connectionString);
        var stopping = app.Lifetime.ApplicationStopping;
        if (await DatabaseExistsAsync(target, stopping))
            throw new InvalidOperationException($"DB {target.InitialCatalog} đã tồn tại. Lệnh chỉ tạo DB mới, không chạy lại trên DB có sẵn để tránh nhân đôi dữ liệu.");
        Console.WriteLine($"Tạo DB khảo sát: server={target.DataSource}; database={target.InitialCatalog}");
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        SurveyDatasetSummary summary;
        try { summary = await SurveyDatasetSeed.SeedFreshDatabaseAsync(services, stopping); }
        catch
        {
            // The database was created by this run, so a half-seeded copy is dropped instead of left behind.
            await services.GetRequiredService<AppDbContext>().Database.EnsureDeletedAsync(CancellationToken.None);
            Console.Error.WriteLine($"Seed lỗi; đã xóa DB {target.InitialCatalog} vừa tạo.");
            throw;
        }
        await MedicineImageSeeder.SeedAsync(services.GetRequiredService<AppDbContext>(), services.GetRequiredService<MedicineImageStorage>(),
            services.GetRequiredService<IWebHostEnvironment>(), services.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(MedicineImageSeeder)),
            stopping);
        Console.WriteLine($"Bệnh nhân: {summary.Patients}; lượt khám: {summary.Visits}");
        Console.WriteLine($"Lịch hẹn theo trạng thái: {string.Join(", ", summary.AppointmentsByStatus.Select(s => $"{s.Key}={s.Value}"))}");
        Console.WriteLine($"Doanh thu tháng này: {summary.RevenueThisMonth:N0} ₫; tháng trước: {summary.RevenuePreviousMonth:N0} ₫; tuần này: {summary.RevenueThisWeek:N0} ₫");
        Console.WriteLine($"Slot tương lai: {summary.FutureSlots}; đã xác nhận: {summary.FutureConfirmed}; chờ xác nhận: {summary.PendingConfirmations}; yêu cầu đổi/hủy: {summary.PendingChangeRequests}");
        Console.WriteLine($"Hàng đợi doctor@ hôm nay: {summary.DoctorQueueToday}; đơn nghỉ phép chờ duyệt: {summary.PendingLeaveRequests}; thông báo chưa đọc: {summary.UnreadNotifications}");
    }
}
