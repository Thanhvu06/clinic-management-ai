using ClinicManagement.Application.Common.Models;
using Microsoft.AspNetCore.Mvc;
using ClinicManagement.Api.Middlewares;
using ClinicManagement.Api;
using ClinicManagement.Application.Authentication.Interfaces;
using ClinicManagement.Application.Patients.Interfaces;
using ClinicManagement.Application.Specialties.Interfaces;
using ClinicManagement.Application.Doctors.Interfaces;
using ClinicManagement.Application.Schedules.Interfaces;
using ClinicManagement.Application.Appointments.Interfaces;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Infrastructure.Authentication;
using ClinicManagement.Infrastructure.Patients;
using ClinicManagement.Infrastructure.Specialties;
using ClinicManagement.Infrastructure.Doctors;
using ClinicManagement.Infrastructure.Schedules;
using ClinicManagement.Infrastructure.Appointments;
using ClinicManagement.Infrastructure.Identity;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Text;

var resetDemo = args.Contains("--reset-demo", StringComparer.Ordinal);
var createSurveyDb = args.Contains(SurveyDatabaseCommand.Argument, StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(args.Where(arg => arg != "--reset-demo" && arg != SurveyDatabaseCommand.Argument).ToArray());
var aiRateLimitOptions = builder.Configuration
    .GetSection(AiRateLimitOptions.SectionName)
    .Get<AiRateLimitOptions>() ?? new AiRateLimitOptions();
var aiRateLimitWindow = TimeSpan.FromSeconds(Math.Max(1, aiRateLimitOptions.WindowSeconds));
var aiTestingPermitLimit = Math.Max(1, aiRateLimitOptions.TestingPermitLimit);
var aiChatPermitLimit = Math.Max(1, aiRateLimitOptions.ChatPermitLimit);
var aiEndpointPermitLimit = Math.Max(1, aiRateLimitOptions.EndpointPermitLimit);

var connectionString = builder.Configuration.GetConnectionString("ClinicManagementDb")
    ?? "Server=(localdb)\\mssqllocaldb;Database=ClinicManagementDb;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";

if (resetDemo)
{
    try { DemoResetCommand.Validate(builder.Environment.EnvironmentName, connectionString); }
    catch (InvalidOperationException error)
    {
        Console.Error.WriteLine(error.Message);
        Environment.ExitCode = 1;
        return;
    }
}
if (createSurveyDb)
{
    try
    {
        SurveyDatabaseCommand.Validate(builder.Environment.EnvironmentName,
            builder.Configuration.GetValue<bool>(ClinicManagement.Infrastructure.Persistence.Survey.SurveyDatasetSeed.ConfigurationKey), connectionString);
    }
    catch (InvalidOperationException error)
    {
        Console.Error.WriteLine(error.Message);
        Environment.ExitCode = 1;
        return;
    }
}

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(connectionString));

// Add Identity
builder.Services.AddIdentityCore<ApplicationUser>(options =>
{
    options.User.RequireUniqueEmail = true;
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireNonAlphanumeric = true;
    options.Password.RequiredLength = 8;
    options.Lockout.AllowedForNewUsers = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
})
.AddRoles<IdentityRole<Guid>>()
.AddEntityFrameworkStores<AppDbContext>()
.AddSignInManager<SignInManager<ApplicationUser>>()
.AddDefaultTokenProviders();

// Add JWT Authentication
builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    var jwt = JwtConfiguration.Read(builder.Configuration, builder.Environment);
    options.RequireHttpsMetadata = false;
    options.SaveToken = true;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwt.Issuer,
        ValidAudience = jwt.Audience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
        ClockSkew = TimeSpan.Zero
    };

    options.Events = new JwtBearerEvents
    {
        OnTokenValidated = ClinicManagement.Api.Authentication.SessionStampTokenValidation.ValidateAsync,
        OnChallenge = context =>
        {
            context.HandleResponse();
            context.Response.StatusCode = 401;
            context.Response.ContentType = "application/json";
            var result = System.Text.Json.JsonSerializer.Serialize(new
            {
                success = false,
                message = "Chưa đăng nhập",
                errorCode = "UNAUTHORIZED"
            }, new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase });
            return context.Response.WriteAsync(result);
        },
        OnForbidden = context =>
        {
            context.Response.StatusCode = 403;
            context.Response.ContentType = "application/json";
            var result = System.Text.Json.JsonSerializer.Serialize(new
            {
                success = false,
                message = "Không có quyền",
                errorCode = "FORBIDDEN"
            }, new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase });
            return context.Response.WriteAsync(result);
        }
    };
});

