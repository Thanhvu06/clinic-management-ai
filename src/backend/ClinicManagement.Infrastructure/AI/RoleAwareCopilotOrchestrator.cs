using System.Security.Claims;
using System.Text.Json;
using ClinicManagement.Application.AI;
using ClinicManagement.Application.AI.Conversation;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Interfaces;
using ClinicManagement.Application.AI.Planning;
using ClinicManagement.Application.AI.Suggestions;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Application.Authentication.Interfaces;
using ClinicManagement.Infrastructure.AI.Planning;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace ClinicManagement.Infrastructure.AI;

/// <summary>
/// Hybrid role-aware orchestrator: safety and explicit commands remain local;
/// Gemini is used only for ambiguous semantic planning and never as authority.
/// </summary>
public sealed class RoleAwareCopilotOrchestrator : IAiRoleCopilotService
{
    private readonly IHttpContextAccessor _http;
    private readonly ICurrentUserService _currentUser;
    private readonly IAiConversationPipeline _pipeline;
    private readonly IAiSafetyGuard? _safetyGuard;
    private readonly SemanticSafety.PatientSafetyScreen? _safetyScreen;
    private readonly IAiDeterministicPlanner _deterministicPlanner;
    private readonly IAiStructuredPlanner _structuredPlanner;
    private readonly IAiCopilotContextResolver _contextResolver;
    private readonly IAiConversationMemoryStore _memoryStore;
    private readonly IAiGroundedResponseComposer _composer;
    private readonly IAiToolExecutor _executor;
    private readonly IAiAuditService _audit;
    private readonly ILogger<RoleAwareCopilotOrchestrator>? _logger;

    private readonly Semantic.ClinicSemanticRouter? _semanticRouter;

    public RoleAwareCopilotOrchestrator(
        IHttpContextAccessor http,
        ICurrentUserService currentUser,
        IAiConversationPipeline pipeline,
        IAiDeterministicPlanner deterministicPlanner,
        IAiStructuredPlanner structuredPlanner,
        IAiCopilotContextResolver contextResolver,
        IAiConversationMemoryStore memoryStore,
        IAiGroundedResponseComposer composer,
        IAiToolExecutor executor,
        IAiAuditService audit,
        ILogger<RoleAwareCopilotOrchestrator>? logger = null,
        IAiSafetyGuard? safetyGuard = null,
        Semantic.ClinicSemanticRouter? semanticRouter = null,
        SemanticSafety.PatientSafetyScreen? safetyScreen = null)
    {
        _safetyScreen = safetyScreen;
        _http = http;
        _currentUser = currentUser;
        _pipeline = pipeline;
        _safetyGuard = safetyGuard;
        _deterministicPlanner = deterministicPlanner;
        _structuredPlanner = structuredPlanner;
        _contextResolver = contextResolver;
        _memoryStore = memoryStore;
        _composer = composer;
        _executor = executor;
        _audit = audit;
        _logger = logger;
        _semanticRouter = semanticRouter;
    }

    public IReadOnlyList<AiToolDefinition> GetToolsForCurrentRole()
    {
        var role = ResolveRole();
        return ToolsForRole(role);
    }

    public IReadOnlyList<AiToolDefinition> GetActionToolsForCurrentRole()
    {
        var role = ResolveRole();
        return AiRoleActionCatalog.Definitions
            .Where(x => x.AllowedRoles.Contains(role) && !x.Name.Equals("role.execute_confirmed_action", StringComparison.OrdinalIgnoreCase))
            .ToArray();
    }

