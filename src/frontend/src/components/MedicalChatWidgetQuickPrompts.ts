import type { AiAction, AiChatIntent } from "../types/ai";

const navigation = { style: "secondary", requiresAuthentication: true, requiresConfirmation: false } as const;

// Navigation-only prompts are answered in the browser so they never spend the per-user /ai/chat budget.
export const QUICK_PROMPTS: Array<{ label: string; intent?: AiChatIntent; action?: AiAction }> = [
    { label: "Tôi nên khám chuyên khoa nào?" },
    { label: "Tìm lịch khám sớm nhất.", intent: "FindEarliestAvailableSlot" },
    { label: "Xem lịch hẹn của tôi.", action: { ...navigation, id: "quick-appointments", type: "ViewMyAppointments", label: "Xem lịch hẹn của tôi", payload: { targetUrl: "/patient/appointments" } } },
    { label: "Xem kết quả cận lâm sàng.", action: { ...navigation, id: "quick-results", type: "ViewDiagnosticResults", label: "Xem kết quả cận lâm sàng", payload: { targetUrl: "/patient/diagnostic-results" } } },
    { label: "Liên hệ lễ tân.", action: { ...navigation, requiresAuthentication: false, id: "quick-reception", type: "ContactReception", label: "Liên hệ lễ tân", payload: {} } }
];
