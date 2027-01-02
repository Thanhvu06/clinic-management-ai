import { slotTimestamp } from '../../pages/public/landing/slotHelpers';
import { formatDateOnly } from '../../utils/formatters';

export type VietnamDayPart = 'sáng' | 'trưa' | 'chiều' | 'tối';

export interface UpcomingAppointmentItem {
    id?: number;
    appointmentDate?: string;
    slotDate?: string;
    startTime?: string;
    status?: string;
}

export interface UpcomingAppointmentNotice {
    text: string;
    isClosedDayConflict: boolean;
}

const UPCOMING_STATUSES = new Set(['Pending', 'Confirmed', 'PendingReschedule', 'PendingCancellation']);

export function getGivenName(fullName?: string | null): string {
    const trimmed = fullName?.trim();
    if (!trimmed) return 'bạn';
    const parts = trimmed.split(/\s+/);
    return parts[parts.length - 1] || 'bạn';
}

export function getVietnamDayPart(now = new Date()): VietnamDayPart {
    const hourText = new Intl.DateTimeFormat('en-GB', {
        timeZone: 'Asia/Ho_Chi_Minh',
        hour: '2-digit',
        hour12: false,
    }).format(now);
    const hour = Number(hourText) % 24;
    if (hour >= 5 && hour < 11) return 'sáng';
    if (hour >= 11 && hour < 14) return 'trưa';
    if (hour >= 14 && hour < 18) return 'chiều';
    return 'tối';
}

export function getVietnamGreeting(fullName?: string | null, now = new Date()): string {
    return `Chào ${getGivenName(fullName)}, buổi ${getVietnamDayPart(now)} vui vẻ`;
}

export function getCalmGreeting(fullName?: string | null): string {
    return `Chào ${getGivenName(fullName)}`;
}

function findNextUpcoming(items: UpcomingAppointmentItem[], now = new Date()) {
    const nowMs = now.getTime();
    return items
        .map(item => {
            const rawDate = item.appointmentDate ?? item.slotDate ?? '';
            const slotDate = rawDate.slice(0, 10);
            const startTime = (item.startTime ?? '').slice(0, 5);
            if (!slotDate || !startTime || !item.status || !UPCOMING_STATUSES.has(item.status)) return null;
            const time = slotTimestamp({ slotId: 0, slotDate, startTime, endTime: startTime });
            if (!Number.isFinite(time) || time <= nowMs) return null;
            return { slotDate, startTime, time, status: item.status };
        })
        .filter((entry): entry is { slotDate: string; startTime: string; time: number; status: string } => entry !== null)
        .sort((a, b) => a.time - b.time)[0] ?? null;
}

export function formatNextUpcomingAppointment(items: UpcomingAppointmentItem[], now = new Date()): string | null {
    const next = findNextUpcoming(items, now);
    if (!next) return null;
    return `Bạn có lịch khám ${formatDateOnly(next.slotDate).slice(0, 5)} lúc ${next.startTime}`;
}

export function resolveUpcomingAppointmentNotice(
    items: UpcomingAppointmentItem[],
    closedDates: ReadonlySet<string>,
    now = new Date()
): UpcomingAppointmentNotice | null {
    const next = findNextUpcoming(items, now);
    if (!next) return null;
    const dateText = formatDateOnly(next.slotDate).slice(0, 5);
    if (closedDates.has(next.slotDate)) {
        return {
            text: `Lịch ${dateText} lúc ${next.startTime} trùng ngày phòng khám nghỉ`,
            isClosedDayConflict: true,
        };
    }
    if (next.status === 'Confirmed') {
        return {
            text: `Bạn có lịch khám ${dateText} lúc ${next.startTime}`,
            isClosedDayConflict: false,
        };
    }
    return {
        text: `Lịch ${dateText} lúc ${next.startTime} đang chờ xác nhận`,
        isClosedDayConflict: false,
    };
}