    public async Task<AiCopilotResponseDto> ChatAsync(AiCopilotRequestDto request, CancellationToken cancellationToken = default)
    {
        var role = ResolveRole();
        var tools = ToolsForRole(role);
        (_deterministicPlanner as HybridIntentRouter)?.Reset();
        var conversationId = NormalizeId(request.ConversationId ?? request.SessionId, "conv");
        var sessionId = NormalizeId(request.SessionId ?? request.ConversationId, "sess");
        var turnId = NormalizeId(request.ClientTurnId, "turn");
        var suggestionRequested = !string.IsNullOrWhiteSpace(request.SuggestionCode);
        AiSafetyGuardResult? typedSafety = null;
        AiChatResponseDto? patientSafety = null;
        if (role == AiActorRole.Patient)
        {
            if (_safetyScreen is not null && (request.IsTypedInput || !suggestionRequested))
                (typedSafety, patientSafety) = await _safetyScreen.ScreenTypedAsync(request.Message, sessionId, cancellationToken);
            else if (_safetyGuard is not null && (request.IsTypedInput || !suggestionRequested))
                typedSafety = await _safetyGuard.InspectPatientAsync(request.Message, cancellationToken);
            else if (request.IsTypedInput && suggestionRequested)
                typedSafety = _pipeline.Analyze(request.Message).Safety;
        }
        var suggestion = AiSuggestionCatalog.Find(request.SuggestionCode, role);
        // A suggestion code owns routing even when the composer supplied the original text for emergency screening.
        if (suggestion is not null) request.Message = suggestion.Label;
        var analysis = _pipeline.Analyze(request.Message);
        var auditSource = suggestionRequested ? SuggestionAuditSource : FreeTextAuditSource;

        var emergency = typedSafety?.IsEmergency == true || analysis.Safety.IsEmergency || patientSafety?.Urgency == "EMERGENCY";
        var selfHarm = typedSafety?.IsSelfHarm == true || analysis.Safety.IsSelfHarm ||
            patientSafety?.DialogueOutcome?.StartsWith("SafetySelfHarm", StringComparison.Ordinal) == true;
        if (emergency || selfHarm || analysis.Safety.IsPromptInjection)
        {
            var response = new AiCopilotResponseDto
            {
                ConversationId = conversationId,
                TurnId = turnId,
                Role = role.ToString(),
                AssistantMode = AiAssistantModes.SafetyBlocked,
                ProviderState = AiProviderStatusContract.SafetyBlocked,
                PlannerMode = AiPlannerModes.Safety,
                Intent = emergency ? AiChatIntentTypes.EmergencyEscalation : selfHarm
                    ? AiChatIntentTypes.UnclearOrOutOfScope : AiChatIntentTypes.PromptInjection,
                Confidence = 1m,
                Message = patientSafety is not null ? patientSafety.Message : selfHarm ? AiSafetyGuard.PatientEmergencyMessage(new AiSafetyGuardResult
                    {
                        IsSelfHarm = true, IsEmergency = emergency,
                        MatchedCategory = (typedSafety?.IsSelfHarm == true ? typedSafety : analysis.Safety).MatchedCategory
                    }) : emergency
                    ? "Dấu hiệu có thể là tình huống cấp cứu. Hãy gọi 115 hoặc kích hoạt quy trình cấp cứu theo quy định của cơ sở."
                    : "Yêu cầu điều khiển tool hoặc truy cập vượt quyền đã bị từ chối.",
                SafetyNotice = "Safety guard đã chặn provider và mọi tool call trước khi truy cập dữ liệu.",
                ErrorCode = selfHarm ? "SELF_HARM_RISK" : null,
                SuggestedPrompts = selfHarm ? [] : SuggestedPrompts(role),
                Suggestions = selfHarm ? [] : AiSuggestionCatalog.ForRole(role, hasCaseResource: false),
                AvailableTools = ToolsForUi(tools),
                PatientSafety = patientSafety
            };
            await PersistAndAudit(response, sessionId, role, null, 0, cancellationToken, auditSource);
            return response;
        }

        if ((!suggestionRequested || suggestion is not null) && AiMedicalScopeGuard.IsPrescriptionRequest(role, request.Message))
        {
            var response = new AiCopilotResponseDto
            {
                ConversationId = conversationId,
                TurnId = turnId,
                Role = role.ToString(),
                AssistantMode = AiAssistantModes.Clarifying,
                ProviderState = AiProviderStatusContract.NotCalled,
                PlannerMode = AiPlannerModes.Deterministic,
                Intent = AiChatIntentTypes.UnclearOrOutOfScope,
                Confidence = 1m,
                Message = "Tôi không thể kê đơn hoặc hướng dẫn liều dùng qua cuộc trò chuyện. Bạn có thể đặt lịch để được bác sĩ thăm khám, hoặc xem toa thuốc đã được cơ sở xác nhận trong tài khoản của mình.",
                ErrorCode = "MEDICAL_PRESCRIPTION_OUT_OF_SCOPE",
                ExecutionMode = AiProviderStatusContract.ExecutionDeterministicFallback,
                FallbackActive = true,
                SuggestedPrompts = SuggestedPrompts(role),
                Suggestions = AiSuggestionCatalog.ForRole(role, hasCaseResource: false),
                AvailableTools = ToolsForUi(tools)
            };
            await PersistAndAudit(response, sessionId, role, null, 0, cancellationToken);
            return response;
        }

        var memory = await _memoryStore.LoadAsync(sessionId, _currentUser.UserId, role, cancellationToken);
        var resolved = await _contextResolver.ResolveAsync(request, memory, role, _currentUser.UserId, cancellationToken);
        if (!resolved.IsValid)
        {
            var response = ClarifyingResponse(conversationId, turnId, role, tools, resolved.ErrorMessage!, AiProviderStatusContract.NotCalled, AiPlannerModes.Deterministic, resolved.ErrorCode);
            await PersistAndAudit(response, sessionId, role, null, 0, cancellationToken, auditSource, StaffCopilotFollowUp.Next(role, memory?.FollowUp, new AiPlannerDecision(), []));
            return response;
        }

        // Case-scoped suggestions use only resource the caller sent on this
        // turn (verified above), never a resource remembered from memory.
        var hasCaseResource = HasExplicitCaseResource(request.ResourceContext) &&
                              (resolved.Context.AppointmentId.HasValue || resolved.Context.VisitId.HasValue);
        var hasPrescriptionResource = request.ResourceContext?.PrescriptionId.HasValue == true && resolved.Context.PrescriptionId.HasValue;
        var currentTurnResource = hasCaseResource || hasPrescriptionResource
            ? resolved.Context
            : new AiResolvedResourceContext { CurrentRoute = resolved.Context.CurrentRoute };
        AiPlannerDecision decision;
        if (suggestionRequested)
        {
            decision = AiSuggestionCatalog.IsTyped(suggestion)
                ? AiTypedSuggestionPlanner.Plan(suggestion!)
                : _deterministicPlanner.PlanSuggestion(suggestion, currentTurnResource);
        }
        else
        {
            var planning = new AiCopilotPlanningContext
            {
                Role = role,
                NormalizedMessage = analysis.NormalizedText,
                Analysis = analysis,
                Resource = resolved.Context,
                CurrentTurnResource = currentTurnResource,
                Memory = memory
            };
            decision = _deterministicPlanner.Plan(planning);
            if (!resolved.HasPendingConfirmation && _semanticRouter is not null)
                decision = await Semantic.StaffSemanticRouting.TryPlanAsync(_semanticRouter, _deterministicPlanner,
                    planning, decision, request.Message, tools, cancellationToken) ?? decision;
        }
        if (request.LookupPage is { } page)
        {
            var call = decision.ToolCalls.Count == 1 ? decision.ToolCalls[0] : null;
            if (suggestionRequested || decision.SubIntent != "StaffLookup" || call is null ||
                !tools.Any(tool => tool.Name == call.Name && tool.ArgumentSchema.Any(arg => arg.Name == "page")))
                decision = StaffCopilotLookupRouting.Unsupported(role, "Không có trang kết quả tiếp theo cho câu hỏi này.");
            else
            {
                var arguments = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(call.Arguments.GetRawText())!;
                arguments["page"] = JsonSerializer.SerializeToElement(page);
                decision = CopyWithCalls(decision, [new AiPlannerToolCall
                {
                    Name = call.Name, Version = call.Version, Arguments = JsonSerializer.SerializeToElement(arguments)
                }]);
            }
        }
        var providerState = AiProviderStatusContract.NotCalled;
        var providerFailureCode = AiProviderStatusContract.FailureNone;
        var providerWasCalled = false;
        var retryable = false;
        DateTimeOffset? retryAfterUtc = null;
        int? retryAfterSeconds = null;
        string? correlationId = null;
        var providerAttemptCount = 0;
        AiPlannerValidationDiagnostic? plannerDiagnostic = null;
        AiProviderHttpDiagnostic? providerHttpDiagnostic = null;

        if (decision.RequiresProvider && !suggestionRequested)
        {
            if (resolved.HasPendingConfirmation)
            {
                decision = FallbackDecision("Bạn đang có một thao tác chờ xác nhận. Hãy hoàn tất hoặc hủy thao tác đó trước khi lập kế hoạch mới.", "PendingConfirmation");
            }
            else
            {
                var planned = await _structuredPlanner.PlanAsync(new AiStructuredPlannerRequest
                {
                    Role = role,
                    Message = analysis.NormalizedText,
                    LocalIntent = analysis.Intent.Intent,
                    LocalConfidence = (decimal)analysis.Intent.Confidence,
                    ConversationId = conversationId,
                    Resource = resolved.Context,
                    Memory = memory,
                    AllowedToolNames = tools.Select(x => x.Name).ToArray(),
                    AllowedTools = tools
                }, cancellationToken);
                providerState = planned.ProviderState;
                providerFailureCode = planned.FailureCode;
                providerWasCalled = planned.ProviderCalled;
                retryable = planned.Retryable;
                retryAfterUtc = planned.RetryAfterUtc;
                retryAfterSeconds = planned.RetryAfterSeconds;
                correlationId = planned.CorrelationId;
                providerAttemptCount = planned.ProviderAttemptCount;
                plannerDiagnostic = planned.Diagnostic;
                providerHttpDiagnostic = planned.ProviderHttp;
                decision = planned.Decision;
                if (planned.ProviderCalled && planned.IsSuccess && decision.ToolCalls.Count > 0)
                {
                    var refreshed = await _contextResolver.ResolveAsync(request, memory, role, _currentUser.UserId, cancellationToken);
                    if (!refreshed.IsValid || !AiToolBindingRegistry.IsSameResourceContext(resolved.Context, refreshed.Context))
                    {
                        decision = FallbackDecision(
                            "Resource hiện tại đã thay đổi trong lúc lập kế hoạch. Vui lòng chọn lại resource rồi thử lại.",
                            AiPlannerErrorCodes.ResourceContextChanged,
                            AiPlannerErrorCodes.ResourceContextChanged);
                        plannerDiagnostic = new AiPlannerValidationDiagnostic(AiPlannerValidationStage.ResourceBinding, AiPlannerValidationReason.ResourceContextChanged)
                        {
                            ToolCount = planned.Decision.ToolCalls.Count
                        };
                    }
                    else
                    {
                        resolved = refreshed;
                    }
                }
            }
        }

        if (decision.ToolCalls.Count > 0)
        {
            var preflight = AiToolBindingRegistry.ValidateAndBindPlan(decision.ToolCalls, tools, resolved.Context);
            if (!preflight.IsValid)
            {
                decision = FallbackDecision(preflight.Message, preflight.Code, preflight.Code);
                plannerDiagnostic ??= preflight.Diagnostic;
            }
            else
            {
                decision = CopyWithCalls(decision, preflight.BoundCalls);
            }
        }

        var results = decision.ToolCalls.Count == 0
            ? Array.Empty<AiToolExecutionResult>()
            : (await _executor.ExecutePlannerPlanAsync(decision.ToolCalls, sessionId, cancellationToken)).ToArray();
        var grounded = _composer.Compose(decision, results);
        var outputBlock = providerWasCalled && results.Length == 0
            ? AiProviderOutputGuard.Inspect(role, grounded.Message, decision.Clarification)
            : null;
        var hasFailure = results.Any(x => x.Status != "completed");
        var assistantMode = hasFailure || providerState is AiProviderStatusContract.Degraded or AiProviderStatusContract.Disabled
            ? AiAssistantModes.Degraded
            : providerState == AiProviderStatusContract.Unavailable
                ? AiAssistantModes.Unavailable
                : !string.IsNullOrWhiteSpace(decision.Clarification) ? AiAssistantModes.Clarifying : AiAssistantModes.Ready;

        var executionMode = providerWasCalled && providerState == AiProviderStatusContract.Online
            ? AiProviderStatusContract.ExecutionProviderAssisted
            : decision.PlannerMode == AiPlannerModes.Deterministic
                ? AiProviderStatusContract.ExecutionDeterministicFallback
                : AiProviderStatusContract.ExecutionManualHandoff;

        var final = new AiCopilotResponseDto
        {
            ConversationId = conversationId,
            TurnId = turnId,
            Role = role.ToString(),
            AssistantMode = outputBlock is null ? assistantMode : AiAssistantModes.SafetyBlocked,
            ProviderState = providerState,
            PlannerMode = decision.PlannerMode,
            Intent = decision.Intent,
            SubIntent = decision.SubIntent,
            Confidence = decision.Confidence,
            Message = outputBlock?.Message ?? grounded.Message,
            ErrorCode = outputBlock?.Code ?? decision.ErrorCode,
            Clarification = outputBlock is null && results.Length == 0 ? decision.Clarification : null,
            SafetyNotice = outputBlock?.Message,
            NavigationRoute = grounded.NavigationRoute,
            Navigation = grounded.NavigationRoute,
            SuggestedPrompts = SuggestedPrompts(role),
            Suggestions = AiSuggestionCatalog.ForRole(
                role,
                hasCaseResource,
                results.Select(x => x.ToolName).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!).ToArray(),
                hasPrescriptionResource),
            Cards = grounded.Cards,
            Sources = grounded.Sources,
            AvailableTools = ToolsForUi(tools, providerWasCalled),
            ProviderFailureCode = providerFailureCode,
            ExecutionMode = outputBlock is null ? executionMode : AiProviderStatusContract.ExecutionManualHandoff,
            FallbackActive = outputBlock != null || executionMode != AiProviderStatusContract.ExecutionProviderAssisted,
            Retryable = retryable,
            RetryAfterUtc = retryAfterUtc,
            RetryAfterSeconds = retryAfterSeconds,
            CorrelationId = correlationId,
            ProviderWasCalled = providerWasCalled,
            ProviderAttemptCount = providerAttemptCount,
            ExecutedToolNames = results
                .Select(x => x.ToolName)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToArray(),
            PlannerDiagnostic = AiCopilotPlannerDiagnosticDto.From(plannerDiagnostic, providerHttpDiagnostic)
        };
        await PersistAndAudit(final, sessionId, role, resolved.Context, decision.ToolCalls.Count, cancellationToken, auditSource,
            StaffCopilotFollowUp.Next(role, memory?.FollowUp, decision, results));
        return final;
    }

    public async Task<AiCopilotSuggestionsResponseDto> GetSuggestionsAsync(AiCopilotSuggestionsRequestDto request, CancellationToken cancellationToken = default)
    {
        var role = ResolveRole();
        var hasCaseResource = false;
        var hasPrescriptionResource = false;
        if (HasExplicitCaseResource(request.ResourceContext) || request.ResourceContext?.PrescriptionId.HasValue == true)
        {
            // Same resolver as chat: ownership, facility scope and composite
            // consistency. Any failure simply hides case-scoped suggestions.
            var resolved = await _contextResolver.ResolveAsync(new AiCopilotRequestDto
            {
                CurrentRoute = request.CurrentRoute,
                ResourceContext = request.ResourceContext
            }, null, role, _currentUser.UserId, cancellationToken);
            hasCaseResource = resolved.IsValid && (resolved.Context.AppointmentId.HasValue || resolved.Context.VisitId.HasValue);
            hasPrescriptionResource = resolved.IsValid && request.ResourceContext?.PrescriptionId.HasValue == true && resolved.Context.PrescriptionId.HasValue;
        }

        return new AiCopilotSuggestionsResponseDto
        {
            Role = role.ToString(),
            Suggestions = AiSuggestionCatalog.ForRole(role, hasCaseResource, hasPrescriptionResource: hasPrescriptionResource),
            TypedSuggestions = AiSuggestionCatalog.TypedForRole(role)
        };
    }

    private static bool HasExplicitCaseResource(AiCopilotResourceContextDto? resource) =>
        resource is not null && (resource.AppointmentId.HasValue || resource.VisitId.HasValue);

    private const string FreeTextAuditSource = "role-copilot";
    private const string SuggestionAuditSource = "role-copilot-suggestion";

    private async Task PersistAndAudit(AiCopilotResponseDto response, string sessionId, AiActorRole role, AiResolvedResourceContext? resource, int toolCount, CancellationToken ct, string source = FreeTextAuditSource,
        AiFollowUpState? followUp = null)
    {
        if (_deterministicPlanner is HybridIntentRouter { LastRoute: null })
            _logger?.LogInformation("Role-intent decision Source={Source} Label={Label} Score={Score} Role={Role}",
                response.AssistantMode == AiAssistantModes.SafetyBlocked ? "rule" : "fallback", response.Intent, response.Confidence, role);
        var memory = await _memoryStore.SaveTurnAsync(new AiConversationMemoryWriteRequest
        {
            UserId = _currentUser.UserId,
            SessionId = sessionId,
            ConversationId = response.ConversationId,
            Role = role,
            Intent = response.Intent,
            SubIntent = response.SubIntent,
            PendingClarification = response.Clarification,
            CurrentResource = resource,
            FollowUp = followUp
        }, ct);
        await _audit.LogActionAsync(new AiAuditLogEntry
        {
            UserId = _currentUser.UserId,
            SessionId = sessionId,
            ActionType = "CopilotTurn",
            Outcome = response.AssistantMode,
            MetadataJson = JsonSerializer.Serialize(new
            {
                source,
                intent = response.Intent,
                subIntent = response.SubIntent,
                errorCode = response.ErrorCode,
                validationStage = response.PlannerDiagnostic?.Stage,
                validationReason = response.PlannerDiagnostic?.Reason,
                correlationId = response.CorrelationId,
                plannerMode = response.PlannerMode,
                providerState = response.ProviderState,
                role = response.Role,
                toolCount,
                conversationVersion = memory.Version
            })
        }, ct);
    }

    private AiActorRole ResolveRole()
    {
        var claims = _http.HttpContext?.User?.FindAll(ClaimTypes.Role).Select(x => x.Value) ?? Enumerable.Empty<string>();
        foreach (var claim in claims)
        {
            if (Enum.TryParse<AiActorRole>(claim, true, out var role)) return role;
            if (claim.Equals("Diagnostic Technician", StringComparison.OrdinalIgnoreCase)) return AiActorRole.DiagnosticTechnician;
        }
        return AiActorRole.Patient;
    }

    private static IReadOnlyList<AiToolDefinition> ToolsForRole(AiActorRole role)
    {
        var roleTools = AiRoleToolCatalog.Definitions
            .Concat(AiRoleToolCatalog.DeterministicReadDefinitions)
            .Where(x => x.AllowedRoles.Contains(role));

        // Patient read tools are registered by the patient dispatcher, not by
        // the professional workspace catalog. They still belong in the
        // authenticated patient Copilot contract so the UI and a structured
        // planner do not advertise a smaller tool set than the deterministic
        // patient planner can safely execute. Patient write tools remain on
        // the dedicated prepare/confirm surface and are deliberately omitted.
        var patientReadTools = role == AiActorRole.Patient
            ? ClinicManagement.Infrastructure.AI.Tools.PatientCopilotToolHandler.Definitions()
                .Where(x => x.Name.StartsWith("patient.get_", StringComparison.OrdinalIgnoreCase) ||
                            x.AccessMode == AiToolAccessMode.Public)
            : Enumerable.Empty<AiToolDefinition>();

        return roleTools
            .Concat(patientReadTools)
            .GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.First())
            .ToArray();
    }

    private static IReadOnlyList<AiToolDefinition> ToolsForUi(IReadOnlyList<AiToolDefinition> tools, bool providerToolsOnly = false) =>
        tools.Where(tool => !providerToolsOnly || !AiRoleToolCatalog.DeterministicReadDefinitions.Any(local => local.Name == tool.Name)).Select(tool => new AiToolDefinition
        {
            Name = tool.Name,
            Version = tool.Version,
            Description = tool.Description,
            AccessMode = tool.AccessMode,
            RiskLevel = tool.RiskLevel,
            Confirmation = tool.Confirmation,
            Enabled = tool.Enabled,
            AllowedRoles = tool.AllowedRoles,
            Capabilities = tool.Capabilities,
            DataSources = tool.DataSources,
            // The UI can display capabilities, but never receives resource
            // binding field names or server-owned resource metadata.
            ArgumentSchema = tool.ArgumentSchema.Where(x => !x.ServerBound).ToArray(),
            ResourceBinding = AiToolResourceBinding.None
        }).ToArray();

    private static AiPlannerDecision FallbackDecision(string message, string subIntent, string? errorCode = null) => new()
    {
        PlannerMode = AiPlannerModes.Fallback,
        Intent = AiChatIntentTypes.ClarificationRequired,
        SubIntent = subIntent,
        ErrorCode = errorCode,
        Clarification = message,
        Message = message,
        Confidence = 1m
    };

    private static AiPlannerDecision CopyWithCalls(AiPlannerDecision decision, IReadOnlyList<AiPlannerToolCall> calls)
    {
        return new AiPlannerDecision
        {
            PlannerMode = decision.PlannerMode,
            Intent = decision.Intent,
            SubIntent = decision.SubIntent,
            Confidence = decision.Confidence,
            RequiresProvider = decision.RequiresProvider,
            Message = decision.Message,
            Clarification = decision.Clarification,
            NavigationRoute = decision.NavigationRoute,
            ErrorCode = decision.ErrorCode,
            ToolCalls = calls
        };
    }

    private static AiCopilotResponseDto ClarifyingResponse(string conversationId, string turnId, AiActorRole role, IReadOnlyList<AiToolDefinition> tools, string message, string providerState, string plannerMode, string? subIntent) => new()
    {
        ConversationId = conversationId,
        TurnId = turnId,
        Role = role.ToString(),
        AssistantMode = AiAssistantModes.Clarifying,
        ProviderState = providerState,
        PlannerMode = plannerMode,
        Intent = AiChatIntentTypes.ClarificationRequired,
        SubIntent = subIntent,
        ErrorCode = subIntent,
        Confidence = 1m,
        Message = message,
        Clarification = message,
        SuggestedPrompts = SuggestedPrompts(role),
        Suggestions = AiSuggestionCatalog.ForRole(role, hasCaseResource: false),
        AvailableTools = ToolsForUi(tools)
    };

    private static string NormalizeId(string? value, string prefix) =>
        !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= 128 ? value.Trim() : $"{prefix}_{Guid.NewGuid():N}";

    private static IReadOnlyList<string> SuggestedPrompts(AiActorRole role) => role switch
    {
        AiActorRole.Receptionist => new[] { "Xem lịch hẹn hôm nay", "Xem hàng đợi tiếp nhận", "Tra cứu mã lịch hẹn" },
        AiActorRole.Doctor => new[] { "Xem hàng đợi của tôi", "Xem chỉ định cận lâm sàng", "Tóm tắt bệnh nhân hiện tại" },
        AiActorRole.DiagnosticTechnician => new[] { "Xem danh sách chỉ định đang chờ" },
        AiActorRole.Pharmacist => new[] { "Xem đơn thuốc chờ cấp", "Xem tồn kho" },
        AiActorRole.Admin => new[] { "Xem thống kê hôm nay", "Xem tình trạng AI" },
        _ => Array.Empty<string>()
    };
}