builder.Services.AddAuthorization();
builder.Services.AddHttpContextAccessor();

builder.Services.AddScoped<IAuthenticationService, AuthenticationService>();
builder.Services.AddScoped<IPasswordManagementService, PasswordManagementService>();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
builder.Services.AddScoped<IPatientService, PatientService>();
builder.Services.AddScoped<ISpecialtyService, SpecialtyService>();
builder.Services.AddSingleton<ClinicManagement.Application.Common.Interfaces.IDateTimeProvider, ClinicManagement.Infrastructure.Services.DateTimeProvider>();
builder.Services.AddScoped<IDoctorService, DoctorService>();
builder.Services.AddScoped<IScheduleService, ScheduleService>();
builder.Services.AddScoped<ClinicManagement.Application.Schedules.Interfaces.IClinicClosedDayService, ClinicManagement.Infrastructure.Schedules.ClinicClosedDayService>();
builder.Services.AddOptions<ClinicManagement.Infrastructure.Schedules.ClinicOperatingHoursOptions>()
    .Bind(builder.Configuration.GetSection("ClinicOperatingHours"))
    .Validate(options => options.Mode is "Standard" or "TwentyFourSeven", "ClinicOperatingHours:Mode must be Standard or TwentyFourSeven.")
    .ValidateOnStart();
builder.Services.AddSingleton<ClinicManagement.Application.Common.Interfaces.IClinicOperatingHoursPolicy, ClinicManagement.Infrastructure.Schedules.ClinicOperatingHoursPolicy>();
builder.Services.AddScoped<IAppointmentService, AppointmentService>();
builder.Services.AddScoped<ClinicManagement.Application.Appointments.Interfaces.IAppointmentAvailabilityPolicy, ClinicManagement.Infrastructure.Appointments.AppointmentAvailabilityPolicy>();
builder.Services.AddScoped<IChangeRequestService, ChangeRequestService>();
builder.Services.AddScoped<IReceptionService, ReceptionService>();
builder.Services.AddScoped<IStaffAppointmentActionService, StaffAppointmentActionService>();
builder.Services.AddScoped<ClinicManagement.Application.Doctors.Interfaces.IDoctorContextService, ClinicManagement.Infrastructure.Doctors.DoctorContextService>();
builder.Services.AddScoped<IDoctorAppointmentService, DoctorAppointmentService>();
builder.Services.AddScoped<IRevisitService, RevisitService>();
builder.Services.AddScoped<ClinicManagement.Application.Admin.Interfaces.IAdminUserService, ClinicManagement.Infrastructure.Admin.AdminUserService>();
builder.Services.AddScoped<ClinicManagement.Application.Admin.Interfaces.IAdminSpecialtyService, ClinicManagement.Infrastructure.Admin.AdminSpecialtyService>();
builder.Services.AddScoped<ClinicManagement.Application.Admin.Interfaces.IAdminDoctorService, ClinicManagement.Infrastructure.Admin.AdminDoctorService>();
builder.Services.AddScoped<ClinicManagement.Application.Leaves.Interfaces.IDoctorLeaveService, ClinicManagement.Infrastructure.Leaves.DoctorLeaveService>();
builder.Services.AddScoped<ClinicManagement.Application.Leaves.Interfaces.IAdminLeaveService, ClinicManagement.Infrastructure.Leaves.AdminLeaveService>();
builder.Services.Configure<ClinicManagement.Infrastructure.AI.AiProviderOptions>(builder.Configuration.GetSection(ClinicManagement.Infrastructure.AI.AiProviderOptions.SectionName));
// Read through IConfiguration (which includes environment variables) so hosts and tests can override the machine key.
builder.Services.AddOptions<ClinicManagement.Infrastructure.AI.AiProviderOptions>()
    .PostConfigure<IConfiguration>((options, configuration) =>
    {
        options.ApplyConfiguredModelName(configuration[$"{ClinicManagement.Infrastructure.AI.AiProviderOptions.SectionName}:ModelName"]);
        options.ApplyEnvironmentKey(configuration["GEMINI_API_KEY"]);
    });
