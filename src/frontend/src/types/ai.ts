import type { AiCopilotCard } from "../api/aiCopilotApi";

export type AiActionType =
    | "ViewSpecialty"
    | "ViewDoctors"
    | "ViewAvailableSlots"
    | "StartBooking"
    | "SelectDoctor"
    | "SelectSlot"
    | "ReviewBooking"
    | "ConfirmBooking"
    | "ChangePreferredDate"
    | "ViewMyAppointments"
    | "OpenAppointmentDetail"
    | "RequestReschedule"
    | "RequestCancellation"
    | "ViewDiagnosticResults"
    | "ViewPrescriptions"
    | "ViewBills"
    | "ContactReception"
    | "ManualSpecialtySelection"
    | "CallEmergency";

export type AiActionStyle = "primary" | "secondary" | "danger";

export type AiChatIntent =
    | "Greeting"
    | "FacilityInquiry"
    | "PricingInquiry"
    | "DoctorSearch"
    | "StartBooking"
    | "SelectDoctor"
    | "SelectSlot"
    | "ProvideReason"
    | "ReviewDraft"
    | "ConfirmBooking"
    | "ModifyDraft"
    | "CancelDraft"
    | "ViewAppointments"
    | "UnclearOrOutOfScope"
    | "FindEarliestAvailableSlot";

export interface BaseAiAction {
    id: string;
    label: string;
    description?: string;
    style: AiActionStyle;
    requiresAuthentication: boolean;
    requiresConfirmation: boolean;
    draftVersion?: number;
}

export interface ViewSpecialtyAction extends BaseAiAction {
    type: "ViewSpecialty";
    payload: {
        specialtyId: number;
        specialtyCode?: string;
        specialtyName?: string;
        targetUrl?: string;
    };
}

export interface ViewDoctorsAction extends BaseAiAction {
    type: "ViewDoctors";
    payload: {
        specialtyId?: number;
        specialtyName?: string;
        targetUrl?: string;
    };
}

export interface ViewAvailableSlotsAction extends BaseAiAction {
    type: "ViewAvailableSlots";
    payload: {
        doctorId?: number;
        specialtyId?: number;
        slotDate?: string;
        targetUrl?: string;
    };
}

export interface StartBookingAction extends BaseAiAction {
    type: "StartBooking";
    payload: {
        specialtyId?: number;
        doctorId?: number;
        targetUrl?: string;
    };
}

export interface SelectDoctorAction extends BaseAiAction {
    type: "SelectDoctor";
    payload: {
        specialtyId: number;
        specialtyName?: string;
        doctorId: number;
        doctorName?: string;
        academicTitle?: string;
        slotDate?: string;
        draftVersion?: number;
    };
}

export interface SelectSlotAction extends BaseAiAction {
    type: "SelectSlot";
    payload: {
        specialtyId?: number;
        specialtyName?: string;
        doctorId?: number;
        doctorName?: string;
        slotId: number;
        slotDate: string;
        startTime: string;
        endTime: string;
        reason?: string;
        draftVersion?: number;
    };
}

export interface ReviewBookingAction extends BaseAiAction {
    type: "ReviewBooking";
    payload: {
        facilityId?: number;
        facilityName?: string;
        specialtyId?: number;
        specialtyName?: string;
        doctorId?: number;
        doctorName?: string;
        slotId?: number;
        slotDate?: string;
        startTime?: string;
        endTime?: string;
        reason?: string;
        draftVersion?: number;
        confirmationId?: string;
        contextSnapshotId?: string;
        sessionId?: string;
        draftId?: string;
    };
}

export interface ConfirmBookingAction extends BaseAiAction {
    type: "ConfirmBooking";
    payload: {
        facilityId?: number;
        facilityName?: string;
        specialtyId: number;
        specialtyName?: string;
        doctorId: number;
        doctorName?: string;
        slotId: number;
        slotDate: string;
        startTime: string;
        endTime: string;
        reason: string;
        draftVersion?: number;
        confirmationId?: string;
        contextSnapshotId?: string;
        sessionId?: string;
        draftId?: string;
    };
}

export interface ChangePreferredDateAction extends BaseAiAction {
    type: "ChangePreferredDate";
    payload: {
        slotDate: string;
        specialtyId?: number;
        specialtyName?: string;
        doctorId?: number;
        doctorName?: string;
        reason?: string;
        draftVersion?: number;
    };
}

export interface ViewMyAppointmentsAction extends BaseAiAction {
    type: "ViewMyAppointments";
    payload: {
        targetUrl: string;
    };
}

export interface OpenAppointmentDetailAction extends BaseAiAction {
    type: "OpenAppointmentDetail";
    payload: {
        appointmentId?: number;
        appointmentCode?: string;
        targetUrl: string;
    };
}

