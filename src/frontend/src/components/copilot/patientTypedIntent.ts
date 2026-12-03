import { findPhrase, normalizeTypedText, typedTokens } from './typedIntentText';

export type PatientTypedIntent = 'booking' | 'appointments' | 'visits' | 'prescriptions' | 'results' | 'bills';

export function classifyPatientTypedIntent(text: string): PatientTypedIntent | null {
    if (text.length > 120) return null;
    const tokens = typedTokens(text);
    // Keep the question word "đâu" distinct from the pain keyword "đau".
    const originalTokens = text.normalize('NFC').toLowerCase().replace(/[^\p{L}\p{N}\s]/gu, ' ').trim().split(/\s+/);
    const has = (phrase: string, fuzzy = true) =>
        findPhrase(tokens, phrase, fuzzy, start => phrase === 'dau' && originalTokens[start] === 'đâu') >= 0;
    const any = (phrases: string[]) => phrases.some(phrase => has(phrase));

    // Guards use whole words, avoiding false positives such as "sàng" -> "sưng".
    if (['dau nguc', 'kho tho', 'ngat', 'bat tinh', 'co giat', 'chay mau', 'dot quy', 'liet', '115',
        'dau', 'sot', 'ho', 'met', 'chong mat', 'buon non', 'non', 'ngua', 'sung', 'tieu chay', 'tuc nguc', 'nhuc dau']
        .some(phrase => has(phrase, false))) return null;
    if (/\b(?:muon chet|muon song|muon ket lieu|muon ket thuc cuoc doi|tu tu|tu sat|tu lam hai|lam hai ban than|tu hai|qua lieu|uong|nuot|hit|ngui|tiem|dinh vao|ban vao)\b/
        .test(normalizeTypedText(text))) return null;

    if (['huy', 'hoan', 'khong den'].some(phrase => has(phrase, false)) ||
        (has('doi', false) && ['lich', 'gio', 'ngay', 'sang'].some(phrase => has(phrase, false)))) return null;
    if (['gia', 'bao nhieu', 'o dau', 'the nao', 'nhu the nao', 'cach', 'mo cua', 'gio lam viec', 'dia chi']
        .some(phrase => has(phrase, false))) return null;
    if (hasColloquialPriceCue(normalizeTypedText(text)) || isBookingPolicyQuestion(text)) return null;

    // Explicit booking wins over the doctor/specialty schedule-question guard.
    if (any(['dat lich', 'dat kham', 'dang ky kham', 'muon kham', 'hen kham', 'book lich'])) return 'booking';
    if (['bac si', 'bac sy', 'bs', 'bsi', 'khoa'].some(phrase => has(phrase, false)) &&
        ['lich', 'kham', 'truc', 'lam viec'].some(phrase => has(phrase, false))) return null;
    if (any(['lich hen', 'lich kham', 'lich cua toi'])) return 'appointments';
    if (any(['luot kham', 'lich su kham'])) return 'visits';
    if (any(['don thuoc', 'toa thuoc'])) return 'prescriptions';
    if (has('ket qua') && (any(['xet nghiem', 'can lam sang', 'sieu am', 'chup', 'x quang', 'cong thuc mau', 'duong huyet', 'dien tim', 'men gan', 'chuc nang gan', 'chuc nang than']) ||
        (has('cua toi') && !has('kham benh')))) return 'results';
    if (any(['hoa don', 'bien lai', 'vien phi'])) return 'bills';
    return null;
}

// Words around a typed doctor/specialty name that are not part of it. They
// are compared with their accents; unaccented forms are listed only when they
// cannot also start a name (so "tai" in "tai mũi họng" is kept).
const HINT_ANCHORS = ['bac si', 'bsi', 'bs', 'doctor', 'chuyen khoa', 'khoa', 'kham'];
const HINT_EDGE_WORDS = new Set(['với', 'voi', 'cho', 'tôi', 'toi', 'tối', 'mình', 'muốn', 'muon', 'giúp', 'giup', 'nhé', 'nhe', 'nha', 'ạ',
    'vào', 'vao', 'lúc', 'luc', 'ở', 'tại', 'đi', 'được', 'duoc', 'không', 'khong', 'nào', 'nao',
    'sđt', 'sdt', 'số', 'đặt', 'dat', 'lịch', 'lich', 'hẹn', 'hen', 'khám', 'kham', 'book', 'đăng', 'ký', 'em', 'con']);
const HINT_TIME_PHRASES = ['ngay mai', 'hom nay', 'tuan sau', 'tuan toi', 'tuan nay', 'sang mai', 'chieu mai', 'sang nay',
    'chieu nay', 'toi nay', 'cuoi tuan', 'ngay kia', 'som nhat', 'gan nhat', 'dien thoai'];
