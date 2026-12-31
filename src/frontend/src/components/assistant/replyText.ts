import type { ChatMessage } from '../../types/ai';

const escape = (text: string) => text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');

/** Drops how the suggestion was produced and the lines the specialty card below already shows. */
export function presentableReply(message: ChatMessage): string {
    let text = message.content.replace(/\s*Gợi ý này được tạo theo quy tắc từ khóa\.?/g, '');
    for (const { specialtyName } of message.suggestions ?? [])
        if (specialtyName) text = text.replace(new RegExp(`^\\s*[-*•]\\s*(?:\\*\\*)?${escape(specialtyName)}(?:\\*\\*)?:.*(?:\\n|$)`, 'gmu'), '');
    return text.trimEnd() || message.content;
}

export const presentableReason = (reason?: string): string =>
    (reason ?? '').replace(/^Gợi ý theo quy tắc;?\s*/i, '').replace(/^từ khóa khớp:/i, 'Dấu hiệu bạn nêu:').replace(/^./, letter => letter.toLocaleUpperCase('vi-VN'));

export interface PageLink { to: string; label: string }

const pages: Record<string, PageLink> = {
    appointments: { to: '/patient/appointments', label: 'Mở trang Lịch hẹn' },
    appointment_detail: { to: '/patient/appointments', label: 'Mở trang Lịch hẹn' },
    patient_diagnostic_results: { to: '/patient/diagnostic-results', label: 'Mở trang Kết quả xét nghiệm' },
    patient_prescriptions: { to: '/patient/prescriptions', label: 'Mở trang Đơn thuốc' },
    patient_bills: { to: '/patient/invoices', label: 'Mở trang Hóa đơn' },
    specialties: { to: '/specialties', label: 'Mở trang Chuyên khoa' },
    doctors: { to: '/doctors', label: 'Mở trang Bác sĩ' },
    facilities: { to: '/locations', label: 'Mở trang Cơ sở khám' }
};

/** The page holding the same data, unless the reply already offers a button to it. */
export function pageForCard(type: string | undefined, message: ChatMessage): PageLink | undefined {
    const page = type ? pages[type] : undefined;
    if (!page) return undefined;
    const offered = message.actions?.some(action => (action.payload as { targetUrl?: string } | undefined)?.targetUrl?.split('?')[0] === page.to);
    return offered ? undefined : page;
}