builder.Services.AddSingleton<ClinicManagement.Application.AI.IAiProviderConfigurationInspector, ClinicManagement.Infrastructure.AI.AiProviderConfigurationInspector>();
builder.Services.Configure<ClinicManagement.Infrastructure.AI.AiClassifierOptions>(builder.Configuration.GetSection(ClinicManagement.Infrastructure.AI.AiClassifierOptions.SectionName));
builder.Services.AddSingleton<ClinicManagement.Application.AI.Interfaces.IAiSpecialtyClassifier, ClinicManagement.Infrastructure.AI.MlNetSpecialtyClassifier>();
builder.Services.AddSingleton<ClinicManagement.Application.AI.Interfaces.IVietnameseIntentClassifier, ClinicManagement.Infrastructure.AI.VietnameseIntentClassifier>();
builder.Services.AddHttpClient<ClinicManagement.Application.AI.Interfaces.IAiSpecialtySuggestionProvider, ClinicManagement.Infrastructure.AI.PatientGeminiAiProvider>()
    .RedactLoggedHeaders(static _ => true)
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<ClinicManagement.Application.AI.Interfaces.IAiSessionSnapshotStore, ClinicManagement.Infrastructure.AI.Persistence.EfAiSessionSnapshotStore>();
builder.Services.AddScoped<ClinicManagement.Application.AI.Interfaces.IAiAuditService, ClinicManagement.Infrastructure.AI.Persistence.EfAiAuditService>();
builder.Services.AddScoped<ClinicManagement.Application.AI.Interfaces.IAiBookingConfirmationStore, ClinicManagement.Infrastructure.AI.Persistence.EfAiBookingConfirmationStore>();
builder.Services.AddScoped<ClinicManagement.Application.AI.Interfaces.IAiSpecialtyService, ClinicManagement.Infrastructure.AI.AiSpecialtyService>();
ClinicManagement.Infrastructure.AI.Knowledge.KnowledgeRegistration.AddClinicKnowledge(builder.Services, builder.Configuration);
builder.Services.AddScoped<ClinicManagement.Infrastructure.AI.AiBookingReviewIssuer>();
builder.Services.AddScoped<ClinicManagement.Infrastructure.AI.AiBookingWizardTokens>();
builder.Services.AddScoped<ClinicManagement.Infrastructure.AI.AiBookingWizardService>();
builder.Services.AddScoped<ClinicManagement.Infrastructure.Appointments.BookingReasonCheckService>();
if (!builder.Environment.IsEnvironment("Testing"))
    builder.Services.AddHostedService<ClinicManagement.Infrastructure.Appointments.BookingReasonCheckWarmup>();
var dataProtectionKeysPath = builder.Configuration["DataProtection:KeysPath"];
if (string.IsNullOrWhiteSpace(dataProtectionKeysPath))
    dataProtectionKeysPath = Path.Combine(builder.Environment.ContentRootPath, "App_Data", "DataProtection-Keys");
builder.Services.AddDataProtection()
    .SetApplicationName("ClinicCareAI")
    .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath));
