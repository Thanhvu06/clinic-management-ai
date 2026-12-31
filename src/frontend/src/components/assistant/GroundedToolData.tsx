import type { AiToolExecutionResult } from '../../types/ai';
import { getAppointmentStatusLabel } from '../../utils/appointmentStatusLabels';
import { formatDateOnly } from '../../utils/formatters';
import { formatCopilotClock } from '../copilot/displayFormatters';
import { patientAppointmentRowText } from '../copilot/patientAppointmentRows';
import styles from '../MedicalChatWidget.module.css';

type Row = { key: string; text: string };
type DataRecord = Record<string, unknown>;

const asRecord = (value: unknown): DataRecord => value && typeof value === 'object' ? value as DataRecord : {};
const asRecords = (value: unknown): DataRecord[] => Array.isArray(value) ? value.filter(item => item && typeof item === 'object') as DataRecord[] : [];
const formatMoney = (value: unknown): string => typeof value === 'number' ? `${value.toLocaleString('vi-VN')} VND` : 'Chưa công bố';

function rowsOf(result: AiToolExecutionResult): Row[] {
    const data = asRecord(result.data);
    switch (result.resultType) {
        case 'specialties': return asRecords(result.data).map(item => ({ key: String(item.id), text: String(item.name ?? '') }));
        case 'doctors': return asRecords(result.data).map(item => ({ key: String(item.id), text: `${String(item.academicTitle ?? '')} ${String(item.name ?? '')}`.trim() }));
        case 'available_slots': return asRecords(result.data).map((item, index) => ({ key: String(item.slotId ?? index), text: `${formatDateOnly(String(item.slotDate ?? ''))} · ${formatCopilotClock(item.startTime)} - ${formatCopilotClock(item.endTime)}` }));
        case 'facilities': return asRecords(result.data).map(item => ({ key: String(item.id), text: `${String(item.name ?? '')} · ${String(item.address ?? item.city ?? '')}` }));
        case 'pricing_catalog': return [
            ...asRecords(data.consultation).map(item => ({ key: `c-${String(item.specialtyId)}`, text: `${String(item.specialty ?? '')}: ${formatMoney(item.consultationFee)}` })),
            ...asRecords(data.diagnostics).map(item => ({ key: `d-${String(item.serviceId)}`, text: `${String(item.name ?? '')}: ${formatMoney(item.price)}` }))
        ];
        case 'appointments': return asRecords(data.items).map(item => ({ key: String(item.id ?? item.appointmentId), text: patientAppointmentRowText(item) }));
        case 'appointment_detail': return [{ key: 'detail', text: `${String(data.appointmentCode ?? data.id ?? 'Lịch hẹn')} · ${getAppointmentStatusLabel(String(data.status ?? ''))}` }];
        case 'pending_action': return [{ key: 'pending', text: `Lịch hẹn ${String(data.appointmentCode ?? data.appointmentId ?? '')} · chờ xác nhận` }];
        case 'change_request': return [{ key: 'change', text: data.cancelled === true
            ? `Lịch hẹn ${String(data.appointmentCode ?? data.appointmentId ?? '')} đã được hủy`
            : `Yêu cầu thay đổi #${String(data.changeRequestId ?? '')} đã được tạo` }];
        default: return [];
    }
}

export const hasGroundedRows = (result: AiToolExecutionResult): boolean =>
    result.status === 'completed' && Boolean(result.resultType && result.data) && rowsOf(result).length > 0;

export const GroundedToolData = ({ result }: { result: AiToolExecutionResult }) => {
    if (!hasGroundedRows(result)) return null;
    return <div className={`${styles.dataCard} ${styles.rowList}`} role="list" aria-label="Dữ liệu đã kiểm chứng">
        {rowsOf(result).slice(0, 10).map(row => <div key={row.key} role="listitem">• {row.text}</div>)}
    </div>;
};
