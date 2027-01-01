import { CalendarOff } from 'lucide-react';
import type { PublicClinicClosedDay } from '../../api/closedDaysApi';
import { formatDateOnly } from '../../utils/formatters';
import styles from './UpcomingClosedDaysNote.module.css';

interface UpcomingClosedDaysNoteProps {
    days: PublicClinicClosedDay[];
    variant?: 'block' | 'inline';
}

function formatUpcomingClosedDays(days: PublicClinicClosedDay[]): string {
    return days.map(day => `${formatDateOnly(day.closedDate)} (${day.reason})`).join(', ');
}

export function UpcomingClosedDaysNote({ days, variant = 'block' }: UpcomingClosedDaysNoteProps) {
    if (!days.length) return null;
    const text = `Ngày nghỉ sắp tới: ${formatUpcomingClosedDays(days)}`;
    if (variant === 'inline') {
        return (
            <span className={styles.inline} role="status">
                <CalendarOff size={14} aria-hidden="true" />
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