builder.Services.AddScoped<ClinicManagement.Application.AI.Interfaces.IAiRoleCopilotService, ClinicManagement.Infrastructure.AI.RoleAwareCopilotOrchestrator>();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<ClinicManagement.Application.AI.Unanswered.IAiUnansweredQuestionService,ClinicManagement.Infrastructure.AI.Unanswered.AiUnansweredQuestionService>();
builder.Services.AddScoped<ClinicManagement.Application.AI.Interfaces.IClinicAiContextService, ClinicManagement.Infrastructure.AI.ClinicAiContextService>();
builder.Services.AddScoped<ClinicManagement.Application.AI.Tools.IAiSafetyGuard, ClinicManagement.Infrastructure.AI.AiSafetyGuard>();
builder.Services.AddScoped<ClinicManagement.Infrastructure.AI.SemanticSafety.PatientSafetyScreen>();
ClinicManagement.Infrastructure.AI.RoleIntentRuntimeRegistration.AddRoleIntentRuntime(builder.Services, builder.Configuration);
builder.Services.AddScoped<ClinicManagement.Application.AI.Planning.IAiStructuredPlanner, ClinicManagement.Infrastructure.AI.Planning.GeminiStructuredPlanner>();
builder.Services.AddSingleton<ClinicManagement.Application.AI.Planning.IAiProviderHealth, ClinicManagement.Infrastructure.AI.Planning.AiProviderHealth>();
builder.Services.AddScoped<ClinicManagement.Application.AI.Planning.IAiCopilotContextResolver, ClinicManagement.Infrastructure.AI.Planning.AiCopilotContextResolver>();
builder.Services.AddScoped<ClinicManagement.Application.AI.Planning.IAiConversationMemoryStore, ClinicManagement.Infrastructure.AI.Persistence.EfAiConversationMemoryStore>();
builder.Services.AddScoped<ClinicManagement.Application.AI.Planning.IAiGroundedResponseComposer, ClinicManagement.Infrastructure.AI.Planning.AiGroundedResponseComposer>();
builder.Services.AddScoped<ClinicManagement.Infrastructure.AI.Tools.PatientCopilotToolHandler>();
builder.Services.AddScoped<ClinicManagement.Infrastructure.AI.Tools.RoleCopilotToolHandler>();
builder.Services.AddScoped<ClinicManagement.Infrastructure.AI.Tools.RoleConfirmedActionToolHandler>();
builder.Services.AddScoped<ClinicManagement.Application.AI.Conversation.IAiConversationPipeline, ClinicManagement.Infrastructure.AI.AiConversationPipeline>();
foreach (var toolDefinition in ClinicManagement.Infrastructure.AI.Tools.PatientCopilotToolHandler.Definitions())
{
    var registeredDefinition = toolDefinition;
    builder.Services.AddScoped<ClinicManagement.Application.AI.Tools.IAiToolHandler>(sp =>
        new ClinicManagement.Infrastructure.AI.Tools.AiToolHandlerAdapter(
            sp.GetRequiredService<ClinicManagement.Infrastructure.AI.Tools.PatientCopilotToolHandler>(), registeredDefinition));
}
foreach (var toolDefinition in ClinicManagement.Application.AI.Tools.AiRoleToolCatalog.Definitions.Concat(ClinicManagement.Application.AI.Tools.AiRoleToolCatalog.DeterministicReadDefinitions))
{
    var registeredDefinition = toolDefinition;
    builder.Services.AddScoped<ClinicManagement.Application.AI.Tools.IAiToolHandler>(sp =>
        new ClinicManagement.Infrastructure.AI.Tools.AiToolHandlerAdapter(
            sp.GetRequiredService<ClinicManagement.Infrastructure.AI.Tools.RoleCopilotToolHandler>(), registeredDefinition));
}
foreach (var toolDefinition in ClinicManagement.Application.AI.Tools.AiRoleActionCatalog.Definitions)
{
    var registeredDefinition = toolDefinition;
    builder.Services.AddScoped<ClinicManagement.Application.AI.Tools.IAiToolHandler>(sp =>
        new ClinicManagement.Infrastructure.AI.Tools.AiToolHandlerAdapter(
            sp.GetRequiredService<ClinicManagement.Infrastructure.AI.Tools.RoleConfirmedActionToolHandler>(), registeredDefinition));
}
builder.Services.AddScoped<ClinicManagement.Application.AI.Tools.IAiToolRegistry, ClinicManagement.Infrastructure.AI.Tools.AiToolRegistry>();
builder.Services.AddScoped<ClinicManagement.Application.AI.Tools.IAiCapabilityResolver, ClinicManagement.Infrastructure.AI.Tools.AiCapabilityResolver>();
builder.Services.AddScoped<ClinicManagement.Application.AI.Tools.IAiToolExecutor, ClinicManagement.Infrastructure.AI.Tools.AiToolExecutor>();
builder.Services.AddScoped<ClinicManagement.Application.AI.Tools.IAiPendingActionCancellationService, ClinicManagement.Infrastructure.AI.Tools.AiPendingActionCancellationService>();
builder.Services.AddScoped<ClinicManagement.Application.HealthPackages.Interfaces.IHealthPackageService, ClinicManagement.Infrastructure.HealthPackages.HealthPackageService>();
builder.Services.AddScoped<ClinicManagement.Application.HealthPackages.Interfaces.IHealthPackageRegistrationService, ClinicManagement.Infrastructure.HealthPackages.HealthPackageRegistrationService>();
builder.Services.AddScoped<ClinicManagement.Application.Locations.Interfaces.ILocationService, ClinicManagement.Infrastructure.Locations.LocationService>();
builder.Services.AddScoped<ClinicManagement.Application.Medicines.Interfaces.IMedicineService, ClinicManagement.Infrastructure.Medicines.MedicineService>();
builder.Services.AddScoped<ClinicManagement.Application.Prescriptions.Interfaces.IPrescriptionSafetyService, ClinicManagement.Infrastructure.Prescriptions.PrescriptionSafetyService>();
builder.Services.AddScoped<ClinicManagement.Application.Pharmacy.Interfaces.IPharmacyService, ClinicManagement.Infrastructure.Pharmacy.PharmacyService>();
builder.Services.AddScoped<ClinicManagement.Infrastructure.Pharmacy.MedicineBatchService>();
builder.Services.AddScoped<ClinicManagement.Application.Pharmacy.Interfaces.IPrescriptionPaymentEligibilityService, ClinicManagement.Infrastructure.Pharmacy.PrescriptionPaymentEligibilityService>();
builder.Services.AddScoped<ClinicManagement.Application.Notifications.Interfaces.INotificationService, ClinicManagement.Infrastructure.Notifications.NotificationService>();
builder.Services.AddScoped<ClinicManagement.Application.Notifications.Interfaces.IWorkReminderService, ClinicManagement.Infrastructure.Notifications.WorkReminderService>();
builder.Services.AddScoped<ClinicManagement.Application.Billing.Interfaces.IBillingService, ClinicManagement.Infrastructure.Billing.BillingService>();
builder.Services.Configure<ClinicManagement.Application.Diagnostics.DiagnosticTatOptions>(builder.Configuration.GetSection(ClinicManagement.Application.Diagnostics.DiagnosticTatOptions.SectionName));
builder.Services.AddScoped<ClinicManagement.Application.Diagnostics.Interfaces.IDiagnosticWorkflowService, ClinicManagement.Infrastructure.Diagnostics.DiagnosticWorkflowService>();
builder.Services.AddScoped<ClinicManagement.Application.Organization.Interfaces.IOrganizationService, ClinicManagement.Infrastructure.Organization.OrganizationService>();
builder.Services.AddScoped<ClinicManagement.Application.Mpi.Interfaces.IMpiPatientService, ClinicManagement.Infrastructure.Mpi.MpiPatientService>();
builder.Services.AddScoped<ClinicManagement.Application.Mpi.Interfaces.IMrnGenerator, ClinicManagement.Infrastructure.Mpi.MrnGenerator>();
builder.Services.AddScoped<ClinicManagement.Application.Common.Interfaces.IFacilityAuthorizationService, ClinicManagement.Infrastructure.Common.FacilityAuthorizationService>();
builder.Services.AddScoped<ClinicManagement.Application.Visits.Interfaces.IPatientVisitService, ClinicManagement.Infrastructure.Visits.PatientVisitService>();
var demoSeedEnabled = builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("DemoSeed:Enabled");
var slotCoverageOnly = builder.Environment.IsDevelopment() && !demoSeedEnabled &&
    builder.Configuration.GetValue<bool>("DemoSeed:SlotCoverageOnly");
