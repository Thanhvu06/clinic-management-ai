import type { AiChatResponse, ChatMessage } from "../../types/ai";

type ChatAssistantStatus = NonNullable<ChatMessage["assistantStatus"]>;

/** The model turn /ai/chat renders for a response; the wizard and quick reads reuse it for a safety reply. */
export function chatResponseTurn(data: AiChatResponse, assistantStatus?: ChatAssistantStatus): ChatMessage {
    return {
        role: "model",
        content: data.message || data.reply || "",
        urgency: data.urgency,
        safetyNotice: data.safetyNotice,
        suggestions: data.specialtySuggestions || data.suggestedSpecialties || [],
        actions: data.actions || [],
        bookingDraft: data.bookingDraft,
        missingFields: data.missingFields || [],
        assistantStatus,
        providerFailureCode: data.providerFailureCode,
        executionMode: data.executionMode,
        fallbackActive: data.fallbackActive,
        retryable: data.retryable,
        retryAfterUtc: data.retryAfterUtc,
        retryAfterSeconds: data.retryAfterSeconds,
        providerWasCalled: data.providerWasCalled,
        providerAttemptCount: data.providerAttemptCount,
        primaryIntent: data.primaryIntent,
        providerState: data.providerState ?? (data.providerStatus === 'Healthy' ? 'Online' :
            data.providerStatus === 'Unavailable' || data.providerStatus === 'Degraded' || data.providerStatus === 'FallbackToLocal' ? 'Degraded' :
            data.providerStatus === 'Disabled' ? 'Disabled' : 'NotCalled'),
        dialogueOutcome: data.dialogueOutcome,
        clarificationPrompt: data.clarificationPrompt,
        toolResults: data.toolResults
    };
}

/** An emergency or self-harm reply from the shared safety screen; any open booking wizard must close for it. */
export function isPatientSafetyReply(data?: Pick<AiChatResponse, "providerState" | "urgency" | "dialogueOutcome"> | null): boolean {
    return data?.providerState === "SafetyBlocked" &&
        (data.urgency === "EMERGENCY" || /^Safety(?:Emergency|SelfHarm)/.test(data.dialogueOutcome ?? ""));
}

// Safety replies count as the local mode for the banner, exactly as handleSendMessage counts them.
export const patientSafetyTurn = (data: AiChatResponse): ChatMessage => chatResponseTurn(data, "Degraded");
