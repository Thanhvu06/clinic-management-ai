import { formatDateOnly } from '../../utils/formatters';
import { getAppointmentStatusLabel } from '../../utils/appointmentStatusLabels';
import { formatCopilotClock } from './displayFormatters';

const text = (value: unknown): string => typeof value === 'string' ? value.trim() : '';

const doctor = (value: unknown): string => {
    const name = text(value);
    return !name || /^(?:BS|ThS|TS|PGS|GS)\.?\s/i.test(name) ? name : `BS. ${name}`;
};

export const patientAppointmentRowText = (item: Record<string, unknown>): string => {
    const date = text(item.appointmentDate) || text(item.slotDate);
    const status = text(item.status);
    const code = text(item.appointmentCode) || (item.id == null ? '' : String(item.id));
    return [
        date ? formatDateOnly(date) : '',
        formatCopilotClock(item.startTime),
        text(item.specialtyName),
        doctor(item.doctorName),
        status ? getAppointmentStatusLabel(status) : '',
        code || 'Lịch hẹn'
    ].filter(Boolean).join(' · ');
};