builder.Services.AddOptions<ClinicManagement.Application.Common.Expiry.ExpiryRulesOptions>()
    .Bind(builder.Configuration.GetSection("ExpiryRules")).ValidateDataAnnotations().ValidateOnStart();
foreach (var ruleType in ClinicManagement.Infrastructure.Expiry.ExpiryWorker.RuleTypes)
    builder.Services.AddScoped(ruleType);
builder.Services.AddSingleton<ClinicManagement.Infrastructure.Expiry.ExpiryWorker>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<ClinicManagement.Infrastructure.Expiry.ExpiryWorker>());
builder.Services.AddHostedService<ClinicManagement.Infrastructure.AI.AiSessionCleanupWorker>();
builder.Services.AddHostedService<ClinicManagement.Infrastructure.AI.AiSafetyGuardWarmup>();
builder.Services.Configure<DemoTopUpOptions>(builder.Configuration.GetSection("DemoSeed"));
if (demoSeedEnabled)
{
    builder.Services.AddSingleton<DevelopmentDemoTopUpWorker>();
    builder.Services.AddHostedService(sp => sp.GetRequiredService<DevelopmentDemoTopUpWorker>());
}
if (slotCoverageOnly)
{
    builder.Services.AddSingleton<DevelopmentSlotCoverageWorker>();
    builder.Services.AddHostedService(sp => sp.GetRequiredService<DevelopmentSlotCoverageWorker>());
}