export interface RequestRescheduleAction extends BaseAiAction {
    type: "RequestReschedule";
    payload: {
        appointmentId?: number;
        appointmentCode?: string;
        targetUrl: string;
    };
}

export interface RequestCancellationAction extends BaseAiAction {
    type: "RequestCancellation";
    payload: {
        appointmentId?: number;
        appointmentCode?: string;
        targetUrl: string;
    };
}

export interface ViewDiagnosticResultsAction extends BaseAiAction {
    type: "ViewDiagnosticResults";
    payload: {
        targetUrl: string;
    };
}

export interface ViewPrescriptionsAction extends BaseAiAction {
    type: "ViewPrescriptions";
    payload: {
        targetUrl: string;
    };
}

export interface ViewBillsAction extends BaseAiAction {
    type: "ViewBills";
    payload: {
        targetUrl: string;
    };
}

export interface ContactReceptionAction extends BaseAiAction {
    type: "ContactReception";
    payload: {
        phoneNumber?: string;
        address?: string;
        facilityName?: string;
        reason?: string;
        targetUrl?: string;
    };
}

export interface ManualSpecialtySelectionAction extends BaseAiAction {
    type: "ManualSpecialtySelection";
    payload: {
        targetUrl: string;
    };
}

export interface CallEmergencyAction extends BaseAiAction {
    type: "CallEmergency";
    payload: {
        targetUrl: string;
    };
}

export type AiAction =
    | ViewSpecialtyAction
    | ViewDoctorsAction
    | ViewAvailableSlotsAction
    | StartBookingAction
    | SelectDoctorAction
    | SelectSlotAction
    | ReviewBookingAction
    | ConfirmBookingAction
    | ChangePreferredDateAction
    | ViewMyAppointmentsAction
    | OpenAppointmentDetailAction
    | RequestRescheduleAction
    | RequestCancellationAction
    | ViewDiagnosticResultsAction
    | ViewPrescriptionsAction
    | ViewBillsAction
    | ContactReceptionAction
    | ManualSpecialtySelectionAction
    | CallEmergencyAction;

// General generic payload for fallback/utility usage
export type AiActionPayload = Partial<{
    specialtyId: number;
    specialtyCode: string;
    specialtyName: string;
    doctorId: number;
    doctorName: string;
    academicTitle: string;
    slotId: number;
    slotDate: string;
    startTime: string;
    endTime: string;
    appointmentId: number;
    appointmentCode: string;
    reason: string;
    targetUrl: string;
    phoneNumber: string;
    address: string;
    facilityName: string;
    draftVersion: number;
    confirmationId: string;
    contextSnapshotId: string;
    sessionId: string;
    draftId: string;
}>;

export interface AiSpecialtySuggestion {
    specialtyId: number;
    specialtyCode: string;
    specialtyName: string;
    rank: number;
    reason: string;
}

export interface AiBookingDraft {
    facilityId?: number;
    facilityName?: string;
    draftId?: string;
    sessionId?: string;
    contextSnapshotId?: string;
    specialtyId?: number;
    specialtyName?: string;
    doctorId?: number;
    doctorName?: string;
    slotId?: number;
    slotDate?: string;
    startTime?: string;
    endTime?: string;
    reason?: string;
    roomNumber?: string;
    isComplete: boolean;
    version?: number;
    confirmationId?: string;
}

export interface KnowledgeSource {
    docId: string;
    title: string;
    heading: string;
}

export interface AiChatRequestPayload {
    message: string;
    context: Array<{ role: "user" | "model"; content: string }>;
    intent?: AiChatIntent;
    hasOpenBookingWizard?: boolean;
    openBookingWizardStep?: string;
    pendingSpecialtyId?: number;
    pendingDoctorId?: number;
    pendingSlotId?: number;
    pendingSlotDate?: string;
    reason?: string;
    draftVersion?: number;
    displayedDoctorIds?: number[];
    displayedSlotIds?: number[];
    contextSnapshotId?: string;
    sessionId?: string;
    draftId?: string;
}

export interface AiChatResponse {
    sources?: KnowledgeSource[];
    message: string;
    reply?: string;
    urgency: "ROUTINE" | "SOON" | "EMERGENCY";
    safetyNotice?: string;
    specialtySuggestions: AiSpecialtySuggestion[];
    suggestedSpecialties?: AiSpecialtySuggestion[];
    actions: AiAction[];
    missingFields: string[];
    bookingDraft?: AiBookingDraft;
    promptVersion: string;
    manualSelectionRequired: boolean;
    assistantStatus?: "Unchecked" | "Online" | "Degraded" | "Offline";
    providerStatus?: string;
    providerState?: "NotCalled" | "Online" | "LocalModel" | "Degraded" | "Unavailable" | "Disabled" | "NotConfigured" | "SafetyBlocked";
    providerFailureCode?: string;
    executionMode?: "ProviderAssisted" | "LocalModelAssisted" | "DeterministicFallback" | "ManualHandoff" | string;
    fallbackActive?: boolean;
    retryable?: boolean;
    retryAfterUtc?: string;
    retryAfterSeconds?: number;
    correlationId?: string;
    providerWasCalled?: boolean;
    providerAttemptCount?: number;
    /** Clinic-local LLM outcome; providerWasCalled only ever means the external provider. */
    localModelStatus?: "NotCalled" | "Success" | "Failed" | string;
    dialogueOutcome?: string;
    clarificationPrompt?: string;
    primaryIntent?: AiChatIntent | string;
    contextSnapshotId?: string;
    sessionId?: string;
    draftId?: string;
    toolResults?: AiToolExecutionResult[];
}