const MAX_HINT_WORDS = 6;

/**
 * Extracts a doctor or specialty name typed after "bác sĩ", "bs", "khoa",
 * "chuyên khoa" or "khám" (e.g. "đặt khám với bác sĩ Lan" -> "Lan"). Returns
 * null when nothing usable remains. Phone numbers, record codes and long
 * numbers are never included; the server matches the name itself.
 */
export function extractBookingHint(text: string): string | null {
    if (text.length > 120) return null;
    const cleaned = text.normalize('NFC')
        .replace(/\b[A-Za-z]{2,}-[A-Za-z0-9-]+\b/g, ' ')
        .replace(/\+?\d[\d\s.-]{4,}\d/g, ' ')
        .replace(/[^\p{L}\p{N}\s]/gu, ' ');
    const words = cleaned.trim().split(/\s+/).filter(word => word && !/\d/.test(word));
    const tokens = words.map(word => normalizeTypedText(word));
    if (classifyPatientTypedIntent(text) === 'booking' &&
        /\b(?:kham tim|khoa tim|bac si tim|benh tim)\b(?! mach\b)/.test(tokens.join(' '))) return 'Tim mạch';

    let start = -1;
    for (const anchor of HINT_ANCHORS) {
        const index = findPhrase(tokens, anchor, false);
        if (index >= 0) { start = index + anchor.split(' ').length; break; }
    }
    if (start < 0) return null;

    let end = words.length;
    for (let index = start; index < words.length; index++) {
        if (HINT_ANCHORS.some(anchor => findPhrase(tokens.slice(index), anchor, false) === 0)) { end = index; break; }
        const time = HINT_TIME_PHRASES.find(phrase => findPhrase(tokens.slice(index), phrase, false) === 0);
        if (time) { end = index; break; }
    }
    let name = words.slice(start, end);
    const isEdge = (word: string) => HINT_EDGE_WORDS.has(word.toLowerCase());
    while (name.length && isEdge(name[0])) name = name.slice(1);
    while (name.length && isEdge(name[name.length - 1])) name = name.slice(0, -1);
    if (name.length === 0 || name.length > MAX_HINT_WORDS) return null;
    return name.join(' ');
}

export function isFilteredPatientRead(text: string): boolean {
    const normalized = normalizeTypedText(text);
    const intent = classifyPatientTypedIntent(text);
    if (intent !== 'booking' && /\b(?:APT(?:-[A-Z0-9]+)+|LH\s*[0-9]+)\b/i.test(text)) return true;
    if ((intent === 'appointments' || !intent && /^lich sap toi(?: cua (?:toi|minh))?$/.test(normalized)) &&
        /\b(?:lich hen|lich kham|lich) sap toi\b/.test(normalized)) return true;
    return !!intent && intent !== 'booking' && intent !== 'appointments' && (
        /\b\d{1,2}\/\d{1,2}\/\d{4}\b/.test(text) ||
        /\b(?:hom nay|hom qua|thang (?:nay|truoc|\d{1,2})|(?:gan|moi) (?:day )?nhat|(?:chua|da|cho) thanh toan)\b/.test(normalized) ||
        intent === 'results' && (
            /\b(?:sieu am|x quang|cong thuc mau|xet nghiem mau tong quat|duong huyet|dien tim|men gan|chuc nang gan|chuc nang than)\b/.test(normalized) ||
            /\bket qua (?:xet nghiem|can lam sang) \S/.test(normalized.replace(/\b(?:cua toi|cua minh|nhe|nha|a)\b/g, '').trim())
        )
    );
}

// Chat shorthand for a price ("bn tiền", "bao nhiu", "giá sao", "hết nhiêu"); a
// following unit such as "ngày" or "viên" makes it a duration or dose question.
const COLLOQUIAL_PRICE = /\b(?:(?:mat|het|ton|tra|tinh) (?:bn|bao nhiu|bao nhieu|nhieu|nhiu)|(?:bn|bao nhiu) (?:tien|k|nghin|ngan)|tien (?:kham )?(?:bn|bao nhiu|nhieu|nhiu)|gia (?:sao|the nao|ra sao|bn|bao nhiu)|bao nhiu)\b(?! (?:ngay|gio|tieng|phut|tuan|thang|lan|vien|lieu|ml|thoi gian)\b)/;

// Specialty names typed without "khám" ("nhi bn tiền"). Bare "mắt" and "sản" are left out:
// unaccented they are also "mất" and "sẵn". "Nhi" is matched with its accents only, since
// "nhỉ" and "nhì" fold to the same letters.
const FEE_CONTEXT = /\b(?:kham|khoa|chuyen khoa|bac si|bs|dich vu|noi tong quat|san phu khoa|san khoa|phu khoa|da lieu|tai mui hong|tim mach|co xuong khop|than kinh|noi tiet|nhan khoa|tieu hoa)\b/;
const ACCENTED_PEDIATRICS = /(?<![\p{L}\p{M}])nhi(?![\p{L}\p{M}])/u;

