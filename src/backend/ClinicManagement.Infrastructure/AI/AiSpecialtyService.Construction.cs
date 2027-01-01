using Microsoft.Extensions.Caching.Memory;
using ClinicManagement.Application.AI;
using ClinicManagement.Application.AI.Conversation;
using ClinicManagement.Application.AI.Interfaces;
using ClinicManagement.Application.AI.Planning;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;

namespace ClinicManagement.Infrastructure.AI;

public partial class AiSpecialtyService
{
    private readonly SemanticSafety.PatientSafetyScreen _safetyScreen;

    public AiSpecialtyService(
        AppDbContext dbContext,
        IAiSpecialtySuggestionProvider aiProvider,
        IClinicAiContextService clinicAiContextService,
        IDateTimeProvider dateTimeProvider,
        ILogger<AiSpecialtyService> logger,
        ClinicManagement.Application.Appointments.Interfaces.IAppointmentAvailabilityPolicy availabilityPolicy,
        ClinicManagement.Application.Authentication.Interfaces.ICurrentUserService currentUserService,
        IAiSessionSnapshotStore? snapshotStore = null,
        IAiAuditService? auditService = null,
        IAiBookingConfirmationStore? confirmationStore = null,
        IAiSpecialtyClassifier? classifier = null,
        IVietnameseIntentClassifier? intentClassifier = null,
        IAiSafetyGuard? safetyGuard = null,
        IAiToolExecutor? toolExecutor = null,
        IAiConversationPipeline? conversationPipeline = null,
        IAiProviderHealth? providerHealth = null,
        ClinicManagement.Application.AI.Knowledge.IClinicKnowledgeAnswerer? knowledgeAnswerer = null, Microsoft.Extensions.Options.IOptions<ClinicManagement.Application.Common.Expiry.ExpiryRulesOptions>? expiryOptions = null, Microsoft.Extensions.Options.IOptions<Microsoft.AspNetCore.Identity.IdentityOptions>? identityOptions = null,
        Semantic.ClinicSemanticRouter? semanticRouter = null,
        IAiProviderConfigurationInspector? providerConfiguration = null,
        SemanticSafety.PatientSafetyScreen? safetyScreen = null, IMemoryCache? turnCache = null)
    {
        _turnCache = turnCache;
        _dbContext = dbContext;
        _aiProvider = aiProvider;
        _clinicAiContextService = clinicAiContextService;
        _dateTimeProvider = dateTimeProvider;
        _logger = logger;
        _availabilityPolicy = availabilityPolicy;
        _currentUserService = currentUserService;
        _snapshotStore = snapshotStore ?? new Persistence.EfAiSessionSnapshotStore(dbContext, dateTimeProvider, LoggerFactory.Create(_ => { }).CreateLogger<Persistence.EfAiSessionSnapshotStore>());
        _auditService = auditService ?? new Persistence.EfAiAuditService(dbContext, dateTimeProvider, LoggerFactory.Create(_ => { }).CreateLogger<Persistence.EfAiAuditService>());
        _confirmationStore = confirmationStore ?? new Persistence.EfAiBookingConfirmationStore(dbContext, dateTimeProvider, LoggerFactory.Create(_ => { }).CreateLogger<Persistence.EfAiBookingConfirmationStore>());
        _classifier = classifier;
        _intentClassifier = intentClassifier ?? new VietnameseIntentClassifier();
        _safetyGuard = safetyGuard ?? new AiSafetyGuard();
        _toolExecutor = toolExecutor;
        _conversationPipeline = conversationPipeline;
        _providerHealth = providerHealth;
        _semanticRouter = semanticRouter;
        (_knowledgeAnswerer, _expiryOptions, _identityOptions) = (knowledgeAnswerer, expiryOptions, identityOptions);
        _providerConfiguration = providerConfiguration;
        _safetyScreen = safetyScreen ?? new SemanticSafety.PatientSafetyScreen(_safetyGuard, _auditService, dbContext, currentUserService);
    }
}