export interface AiToolExecutionResult {
    status: "completed" | "pending_confirmation" | "failed" | string;
    data?: Record<string, unknown>;
    resultType?: string;
    displayText?: string;
    error?: { code?: string; message?: string; retryable?: boolean };
    requiresConfirmation?: boolean;
    actionId?: string;
    retrievedAtUtc?: string;
    isIdempotentReplay?: boolean;
}

export interface ChatMessage {
    sources?: KnowledgeSource[];
    isError?: boolean;
    bookingResult?: {
        appointmentId: number; appointmentCode?: string; doctorName?: string; specialtyName?: string;
        facilityName?: string; slotDate?: string; startTime?: string; endTime?: string; reason?: string;
    };
    id?: string;
    role: "user" | "model";
    content: string;
    timestamp?: string;
    urgency?: "ROUTINE" | "SOON" | "EMERGENCY";
    safetyNotice?: string;
    suggestions?: AiSpecialtySuggestion[];
    actions?: AiAction[];
    bookingDraft?: AiBookingDraft;
    missingFields?: string[];
    assistantStatus?: "Unchecked" | "Online" | "Degraded" | "Offline";
    providerState?: "NotCalled" | "Online" | "LocalModel" | "Degraded" | "Unavailable" | "Disabled" | "NotConfigured" | "SafetyBlocked";
    providerFailureCode?: string;
    executionMode?: "ProviderAssisted" | "LocalModelAssisted" | "DeterministicFallback" | "ManualHandoff" | string;
    fallbackActive?: boolean;
    retryable?: boolean;
    retryAfterUtc?: string;
    retryAfterSeconds?: number;
    correlationId?: string;
    providerWasCalled?: boolean;
    providerAttemptCount?: number;
    dialogueOutcome?: string;
    clarificationPrompt?: string;
    primaryIntent?: AiChatIntent | string;
    toolResults?: AiToolExecutionResult[];
    /** Grounded cards returned by the role Copilot for a suggestion button. */
    copilotCards?: AiCopilotCard[];
    /** Server-issued suggestion buttons shown under this reply. */
    suggestionChips?: AiSuggestionItem[];
}

/** A server-owned suggestion button. The client only ever sends `code` back. */
export interface AiSuggestionItem {
    code: string;
    label: string;
    group?: string | null;
}

export interface AiBookingWizardRequest {
    sessionId: string;
    step: "start" | "pick" | "back" | "reason" | "text";
    text?: string;
    typedMessage?: string;
    optionToken?: string;
    reason?: string;
    currentRoute?: string;
    locale?: string;
    /** Typed doctor/specialty name; sent only with a typed "start". Never an ID. */
    hint?: string;
    doctorId?: number;
    specialtyId?: number;
}

export interface AiBookingWizardResponse {
    step: "specialty" | "doctor" | "day" | "slot" | "facility" | "reason" | "review" | "stopped" | "error";
    title: string;
    message: string;
    options: Array<{ token: string; label: string; hint?: string }>;
    canGoBack: boolean;
    backToken?: string;
    reasonToken?: string;
    textToken?: string;
    summary?: { specialtyName?: string; doctorName?: string; facilityName?: string; requiresFacilitySelection?: boolean; slotDate?: string; startTime?: string; endTime?: string; reasonProvided: boolean };
    reviewAction?: ReviewBookingAction;
    confirmAction?: AiAction;
    actions: AiAction[];
    suggestions: AiSuggestionItem[];
    assistantMode: string;
    errorCode?: string;
    providerWasCalled: false;
    routeToChat?: boolean;
    /** The /ai/chat reply when the shared patient safety screen stopped the typed text. */
    patientSafety?: AiChatResponse;
}

export interface AiSuggestionMenuRequest {
    currentRoute?: string;
    resourceContext?: {
        appointmentId?: number;
        visitId?: number;
        encounterId?: number;
        diagnosticOrderId?: number;
        prescriptionId?: number;
    };
}

export interface AiSuggestionMenu {
    role: string;
    suggestions: AiSuggestionItem[];
    /** Role-owned codes accepted for recognised typed requests; never shown as chips. */
    typedSuggestions?: AiSuggestionItem[];
}
