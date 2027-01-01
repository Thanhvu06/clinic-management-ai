import { CalendarOff } from 'lucide-react';
import type { PublicClinicClosedDay } from '../../api/closedDaysApi';
import { formatDateOnly } from '../../utils/formatters';
import styles from './UpcomingClosedDaysNote.module.css';

interface UpcomingClosedDaysNoteProps {
    days: PublicClinicClosedDay[];
    variant?: 'block' | 'inline';
}

interface ClosedDayGroup {
    startDate: string;
    endDate: string;
    startYear: number;
    endYear: number;
    reason: string;
    dayCount: number;
}

function parseIsoDateParts(iso: string): { year: number; epochDay: number } | null {
    const match = /^(\d{4})-(\d{2})-(\d{2})/.exec(iso);
    if (!match) return null;
    const year = Number(match[1]);
    const month = Number(match[2]);
    const day = Number(match[3]);
    return { year, epochDay: Math.floor(Date.UTC(year, month - 1, day) / 86_400_000) };
}

function formatGroup(group: ClosedDayGroup): string {
    if (group.startDate === group.endDate) {
        return `${formatDateOnly(group.startDate)} (${group.reason})`;
    }
    const startLabel = group.startYear === group.endYear
        ? formatDateOnly(group.startDate).slice(0, 5)
        : formatDateOnly(group.startDate);
    return `${startLabel} – ${formatDateOnly(group.endDate)} (${group.reason})`;
}

export function formatUpcomingClosedDays(days: PublicClinicClosedDay[]): string {
    const sorted = [...days].sort((a, b) => a.closedDate.localeCompare(b.closedDate));
    const groups: ClosedDayGroup[] = [];
    let prevEpochDay: number | null = null;

    for (const day of sorted) {
        const reason = day.reason.trim();
        const parsed = parseIsoDateParts(day.closedDate);
        const last = groups[groups.length - 1];

        if (
            last &&
            parsed &&
            prevEpochDay !== null &&
            parsed.epochDay === prevEpochDay + 1 &&
            last.reason === reason
        ) {
            last.endDate = day.closedDate;
            last.endYear = parsed.year;
            last.dayCount += 1;
            prevEpochDay = parsed.epochDay;
            continue;
        }

        groups.push({
            startDate: day.closedDate,
            endDate: day.closedDate,
            startYear: parsed?.year ?? 0,
            endYear: parsed?.year ?? 0,
            reason,
            dayCount: 1,
        });
        prevEpochDay = parsed?.epochDay ?? null;
    }

    if (groups.length <= 2) {
        return groups.map(formatGroup).join(', ');
    }

    const visible = groups.slice(0, 2).map(formatGroup).join(', ');
    const remainingDays = groups.slice(2).reduce((sum, group) => sum + group.dayCount, 0);
    return `${visible} và ${remainingDays} ngày khác`;
}

export function UpcomingClosedDaysNote({ days, variant = 'block' }: UpcomingClosedDaysNoteProps) {
    if (!days.length) return null;
    const text = `Ngày nghỉ sắp tới: ${formatUpcomingClosedDays(days)}`;
    if (variant === 'inline') {
        return (
            <span className={styles.inline} role="status">
                <CalendarOff size={14} aria-hidden="true" className={styles.inlineIcon} />
                <span>{text}</span>
            </span>
        );
    }
    return (
        <p className={styles.block} role="status">
            <CalendarOff size={15} aria-hidden="true" className={styles.icon} />
            <span>{text}</span>
        </p>
    );
}