// Accented on purpose: unaccented "thuoc" is also "thuộc" and "hop" is also "hợp".
const MEDICINE_CONTEXT = /(?<![\p{L}\p{M}])(?:thuốc|viên|hộp|vỉ|chai|lọ|tuýp|siro|si rô)(?![\p{L}\p{M}])/u;
const ACCENTED_PRICE = /(?<![\p{L}\p{M}])(?<!đánh )(?:giá|bảng giá)(?![\p{L}\p{M}])/u;

const accentedText = (text: string) => text.normalize('NFC').toLowerCase();

function hasFeeContext(text: string, normalized: string): boolean {
    return FEE_CONTEXT.test(normalized) || ACCENTED_PEDIATRICS.test(accentedText(text));
}

function hasColloquialPriceCue(normalized: string): boolean {
    return COLLOQUIAL_PRICE.test(normalized);
}

// Asking how booking rules work ("lỡ hẹn mấy lần thì bị khóa đặt lịch", "mở lại kiểu gì")
// is a question for the policy documents, not a request to start booking.
const BOOKING_POLICY_CUES = /\b(?:may lan|kieu gi|lam sao|tai sao|vi sao|bi khoa|khoa dat lich|quy dinh|chinh sach|mo lai|lo hen|vang mat|bao lau|co bi|thi sao)\b/;

export function isBookingPolicyQuestion(text: string): boolean {
    return BOOKING_POLICY_CUES.test(normalizeTypedText(text));
}

/** "thuốc paracetamol bao nhiu tiền": answered from the medicine price list, never the consultation fees. */
export function isMedicinePriceQuestion(text: string): boolean {
    const normalized = normalizeTypedText(text);
    return MEDICINE_CONTEXT.test(accentedText(text)) && (hasColloquialPriceCue(normalized) || ACCENTED_PRICE.test(accentedText(text)) ||
        /\b(?:bao nhieu tien|gia (?:bao nhieu|ban)|bang gia)\b/.test(normalized));
}

// Day and time words left in a hint ("ngày" from "khám ngày 22/10") name no specialty or doctor.
const HINT_TIME_WORDS = new Set(['ngay', 'hom', 'nay', 'mai', 'kia', 'thu', 'chu', 'nhat', 'tuan', 'sau', 'toi', 'sang', 'chieu', 'buoi', 'luc', 'gio', 'h']);

/**
 * A full booking request typed while a wizard step is open ("tôi muốn đặt lịch khám nhi chiều mai").
 * A specialty or doctor always starts a new wizard. A sentence that only names a day or part of day
 * does so only on the specialty step; on later steps it answers the step ("đặt lịch khám ngày 22/10/2026").
 */
export function isNewBookingRequest(text: string, step = 'specialty'): boolean {
    if (classifyPatientTypedIntent(text) !== 'booking') return false;
    const hint = extractBookingHint(text);
    if (hint && normalizeTypedText(hint).split(' ').some(word => !HINT_TIME_WORDS.has(word))) return true;
    if (step !== 'specialty') return false;
    return /\b(?:ngay mai|hom nay|ngay kia|tuan (?:sau|toi|nay)|cuoi tuan|(?:sang|chieu|toi) (?:mai|nay)|thu [2-7]|chu nhat|ngay \d{1,2})\b|\b\d{1,2}\/\d{1,2}\b/.test(normalizeTypedText(text)) ||
        /(?<![\p{L}\p{M}])(?:sáng|chiều|tối)(?![\p{L}\p{M}])/u.test(accentedText(text));
}

/** Typed text that is not an answer to the open wizard step and goes to chat or a new wizard instead. */
export function leavesOpenWizardStep(text: string, step: string): boolean {
    const normalized = normalizeTypedText(text);
    const cancellation = /\bhuy\b/.test(normalized) || /^(?:thoi|khong dat nua)$/.test(normalized);
    return cancellation || isConsultationPriceQuestion(text) || isMedicinePriceQuestion(text) || isNewBookingRequest(text, step);
}

export function isConsultationPriceQuestion(text: string): boolean {
    const normalized = normalizeTypedText(text);
    if (MEDICINE_CONTEXT.test(accentedText(text))) return false;
    if (hasFeeContext(text, normalized) && hasColloquialPriceCue(normalized)) return true;
    return /\bkham\b/.test(normalized) && /\b(?:gia|chi phi|phi)\b/.test(normalized) &&
        /\b(?:bao nhieu|the nao|la may)\b/.test(normalized);
}
