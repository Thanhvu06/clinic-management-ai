import { findPhrase, typedTokens } from './typedIntentText';

// Routes a typed staff question to one server-owned suggestion code. Anything
// unclear returns null and keeps the existing free-text path; the server still
// authorizes every code against the signed-in role.

type Has = (phrase: string, fuzzy?: boolean) => boolean;

const OTHER_DAY = ['ngay mai', 'tuan nay', 'tuan toi', 'tuan sau', 'sap toi', 'hom qua', 'thang nay'];

const receptionist = (has: Has, any: (phrases: string[]) => boolean): string | null => {
    if (any(['chua thanh toan', 'cho thanh toan', 'con no'])) return 'receptionist.pending_payments';
    // "lượt hẹn" stays on the free-text path; schedule questions need "lịch" or "cuộc hẹn".
    const schedule = has('lich', false) || has('cuoc hen');
    if (schedule && any(['sap toi', 'tuan nay', 'ngay mai', 'tuan toi'])) return 'receptionist.upcoming_appointments';
    if (schedule && has('hom nay')) return 'receptionist.today_appointments';
    if (any(['hang doi', 'cho tiep nhan', 'dang cho'])) return 'receptionist.queue';
    return null;
};

const doctor = (has: Has, any: (phrases: string[]) => boolean): string | null => {
    if (any(['kham ai', 'hang doi', 'benh nhan cho'])) return 'doctor.my_queue';
    if (any(['lich hen', 'lich kham']) && (has('hom nay') || !any(OTHER_DAY))) return 'doctor.today_appointments';
    return null;
};

const technician = (has: Has, any: (phrases: string[]) => boolean): string | null => {
    if (any(['da xong', 'hoan tat', 'hoan thanh']) && has('hom nay')) return 'technician.completed_today';
    if (any(['chi dinh', 'phieu', 'worklist', 'can lam'])) return 'technician.worklist';
    return null;
};

const pharmacist = (has: Has, any: (phrases: string[]) => boolean): string | null => {
    if (any(['sap het', 'het hang', 'ton thap', 'can nhap'])) return 'pharmacist.low_stock';
    if (any(['don cho', 'don thuoc cho', 'cho cap'])) return 'pharmacist.prescription_queue';
    if (has('ton kho')) return 'pharmacist.inventory';
    return null;
};

const admin = (has: Has, any: (phrases: string[]) => boolean, tokens: readonly string[]): string | null => {
    if (has('doanh thu')) {
        if (has('thang nay')) return 'admin.revenue_this_month';
        // Another explicit period has no fixed code; let the server handle it.
        if (any(['hom qua', 'thang truoc', 'tuan', 'nam nay', 'quy'])) return null;
        return 'admin.revenue_today';
    }
    if ((has('tro ly') || tokens.includes('ai')) && any(['hoat dong', 'suc khoe'])) return 'admin.ai_health';
    if (any(['chi so', 'thong ke', 'tong quan'])) return 'admin.dashboard_metrics';
    return null;
};

/**
 * Returns a suggestion code for a typed staff question, or null. When
 * `menuCodes` is given (the user's current server-issued menu), only a code
 * from that menu is returned.
 */
export function classifyStaffTypedIntent(role: string, text: string, menuCodes?: readonly string[]): string | null {
    if (text.length > 120) return null;
    // Record codes and long numbers go to the server's own lookup.
    if (/\b(?:APT|VIS|REG|INV)-|\b(?:LK|LH|BN)\s*\d+\b/i.test(text) || /\d{6,}/.test(text)) return null;
    const tokens = typedTokens(text);
    const has: Has = (phrase, fuzzy = true) => findPhrase(tokens, phrase, fuzzy) >= 0;
    const any = (phrases: string[]) => phrases.some(phrase => has(phrase));
    const normalized = tokens.join(' ');
    const dateSpecific = /\b(?:hom qua|hom kia|ngay maii?|ngay kia|(?:sang|chieu|toi) mai|tuan (?:nay|truoc|toi|sau)|thang (?:truoc|sau|toi|\d+)|quy nay|thu (?:hai|ba|tu|nam|sau|bay|[2-7])|chu nhat|\d+ ngay|tu .+ den)\b/.test(normalized)
        || /\d{1,2}\/\d{1,2}|\d{4}-\d{2}-\d{2}/.test(text);
    if (/\b(?:lich(?: hen| kham)?|nguoi(?: benh)?|benh nhan|ca(?: kham)?|luot|khoa|dong|bac si|don) (?:dau tien|thu \w+|do|ay|nay|kia)\b/.test(normalized)) return null;
    if (role === 'Receptionist' && /\b(?:chua (?:den|toi|tiep nhan|check in)|chua thay den)\b/.test(normalized)) return null;
    if (role === 'Doctor' && /\b(?:chan doan|di ung|tien su)\b/.test(normalized)) return null;
    if (role === 'Admin' && /\b(?:benh nhan moi|nguoi benh moi|ho so moi|ty le lap|ti le lap|kin lich)\b/.test(normalized)) return null;
    const receptionSchedule = has('lich', false) || has('cuoc hen');
    if (role === 'Receptionist' && (dateSpecific || receptionSchedule &&
        (has('ngay mai') || /\b(?:khoa|bac si|benh nhan|nguoi benh|dong nhat|trang thai|bao nhieu|cho xac nhan)\b/.test(normalized)))) return null;
    if (role === 'Doctor' && (dateSpecific || /\b(?:vang mat|bao nhieu|danh sach)\b/.test(normalized))) return null;
    if (role === 'Admin' && (dateSpecific || /\b(?:theo khoa|vang mat|dang mo|so voi)\b/.test(normalized))) return null;
    if (role === 'Receptionist' && (
        (/\b(?:yeu cau|de nghi)\b/.test(normalized) && /\b(?:doi|huy)\b.*\blich\b/.test(normalized)) ||
        (/\b(?:hoa don|bien lai)\b/.test(normalized) && /\b(?:chua thanh toan|cho thanh toan|con no|unpaid)\b/.test(normalized))
    )) return null;
    if (role === 'Pharmacist' && (
        (/\blo\b/.test(normalized) && /\b(?:het han|han dung)\b/.test(normalized)) ||
        /\b(?:con|ton)\s+(?:lai\s+)?(?:bao nhieu|may)\b/.test(normalized)
    )) return null;
    if (role === 'Admin' && (
        (/\bdoanh thu\b/.test(normalized) && /\b\d+\s+ngay\b/.test(normalized)) ||
        (/\bbac si\b/.test(normalized) && /\b(?:hoat dong|dang lam viec)\b/.test(normalized)) ||
        (/\bnghi phep\b/.test(normalized) && /\b(?:cho|pending|chua duyet)\b/.test(normalized)) ||
        /\b(?:xoa|sua|cap nhat|chinh sua|vo hieu hoa)\b|\b(?:khoa|mo khoa)\s+(?:tai khoan|bac si|nhan vien|nguoi dung)\b/.test(normalized)
    )) return null;
    // "How do I…" questions are not data lookups.
    if (has('cach', false) || has('the nao', false) || has('huong dan')) return null;

    const code = role === 'Receptionist' ? receptionist(has, any)
        : role === 'Doctor' ? doctor(has, any)
        : role === 'DiagnosticTechnician' ? technician(has, any)
        : role === 'Pharmacist' ? pharmacist(has, any)
        : role === 'Admin' ? admin(has, any, tokens)
        : null;
    if (!code || (menuCodes && !menuCodes.includes(code))) return null;
    return code;
}
