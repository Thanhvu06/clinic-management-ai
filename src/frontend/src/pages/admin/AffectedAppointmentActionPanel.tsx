import React, { useEffect, useState } from 'react';
import { Alert, Button, Form, Input, Radio, Space } from 'antd';
import { EmptyState, InlineError, LoadingState } from '../../components/common';
import { DateField } from '../../components/common/DateField';
import { staffAppointmentActionApi, type ReassignDoctorOption, type RescheduleSlotOption } from '../../api/staffAppointmentActionApi';
import { getApiErrorMessage } from '../../utils/apiError';
import { formatDateOnly, toLocalDateString } from '../../utils/formatters';
import styles from './AffectedAppointmentActionPanel.module.css';

export type AffectedAppointmentAction = 'reassign' | 'reschedule' | 'cancel';

export interface ActionableAppointment {
    id: number;
    appointmentCode: string;
    date: string;
    startTime: string;
    endTime: string;
}

type Choice = { value: number, label: string };
type Choices = { status: 'loading' } | { status: 'error', message: string } | { status: 'ready', items: Choice[] };

const titles: Record<AffectedAppointmentAction, string> = {
    reassign: 'Chuyển bác sĩ',
    reschedule: 'Đổi giờ',
    cancel: 'Hủy lịch',
};

const hhmm = (time: string) => time.slice(0, 5);
const toDoctorChoice = (doctor: ReassignDoctorOption): Choice => ({ value: doctor.doctorId, label: doctor.doctorName });
const toSlotChoice = (slot: RescheduleSlotOption): Choice => ({ value: slot.slotId, label: `${hhmm(slot.startTime)}–${hhmm(slot.endTime)} · ${slot.doctorName}` });

interface PanelProps {
    appointment: ActionableAppointment;
    action: AffectedAppointmentAction;
    defaultCancelReason?: string;
    onClose: () => void;
    onDone: (message: string) => void;
    onBusyChange?: (busy: boolean) => void;
}

