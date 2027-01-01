import type { BookingDayPart, BookingFormRequest } from './bookingRequest';

const fold = (text: string): string => text.normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/[đĐ]/g, 'd').toLowerCase().replace(/\s+/g, ' ').trim();

const iso = (year: number, month: number, day: number): string | undefined => {
    const date = new Date(Date.UTC(year, month - 1, day));
    return date.getUTCFullYear() === year && date.getUTCMonth() === month - 1 && date.getUTCDate() === day
        ? date.toISOString().slice(0, 10) : undefined;
};

export const addDays = (day: string, count: number): string => {
    const date = new Date(`${day}T00:00:00Z`);
    date.setUTCDate(date.getUTCDate() + count);
    return date.toISOString().slice(0, 10);
};

const mondayOf = (day: string): string => addDays(day, -((new Date(`${day}T00:00:00Z`).getUTCDay() + 6) % 7));
const weekdayWords = ['hai', 'ba', 'tu', 'nam', 'sau', 'bay'];
// "Mai" is also a given name ("bác sĩ Mai").
const TOMORROW = /(?<!\b(?:bac si|bac sy|bs|bsi|co|chi|anh|em|ba|ong) )\bmai\b/;

function parseDate(text: string, original: string, today: string): string | undefined {
    const [year, month, dayOfMonth] = today.split('-').map(Number);
    const calendar = (day: number, inMonth: number, inYear?: number) => {
        if (inYear) return iso(inYear, inMonth, day);
        const thisYear = iso(year, inMonth, day);
        return thisYear && thisYear >= today ? thisYear : iso(year + 1, inMonth, day);
    };
    const words = /\bngay (\d{1,2}) thang (\d{1,2})(?: (?:nam )?(\d{4}))?\b/.exec(text);
    if (words) return calendar(Number(words[1]), Number(words[2]), words[3] ? Number(words[3]) : undefined);
    const numeric = /(?<![\d/\-.:])(\d{1,2})\s*([/-])\s*(\d{1,2})(?:\s*\2\s*(\d{4}))?(?![\d/\-.:])/.exec(text);
    // "8-10" without a year is a range of hours far more often than a date.
    if (numeric && (numeric[4] || numeric[2] === '/')) return calendar(Number(numeric[1]), Number(numeric[3]), numeric[4] ? Number(numeric[4]) : undefined);

    const weekday = /\b(?:(?:thu|t) ?([2-7])|thu (hai|ba|tu|nam|sau|bay)|(chu nhat|cn))\b(?: (?:cua )?(tuan (?:nay|sau|toi)))?/.exec(text);
    if (weekday) {
        const offset = weekday[3] ? 6 : weekday[1] ? Number(weekday[1]) - 2 : weekdayWords.indexOf(weekday[2]);
        const inThisWeek = addDays(mondayOf(today), offset);
        if (weekday[4]) return weekday[4] === 'tuan nay' ? inThisWeek : addDays(inThisWeek, 7);
        return inThisWeek <= today ? addDays(inThisWeek, 7) : inThisWeek;
    }
    const weekend = /\bcuoi tuan(?: (sau|toi))?\b/.exec(text);
    if (weekend) {
        const saturday = addDays(mondayOf(today), 5);
        return weekend[1] ? addDays(saturday, 7) : saturday < today ? today : saturday;
    }
    if (/\b(?:hom nay|bua nay|(?:sang|trua|chieu|toi) nay)\b/.test(text)) return today;
    if (/\b(?:ngay kia|ngay mot|bua mot)\b/.test(text) || /(?<![\p{L}\p{M}])mốt(?![\p{L}\p{M}])/u.test(original)) return addDays(today, 2);
    if (TOMORROW.test(text)) return addDays(today, 1);
    const dayOnly = /\bngay (\d{1,2})\b(?!\s*(?:thang|[/\d-]))/.exec(text);
    if (!dayOnly) return undefined;
    const requested = Number(dayOnly[1]);
    if (requested >= dayOfMonth) return iso(year, month, requested);
    return month === 12 ? iso(year + 1, 1, requested) : iso(year, month + 1, requested);
}

function parseDayPart(text: string, original: string): BookingDayPart | undefined {
    const parts = new Set<BookingDayPart>();
    const add = (word: string) => parts.add(word === 'sang' ? 'morning' : word === 'toi' ? 'evening' : 'afternoon');
    for (const match of text.matchAll(/\bbuoi (sang|trua|chieu|toi)\b|\b(sang|trua|chieu|toi) (?:mai|nay|mot|kia|thu|t[2-7]|chu nhat|cn|ngay|hom|cuoi)\b/g)) add(match[1] ?? match[2]);
    // Unaccented "toi" is usually "tôi", so a bare word counts only with its accents.
    for (const match of original.matchAll(/(?<![\p{L}\p{M}])(sáng|trưa|chiều|tối)(?![\p{L}\p{M}])/gu)) add(fold(match[1]));
    if (parts.size) return parts.size === 1 ? [...parts][0] : undefined;
    const clock = /(?<![\d/:-])(\d{1,2})\s*(?:gio|h|:\s*\d{2})(?![a-z])/.exec(text);
    const hour = clock ? Number(clock[1]) : NaN;
    return hour >= 6 && hour < 12 ? 'morning' : hour >= 12 && hour < 18 ? 'afternoon' : hour >= 18 && hour < 22 ? 'evening' : undefined;
}

/** The day and part of day named in a booking sentence. The sentence itself is never kept as the reason. */
export function bookingPrefillFromText(text: string, today: string): Pick<BookingFormRequest, 'slotDate' | 'pastDate' | 'dayPart' | 'mention'> {
    const folded = fold(text);
    const original = text.normalize('NFC').toLowerCase();
    const slotDate = parseDate(folded, original, today);
    return { pastDate: slotDate && slotDate < today ? slotDate : undefined, slotDate: slotDate && slotDate >= today ? slotDate : undefined, dayPart: parseDayPart(folded, original), mention: text };
}
