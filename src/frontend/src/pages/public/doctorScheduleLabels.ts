const shortWeekdays = ['CN', 'T2', 'T3', 'T4', 'T5', 'T6', 'T7'];
const longWeekdays = ['Chủ nhật', 'Thứ Hai', 'Thứ Ba', 'Thứ Tư', 'Thứ Năm', 'Thứ Sáu', 'Thứ Bảy'];

const parts = (date: string) => {
    const match = /^(\d{4})-(\d{2})-(\d{2})/.exec(date);
    if (!match) return null;
    const [, year, month, day] = match;
    // Lấy thứ theo ngày lịch trong chuỗi, không theo múi giờ trình duyệt; API trả dayOfWeek bằng tiếng Anh.
    return { day, month, weekday: new Date(Date.UTC(Number(year), Number(month) - 1, Number(day))).getUTCDay() };
};

export const formatScheduleDayShort = (date: string): string => {
    const value = parts(date);
    return value ? `${shortWeekdays[value.weekday]} ${value.day}/${value.month}` : date;
};

export const formatScheduleWeekday = (date: string): string => {
    const value = parts(date);
    return value ? longWeekdays[value.weekday] : '';
};

export const formatFreeSlotCount = (count: number): string => count > 0 ? `${count} giờ trống` : 'Hết chỗ';

export type DoctorDayStatus = 'available' | 'closed' | 'no-shift' | 'full';

export interface DoctorDayStatusResult {
    status: DoctorDayStatus;
    label: string;
    closedReason?: string;
}

export const isScheduleSunday = (date: string): boolean => parts(date)?.weekday === 0;

function vietnamNowParts(now: Date): { dateIso: string; timeMinutes: number } {
    const vnMs = now.getTime() + 7 * 60 * 60 * 1000;
    const vn = new Date(vnMs);
    const yyyy = vn.getUTCFullYear();
    const mm = String(vn.getUTCMonth() + 1).padStart(2, '0');
    const dd = String(vn.getUTCDate()).padStart(2, '0');
    return {
        dateIso: `${yyyy}-${mm}-${dd}`,
        timeMinutes: vn.getUTCHours() * 60 + vn.getUTCMinutes(),
    };
}

function parseTimeMinutes(value?: string): number | null {
    if (!value) return null;
    const match = /^(\d{1,2}):(\d{2})/.exec(value.trim());
    if (!match) return null;
    return Number(match[1]) * 60 + Number(match[2]);
}

/** Trả về true khi ngày đang xét là hôm nay (giờ Việt Nam), có ca trực nhưng toàn bộ ca đã kết thúc. */
export const isDoctorDayPastShift = (
    day: {
        date: string;
        hasWorkSchedule?: boolean;
        availableSlots?: unknown[];
        scheduleBlocks?: Array<{ startTime: string; endTime: string }>;
    },
    now: Date = new Date()
): boolean => {
    if ((day.availableSlots?.length ?? 0) > 0 || day.hasWorkSchedule === false) return false;
    const blocks = day.scheduleBlocks ?? [];
    if (blocks.length === 0) return false;
    const vnNow = vietnamNowParts(now);
    if (day.date.slice(0, 10) !== vnNow.dateIso) return false;
    const endMinutes = blocks
        .map(block => parseTimeMinutes(block.endTime))
        .filter((val): val is number => val !== null);
    return endMinutes.length > 0 && vnNow.timeMinutes >= Math.max(...endMinutes);
};

export const getDoctorDayStatus = (
    day: {
        date: string;
        hasWorkSchedule?: boolean;
        availableSlots?: unknown[];
        scheduleBlocks?: Array<{ startTime: string; endTime: string }>;
    },
    options?: { closedDays?: ReadonlyMap<string, string>; sundayClosed?: boolean }
): DoctorDayStatusResult => {
    const count = day.availableSlots?.length ?? 0;
    if (count > 0) return { status: 'available', label: formatFreeSlotCount(count) };
    const isoDate = day.date.slice(0, 10);
    if (options?.closedDays?.has(isoDate)) {
        return { status: 'closed', label: 'Nghỉ', closedReason: options.closedDays.get(isoDate) };
    }
    if (options?.sundayClosed && isScheduleSunday(isoDate)) {
        return { status: 'closed', label: 'Nghỉ', closedReason: 'Chủ nhật' };
    }
    if (day.hasWorkSchedule === false) {
        return { status: 'no-shift', label: 'Không có ca' };
    }
    return { status: 'full', label: formatFreeSlotCount(0) };
};

export const formatTimeRange = (start: string, end: string): string => `${start.substring(0, 5)}–${end.substring(0, 5)}`;