export const AffectedAppointmentActionPanel: React.FC<PanelProps> = ({ appointment, action, defaultCancelReason = 'Bác sĩ nghỉ', onClose, onDone, onBusyChange }) => {
    const [date, setDate] = useState(appointment.date.slice(0, 10));
    const [choice, setChoice] = useState<number>();
    const [note, setNote] = useState(action === 'cancel' ? defaultCancelReason : '');
    const [submitting, setSubmitting] = useState(false);
    const [error, setError] = useState('');

    const [choices, setChoices] = useState<Choices>({ status: 'loading' });
    const [attempt, setAttempt] = useState(0);
    const appointmentId = appointment.id;

    useEffect(() => {
        if (action === 'cancel' || (action === 'reschedule' && !date)) return;
        const controller = new AbortController();
        const fallback = 'Không thể tải lựa chọn cho lịch hẹn.';
        const request: Promise<{ success: boolean, data?: Choice[] | null, message?: string }> = action === 'reassign'
            ? staffAppointmentActionApi.getReassignOptions(appointmentId, controller.signal)
                .then(res => ({ ...res, data: res.data?.map(toDoctorChoice) }))
            : staffAppointmentActionApi.getRescheduleOptions(appointmentId, date, controller.signal)
                .then(res => ({ ...res, data: res.data?.map(toSlotChoice) }));
        request
            .then(res => {
                if (!controller.signal.aborted)
                    setChoices(res.success && res.data ? { status: 'ready', items: res.data } : { status: 'error', message: res.message || fallback });
            })
            .catch(err => {
                if (!controller.signal.aborted) setChoices({ status: 'error', message: getApiErrorMessage(err, fallback) });
            });
        return () => controller.abort();
    }, [action, appointmentId, date, attempt]);

    const reloadChoices = () => {
        setChoice(undefined);
        setChoices({ status: 'loading' });
        setAttempt(value => value + 1);
    };

    const setBusy = (busy: boolean) => { setSubmitting(busy); onBusyChange?.(busy); };
    const reason = note.trim();
    const canSubmit = !submitting && (action === 'cancel' ? reason.length > 0 : choice !== undefined);

    const submit = async () => {
        if (!canSubmit) return;
        setBusy(true);
        setError('');
        try {
            const res = action === 'reassign' ? await staffAppointmentActionApi.reassign(appointment.id, choice!, reason || undefined)
                : action === 'reschedule' ? await staffAppointmentActionApi.reschedule(appointment.id, choice!, reason || undefined)
                    : await staffAppointmentActionApi.cancel(appointment.id, reason);
            if (!res.success) throw new Error(res.message);
            setBusy(false);
            onDone(`${appointment.appointmentCode}: ${res.message || 'Đã xử lý lịch hẹn.'}`);
        } catch (err) {
            setBusy(false);
            setError(getApiErrorMessage(err, 'Không thể xử lý lịch hẹn. Vui lòng thử lại.'));
            if (action !== 'cancel') reloadChoices();
        }
    };

    const choiceList = (empty: string, label: string) => {
        if (choices.status === 'loading') return <LoadingState message="Đang tải lựa chọn..." />;
        if (choices.status === 'error') return <InlineError message={choices.message} onRetry={reloadChoices} />;
        if (choices.items.length === 0) return <EmptyState title={empty} />;
        return <Radio.Group aria-label={label} className={styles.choices} value={choice} disabled={submitting}
            onChange={event => setChoice(event.target.value)} options={choices.items} />;
    };

    const confirmText = { reassign: ['Xác nhận chuyển', 'Đang chuyển…'], reschedule: ['Xác nhận đổi giờ', 'Đang đổi giờ…'], cancel: ['Xác nhận hủy lịch', 'Đang hủy…'] }[action];
    const slotTime = `${formatDateOnly(appointment.date)} ${hhmm(appointment.startTime)}–${hhmm(appointment.endTime)}`;

    return (
        <section className={styles.panel} aria-label={`${titles[action]} ${appointment.appointmentCode}`}>
            <div className={styles.panelTitle}>{titles[action]} {appointment.appointmentCode} · {slotTime}</div>
            {error && <Alert className={styles.panelError} type="error" showIcon title={error} />}
            <Form layout="vertical" onFinish={submit}>
                {action === 'reassign' && choiceList('Không có bác sĩ cùng chuyên khoa còn trống khung giờ này.', 'Bác sĩ thay thế')}
                {action === 'reschedule' && <>
                    <Form.Item label="Ngày khám mới" htmlFor={`reschedule-date-${appointment.id}`}>
                        <DateField id={`reschedule-date-${appointment.id}`} aria-label="Ngày khám mới" className={styles.dateInput} value={date}
                            min={toLocalDateString()} disabled={submitting} onChange={value => {
                                setDate(value);
                                setChoice(undefined);
                                if (value) setChoices({ status: 'loading' });
                            }} />
                    </Form.Item>
                    {date ? choiceList('Không còn khung giờ trống trong ngày này.', 'Khung giờ mới')
                        : <EmptyState title="Chọn ngày để xem khung giờ trống." />}
                </>}
                <Form.Item label={action === 'cancel' ? 'Lý do hủy' : 'Ghi chú (tùy chọn)'} htmlFor={`action-note-${appointment.id}`}
                    required={action === 'cancel'} className={styles.noteField}>
                    <Input.TextArea id={`action-note-${appointment.id}`} rows={2} maxLength={500} value={note} disabled={submitting}
                        status={action === 'cancel' && !reason ? 'error' : undefined} onChange={event => setNote(event.target.value)} />
                </Form.Item>
                <Space className={styles.panelActions}>
                    <Button disabled={submitting} onClick={onClose}>Đóng</Button>
                    <Button type="primary" danger={action === 'cancel'} htmlType="submit" disabled={!canSubmit}>
                        {submitting ? confirmText[1] : confirmText[0]}
                    </Button>
                </Space>
            </Form>
        </section>
    );
};