builder.Services.AddSingleton(new ClinicManagement.Api.Controllers.AppointmentLookupAttempts(TimeProvider.System));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;
    options.OnRejected = async (context, token) =>
    {
        var retryAfterSeconds = context.Lease.TryGetMetadata(System.Threading.RateLimiting.MetadataName.RetryAfter, out var retryAfter)
            ? Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds))
            : 60;
        context.HttpContext.Response.StatusCode = 429;
        context.HttpContext.Response.Headers.RetryAfter = retryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        await context.HttpContext.Response.WriteAsJsonAsync(new
        {
            success = false,
            errorCode = "TOO_MANY_REQUESTS",
            message = $"Bạn đã gửi quá nhiều yêu cầu. Vui lòng thử lại sau {retryAfterSeconds} giây.",
            retryAfterSeconds,
            data = (object?)null
        }, token);
    };

    options.AddPolicy("AuthPolicy", httpContext =>
        System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ =>
                new System.Threading.RateLimiting.FixedWindowRateLimiterOptions
                {
                    PermitLimit = builder.Environment.IsEnvironment("Testing")
                        ? Math.Max(1, builder.Configuration.GetValue<int?>("AuthRateLimiting:TestingPermitLimit") ?? 10000)
                        : 10,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    QueueProcessingOrder = System.Threading.RateLimiting.QueueProcessingOrder.OldestFirst
                }));

    options.AddPolicy("AppointmentLookupPolicy", httpContext =>
        System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ =>
                new System.Threading.RateLimiting.FixedWindowRateLimiterOptions
                {
                    PermitLimit = builder.Environment.IsEnvironment("Testing")
                        ? Math.Max(1, builder.Configuration.GetValue<int?>("AppointmentLookupRateLimiting:TestingPermitLimit") ?? 10000)
                        : 10,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    QueueProcessingOrder = System.Threading.RateLimiting.QueueProcessingOrder.OldestFirst
                }));

    options.AddPolicy("AiChatPolicy", httpContext =>
    {
        var partitionKey = AiRateLimitPartitioning.GetPartitionKey(httpContext);
        return System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ =>
            new System.Threading.RateLimiting.FixedWindowRateLimiterOptions
            {
                PermitLimit = builder.Environment.IsEnvironment("Testing") ? aiTestingPermitLimit : aiChatPermitLimit,
                Window = aiRateLimitWindow,
                QueueProcessingOrder = System.Threading.RateLimiting.QueueProcessingOrder.OldestFirst,
                QueueLimit = 0
            });
    });

    options.AddPolicy("ai_endpoint", httpContext =>
    {
        var partitionKey = AiRateLimitPartitioning.GetPartitionKey(httpContext);
        return System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ =>
            new System.Threading.RateLimiting.FixedWindowRateLimiterOptions
            {
                PermitLimit = builder.Environment.IsEnvironment("Testing") ? aiTestingPermitLimit : aiEndpointPermitLimit,
                Window = aiRateLimitWindow,
                QueueProcessingOrder = System.Threading.RateLimiting.QueueProcessingOrder.OldestFirst,
                QueueLimit = 0
            });
    });
});

builder.Services.AddScoped<ClinicManagement.Infrastructure.Medicines.MedicineCatalogService>();
builder.Services.AddSingleton<MedicineImageStorage>();
builder.Services.AddSingleton<ClinicManagement.Application.Diagnostics.Interfaces.IDiagnosticAttachmentStorage, DiagnosticAttachmentStorage>();
builder.Services.AddControllers().ConfigureApiBehaviorOptions(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var errors = context.ModelState
            .Where(entry => entry.Value?.Errors.Count > 0)
            .ToDictionary(entry => entry.Key, entry => entry.Value!.Errors
                .Select(error => string.IsNullOrWhiteSpace(error.ErrorMessage) ? "Giá trị không hợp lệ." : error.ErrorMessage)
                .ToArray());
        return new BadRequestObjectResult(new ApiErrorResponse
        {
            Success = false,
            ErrorCode = "VALIDATION_ERROR",
            Message = errors.Values.SelectMany(messages => messages).FirstOrDefault() ?? "Dữ liệu không hợp lệ.",
            Errors = errors
        });
    };
});
builder.Services.AddOpenApi();
builder.Services.AddCors();

var app = builder.Build();
if (resetDemo)
{
    await DemoResetCommand.RunAsync(app, connectionString);
    return;
}
if (createSurveyDb)
{
    try { await SurveyDatabaseCommand.RunAsync(app, connectionString); }
    catch (InvalidOperationException error)
    {
        Console.Error.WriteLine(error.Message);
        Environment.ExitCode = 1;
    }
    return;
}
// Validate configuration before database work or accepting any requests.
JwtConfiguration.Read(app.Configuration, app.Environment);
// Eager singleton validation: a missing/mismatched artifact disables only the model.
app.Services.GetRequiredService<ClinicManagement.Infrastructure.AI.RoleIntentModel>();
ClinicManagement.Infrastructure.AI.AiProviderStartupLog.LogPatientModel(app.Logger,
    app.Services.GetRequiredService<ClinicManagement.Application.AI.IAiProviderConfigurationInspector>().GetSnapshot());

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (db.Database.IsRelational() && db.Database.ProviderName != "Microsoft.EntityFrameworkCore.Sqlite")
    {
        await db.Database.MigrateAsync();
    }

    if (!slotCoverageOnly)
        await RoleSeeder.SeedRolesAsync(scope.ServiceProvider);

    if (demoSeedEnabled)
    {
        await ClinicManagement.Infrastructure.Persistence.DevelopmentDataSeeder.SeedAsync(scope.ServiceProvider);
        await MedicineImageSeeder.SeedAsync(db,
            scope.ServiceProvider.GetRequiredService<MedicineImageStorage>(),
            scope.ServiceProvider.GetRequiredService<IWebHostEnvironment>(),
            scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(MedicineImageSeeder)),
            app.Lifetime.ApplicationStopping);
        await app.Services.GetRequiredService<DevelopmentDemoTopUpWorker>().RunOnceAsync(app.Lifetime.ApplicationStopping);
        await DevelopmentSpecialtyCoverageSeed.EnsureAsync(db,
            scope.ServiceProvider.GetRequiredService<IDateTimeProvider>(), app.Lifetime.ApplicationStopping,
            app.Logger);
        await ClinicManagement.Infrastructure.Persistence.DevelopmentDemoBirthdaySeed.EnsureAsync(db, app.Lifetime.ApplicationStopping);
    }
    if (slotCoverageOnly)
        await app.Services.GetRequiredService<DevelopmentSlotCoverageWorker>().RunOnceAsync(app.Lifetime.ApplicationStopping);
}

app.UseMiddleware<ExceptionMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
var medicineImages = app.Services.GetRequiredService<MedicineImageStorage>();
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(medicineImages.DirectoryPath),
    RequestPath = "/media/medicines",
    ContentTypeProvider = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider(
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        { [".jpg"] = "image/jpeg", [".png"] = "image/png", [".webp"] = "image/webp" }),
    OnPrepareResponse = context => context.Context.Response.Headers["X-Content-Type-Options"] = "nosniff"
});
app.UseRouting();
app.UseCors(corsBuilder => 
{
    if (app.Environment.IsDevelopment())
    {
        corsBuilder.SetIsOriginAllowed(origin => 
        {
            var uri = new Uri(origin);
            return uri.Host == "localhost" || uri.Host == "127.0.0.1";
        })
        .AllowAnyMethod()
        .AllowAnyHeader()
        .AllowCredentials();
    }
    else
    {
        var allowedOrigins = builder.Configuration.GetSection("AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
        corsBuilder.WithOrigins(allowedOrigins)
            .AllowAnyMethod()
            .AllowAnyHeader()
            .AllowCredentials();
    }
});

app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapControllers();

app.Run();

public partial class Program { }
