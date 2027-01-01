import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { Alert, Button, Checkbox, Form, Input, Modal, Space, Tag, Typography } from 'antd';
import { CalendarOff, Plus, Sparkles, Trash2 } from 'lucide-react';
import {
    closedDaysApi,
    type ClinicClosedDay,
    type ClosedDayAffectedAppointment,
    type CreateClinicClosedDaysPayload,
} from '../../api/closedDaysApi';
import { DataTable, EmptyState, InlineError, LoadingState } from '../../components/common';
import { DateField } from '../../components/common/DateField';
import { useDialog } from '../../contexts/DialogContext';
import { getApiErrorMessage } from '../../utils/apiError';
import { getAppointmentStatusLabel } from '../../utils/appointmentStatusLabels';
import { formatDateOnly, toLocalDateString } from '../../utils/formatters';
import { AffectedAppointmentActionPanel, type AffectedAppointmentAction } from './AffectedAppointmentActionPanel';
import styles from './AdminClosedDaysSection.module.css';

interface SuggestedHoliday {
    closedDate: string;
    reason: string;
}

const MAX_DAYS_RANGE = 15;
const WEEKDAYS = ['Chủ nhật', 'Thứ 2', 'Thứ 3', 'Thứ 4', 'Thứ 5', 'Thứ 6', 'Thứ 7'];

const buildFixedSolarHolidays = (year: number): SuggestedHoliday[] => [
    { closedDate: `${year}-01-01`, reason: 'Tết Dương lịch' },
    { closedDate: `${year}-04-30`, reason: 'Ngày Giải phóng miền Nam' },
    { closedDate: `${year}-05-01`, reason: 'Ngày Quốc tế Lao động' },
    { closedDate: `${year}-09-02`, reason: 'Ngày Quốc khánh' },
];

const parseLocalDate = (value: string): Date => {
    const [year, month, day] = value.slice(0, 10).split('-').map(Number);
    return new Date(year, month - 1, day);
};

const dayDiffInclusive = (from: string, to: string): number => {
    const a = parseLocalDate(from);
    const b = parseLocalDate(to);
    return Math.round((b.getTime() - a.getTime()) / 86_400_000) + 1;
};

const weekdayLabel = (dateStr: string): string => {
    const date = parseLocalDate(dateStr);
    return Number.isNaN(date.getTime()) ? '' : WEEKDAYS[date.getDay()];
};

const hhmm = (time: string) => time.slice(0, 5);

interface AdminClosedDaysSectionProps {
    suppressError?: boolean;
    reloadSignal?: number;
}

export const AdminClosedDaysSection: React.FC<AdminClosedDaysSectionProps> = ({ suppressError = false, reloadSignal = 0 }) => {
    const { showAlert, showConfirm } = useDialog();
    const today = toLocalDateString();
    const currentYear = Number(today.slice(0, 4)) || new Date().getFullYear();

    const [closedDays, setClosedDays] = useState<ClinicClosedDay[]>([]);
    const [loading, setLoading] = useState(true);
    const [loadError, setLoadError] = useState('');
    const [deletingId, setDeletingId] = useState<number | null>(null);

    // Add modal (single day or range)
    const [addOpen, setAddOpen] = useState(false);
    const [fromDate, setFromDate] = useState(today);
    const [toDate, setToDate] = useState('');
    const [reason, setReason] = useState('');
    const [addError, setAddError] = useState('');
    const [submitting, setSubmitting] = useState(false);

    // Holiday suggestion modal
    const [holidayOpen, setHolidayOpen] = useState(false);
    const [holidayYear, setHolidayYear] = useState(currentYear);
    const [selectedHolidays, setSelectedHolidays] = useState<string[]>([]);
    const [holidayError, setHolidayError] = useState('');

    // Pending confirmation when selected days already have appointments
    const [pendingConfirm, setPendingConfirm] = useState<{
        payload: CreateClinicClosedDaysPayload;
        appointments: ClosedDayAffectedAppointment[];
        message: string;
        source: 'add' | 'holiday';
    } | null>(null);

    // Affected appointments resolution modal (reuses AffectedAppointmentActionPanel)
    const [affectedModal, setAffectedModal] = useState<{
        open: boolean;
        title: string;
        closedDayId?: number;
        loading: boolean;
        error: string;
        appointments: ClosedDayAffectedAppointment[];
    }>({ open: false, title: '', loading: false, error: '', appointments: [] });
    const [activeAction, setActiveAction] = useState<{ appointmentId: number; action: AffectedAppointmentAction } | null>(null);
    const [panelBusy, setPanelBusy] = useState(false);
    const [actionNotice, setActionNotice] = useState('');

    const fetchClosedDays = useCallback(async () => {
        setLoading(true);
        setLoadError('');
        try {
            const res = await closedDaysApi.getAdminClosedDays(false);
            if (!res?.success) throw new Error(res?.message || 'Không thể tải danh sách ngày nghỉ.');
            setClosedDays(Array.isArray(res.data) ? res.data : []);
        } catch (error) {
            setLoadError(getApiErrorMessage(error, 'Không thể tải danh sách ngày nghỉ.'));
        } finally {
            setLoading(false);
        }
    }, []);

    useEffect(() => {
        void fetchClosedDays();
    }, [fetchClosedDays, reloadSignal]);

    const existingDateSet = useMemo(() => new Set(closedDays.map(day => day.closedDate.slice(0, 10))), [closedDays]);
    const suggestedHolidays = useMemo(() => buildFixedSolarHolidays(holidayYear), [holidayYear]);

    const openAddModal = () => {
        setFromDate(today);
        setToDate('');
        setReason('');
        setAddError('');
        setPendingConfirm(null);
        setAddOpen(true);
    };

    const openHolidayModal = () => {
        setHolidayYear(currentYear);
        setSelectedHolidays([]);
        setHolidayError('');
        setPendingConfirm(null);
        setHolidayOpen(true);
    };

    const openAffectedForClosedDay = async (day: ClinicClosedDay) => {
        setActiveAction(null);
        setActionNotice('');
        setAffectedModal({
            open: true,
            title: `Lịch hẹn ảnh hưởng ngày ${formatDateOnly(day.closedDate)}`,
            closedDayId: day.id,
            loading: true,
            error: '',
            appointments: [],
        });
        try {
            const res = await closedDaysApi.getAffectedAppointments(day.id);
            if (!res?.success || !Array.isArray(res.data)) throw new Error(res?.message || 'Không thể tải danh sách lịch hẹn ảnh hưởng.');
            setAffectedModal(prev => ({ ...prev, loading: false, appointments: res.data! }));
        } catch (error) {
            setAffectedModal(prev => ({ ...prev, loading: false, error: getApiErrorMessage(error, 'Không thể tải danh sách lịch hẹn ảnh hưởng.') }));
        }
    };

    const reloadAffectedModal = async () => {
        if (!affectedModal.closedDayId) return;
        setAffectedModal(prev => ({ ...prev, loading: true, error: '' }));
        try {
            const res = await closedDaysApi.getAffectedAppointments(affectedModal.closedDayId);
            if (!res?.success || !Array.isArray(res.data)) throw new Error(res?.message || 'Không thể tải danh sách lịch hẹn ảnh hưởng.');
            setAffectedModal(prev => ({ ...prev, loading: false, appointments: res.data! }));
        } catch (error) {
            setAffectedModal(prev => ({ ...prev, loading: false, error: getApiErrorMessage(error, 'Không thể tải danh sách lịch hẹn ảnh hưởng.') }));
        }
    };

    const submitPayload = async (payload: CreateClinicClosedDaysPayload, source: 'add' | 'holiday') => {
        const setErr = source === 'add' ? setAddError : setHolidayError;
        setErr('');
        setSubmitting(true);
        try {
            const res = await closedDaysApi.createClosedDays(payload);
            if (!res?.success || !res.data) throw new Error(res?.message || 'Không thể lưu ngày nghỉ.');
            if (res.data.requiresConfirmation && !res.data.saved) {
                setPendingConfirm({
                    payload,
                    appointments: res.data.affectedAppointments ?? [],
                    message: res.data.message || `Có ${res.data.affectedAppointmentsCount} lịch hẹn đang hoạt động trong khoảng ngày nghỉ đã chọn.`,
                    source,
                });
                return;
            }
            setPendingConfirm(null);
            if (source === 'add') setAddOpen(false);
            else setHolidayOpen(false);
            showAlert(res.data.message || res.message || 'Đã lưu ngày nghỉ phòng khám.', 'Thành công', 'success');
            await fetchClosedDays();
            if (res.data.affectedAppointmentsCount > 0 && res.data.affectedAppointments.length > 0) {
                const firstCreated = res.data.createdDays[0];
                setActiveAction(null);
                setActionNotice('');
                setAffectedModal({
                    open: true,
                    title: 'Lịch hẹn cần nhân viên xử lý',
                    closedDayId: res.data.createdDays.length === 1 ? firstCreated?.id : undefined,
                    loading: false,
                    error: '',
                    appointments: res.data.affectedAppointments,
                });
            }
        } catch (error) {
            setErr(getApiErrorMessage(error, 'Không thể lưu ngày nghỉ.'));
        } finally {
            setSubmitting(false);
        }
    };

    const handleAddSubmit = async () => {
        setAddError('');
        if (!fromDate) {
            setAddError('Vui lòng chọn ngày nghỉ.');
            return;
        }
        const effectiveTo = toDate || fromDate;
        if (fromDate < today) {
            setAddError('Không thể thêm ngày nghỉ đã qua.');
            return;
        }
        if (effectiveTo < fromDate) {
            setAddError('Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu.');
            return;
        }
        if (dayDiffInclusive(fromDate, effectiveTo) > MAX_DAYS_RANGE) {
            setAddError(`Khoảng ngày nghỉ tối đa ${MAX_DAYS_RANGE} ngày mỗi lần.`);
            return;
        }
        const trimmed = reason.trim();
        if (!trimmed) {
            setAddError('Vui lòng nhập lý do nghỉ.');
            return;
        }
        if (trimmed.length > 200) {
            setAddError('Lý do nghỉ không được vượt quá 200 ký tự.');
            return;
        }
        await submitPayload({
            fromDate,
            toDate: effectiveTo,
            reason: trimmed,
            confirmAffectedAppointments: false,
        }, 'add');
    };

    const handleHolidaySubmit = async () => {
        setHolidayError('');
        const items = suggestedHolidays.filter(h => selectedHolidays.includes(h.closedDate));
        if (items.length === 0) {
            setHolidayError('Vui lòng chọn ít nhất một ngày lễ để lưu.');
            return;
        }
        await submitPayload({ items, confirmAffectedAppointments: false }, 'holiday');
    };

    const handleConfirmAffected = async () => {
        if (!pendingConfirm) return;
        await submitPayload({ ...pendingConfirm.payload, confirmAffectedAppointments: true }, pendingConfirm.source);
    };

    const handleDelete = (day: ClinicClosedDay) => {
        showConfirm(
            `Xóa ngày nghỉ ${formatDateOnly(day.closedDate)} (${day.reason})? Các khung giờ sẵn có của ngày này sẽ mở lại để bệnh nhân đặt khám.`,
            async () => {
                setDeletingId(day.id);
                try {
                    const res = await closedDaysApi.deleteClosedDay(day.id);
                    if (!res?.success) throw new Error(res?.message || 'Không thể xóa ngày nghỉ.');
                    showAlert('Đã xóa ngày nghỉ phòng khám.', 'Thành công', 'success');
                    await fetchClosedDays();
                } catch (error) {
                    showAlert(getApiErrorMessage(error, 'Không thể xóa ngày nghỉ.'), 'Lỗi', 'error');
                } finally {
                    setDeletingId(null);
                }
            }
        );
    };

    const handleActionDone = async (message: string, appointmentId: number) => {
        setActiveAction(null);
        setActionNotice(message);
        if (affectedModal.closedDayId) {
            await reloadAffectedModal();
        } else {
            setAffectedModal(prev => ({ ...prev, appointments: prev.appointments.filter(a => a.id !== appointmentId) }));
        }
        await fetchClosedDays();
    };

    const activeAppointment = activeAction
        ? affectedModal.appointments.find(item => item.id === activeAction.appointmentId)
        : undefined;

    const renderConfirmStep = (errorText: string) => (
        <>
            {errorText && <Alert className={styles.alertSpace} type="error" title={errorText} showIcon />}
            <Alert
                className={styles.alertSpace}
                type="warning"
                showIcon
                title={`Có ${pendingConfirm!.appointments.length} lịch hẹn bị ảnh hưởng — hệ thống không tự hủy lịch`}
                description={pendingConfirm!.message}
            />
            <div className={styles.affectedList}>
                {pendingConfirm!.appointments.map(apt => (
                    <div key={apt.id} className={styles.affectedItem}>
                        <div className={styles.affectedMeta}>
                            <span className={styles.affectedCode}>{apt.appointmentCode} · {formatDateOnly(apt.date)} {hhmm(apt.startTime)}–{hhmm(apt.endTime)}</span>
                            <span className={styles.subText}>{apt.patientName} · BS {apt.doctorName}</span>
                        </div>
                        <Tag>{getAppointmentStatusLabel(apt.status)}</Tag>
                    </div>
                ))}
            </div>
            <div className={styles.modalActions}>
                <Button disabled={submitting} onClick={() => setPendingConfirm(null)}>Quay lại</Button>
                <Button type="primary" disabled={submitting} onClick={handleConfirmAffected}>
                    {submitting ? 'Đang lưu...' : 'Xác nhận lưu ngày nghỉ'}
                </Button>
            </div>
        </>
    );

    return (
        <section className={styles.section} aria-labelledby="clinic-closed-days-title">
            <div className={styles.header}>
                <h2 id="clinic-closed-days-title" className={styles.heading}>Ngày nghỉ phòng khám</h2>
                <div className={styles.headerActions}>
                    <Button icon={<Sparkles size={15} />} onClick={openHolidayModal}>Gợi ý ngày lễ</Button>
                    <Button type="primary" icon={<Plus size={16} />} onClick={openAddModal}>Thêm ngày nghỉ</Button>
                </div>
            </div>

            {loading ? (
                <LoadingState message="Đang tải ngày nghỉ..." />
            ) : loadError ? (
                suppressError ? null : <InlineError message={loadError} onRetry={fetchClosedDays} />
            ) : closedDays.length === 0 ? (
                <EmptyState
                    title="Chưa có ngày nghỉ sắp tới"
                    description="Ngày nghỉ được thiết lập sẽ áp dụng cho toàn bộ phòng khám và chặn đặt lịch mới."
                />
            ) : (
                <div className={styles.tableWrap}>
                    <DataTable
                        stackOnMobile
                        data={closedDays}
                        keyExtractor={day => day.id}
                        columns={[
                            {
                                header: 'Ngày nghỉ',
                                accessor: day => (
                                    <>
                                        <Typography.Text strong>{formatDateOnly(day.closedDate)}</Typography.Text>
                                        <div className={styles.subText}>{weekdayLabel(day.closedDate)}</div>
                                    </>
                                ),
                            },
                            {
                                header: 'Lý do',
                                accessor: day => <span className={styles.reasonCell}>{day.reason}</span>,
                            },
                            {
                                header: 'Lịch hẹn ảnh hưởng',
                                accessor: day => (
                                    day.affectedAppointmentsCount > 0
                                        ? <Tag color="warning">{day.affectedAppointmentsCount} lịch hẹn</Tag>
                                        : <Tag>0 lịch hẹn</Tag>
                                ),
                            },
                            {
                                header: 'Người tạo',
                                accessor: day => (
                                    <>
                                        <div>{day.createdByName}</div>
                                        <div className={styles.subText}>{formatDateOnly(day.createdAtUtc)}</div>
                                    </>
                                ),
                            },
                            {
                                header: 'Thao tác',
                                align: 'right',
                                accessor: day => (
                                    <Space wrap>
                                        {day.affectedAppointmentsCount > 0 && (
                                            <Button size="small" icon={<CalendarOff size={14} />} onClick={() => void openAffectedForClosedDay(day)}>
                                                Xử lý lịch hẹn
                                            </Button>
                                        )}
                                        <Button
                                            size="small"
                                            danger
                                            icon={<Trash2 size={14} />}
                                            disabled={deletingId === day.id}
                                            onClick={() => handleDelete(day)}
                                        >
                                            {deletingId === day.id ? 'Đang xóa...' : 'Xóa'}
                                        </Button>
                                    </Space>
                                ),
                            },
                        ]}
                    />
                </div>
            )}

            <Modal
                title={pendingConfirm?.source === 'add' ? 'Xác nhận lưu ngày nghỉ có lịch hẹn' : 'Thêm ngày nghỉ phòng khám'}
                open={addOpen}
                onCancel={() => { if (!submitting) { setAddOpen(false); setPendingConfirm(null); } }}
                footer={null}
                destroyOnHidden
                mask={{ closable: !submitting }}
                closable={!submitting}
                keyboard={!submitting}
            >
                {pendingConfirm?.source === 'add' ? renderConfirmStep(addError) : (
                    <>
                        {addError && <Alert className={styles.alertSpace} type="error" title={addError} showIcon />}
                        <Form layout="vertical" onFinish={handleAddSubmit}>
                            <div className={styles.dateGrid}>
                                <Form.Item label="Từ ngày (*)" htmlFor="closedDayFrom">
                                    <DateField
                                        id="closedDayFrom"
                                        className={styles.dateInput}
                                        value={fromDate}
                                        min={today}
                                        allowOutOfRange
                                        disabled={submitting}
                                        onChange={value => {
                                            setFromDate(value);
                                            if (toDate && value && toDate < value) setToDate(value);
                                        }}
                                    />
                                </Form.Item>
                                <Form.Item label="Đến ngày (tùy chọn, tối đa 15 ngày)" htmlFor="closedDayTo">
                                    <DateField
                                        id="closedDayTo"
                                        className={styles.dateInput}
                                        value={toDate}
                                        min={fromDate || today}
                                        allowOutOfRange
                                        disabled={submitting}
                                        onChange={setToDate}
                                    />
                                </Form.Item>
                            </div>
                            <Form.Item label="Lý do nghỉ (*)" htmlFor="closedDayReason">
                                <Input
                                    id="closedDayReason"
                                    maxLength={200}
                                    placeholder="Ví dụ: Tết Dương lịch, Bảo trì hệ thống điện..."
                                    value={reason}
                                    disabled={submitting}
                                    onChange={e => setReason(e.target.value)}
                                />
                            </Form.Item>
                            <div className={styles.modalActions}>
                                <Button disabled={submitting} onClick={() => setAddOpen(false)}>Hủy</Button>
                                <Button type="primary" htmlType="submit" disabled={submitting}>
                                    {submitting ? 'Đang lưu...' : 'Lưu ngày nghỉ'}
                                </Button>
                            </div>
                        </Form>
                    </>
                )}
            </Modal>

            <Modal
                title={pendingConfirm?.source === 'holiday' ? 'Xác nhận lưu ngày lễ có lịch hẹn' : 'Gợi ý ngày lễ dương lịch cố định'}
                open={holidayOpen}
                onCancel={() => { if (!submitting) { setHolidayOpen(false); setPendingConfirm(null); } }}
                footer={null}
                destroyOnHidden
                mask={{ closable: !submitting }}
                closable={!submitting}
                keyboard={!submitting}
            >
                {pendingConfirm?.source === 'holiday' ? renderConfirmStep(holidayError) : (
                    <>
                        {holidayError && <Alert className={styles.alertSpace} type="error" title={holidayError} showIcon />}
                        <div className={styles.holidayYearRow}>
                            <label htmlFor="holidayYearInput">Năm áp dụng</label>
                            <Input
                                id="holidayYearInput"
                                type="number"
                                min={currentYear}
                                max={currentYear + 5}
                                className={styles.holidayYearInput}
                                value={String(holidayYear)}
                                disabled={submitting}
                                onChange={e => {
                                    const parsed = Number(e.target.value);
                                    if (Number.isInteger(parsed) && parsed >= 2020 && parsed <= 2100) {
                                        setHolidayYear(parsed);
                                        setSelectedHolidays([]);
                                    }
                                }}
                            />
                        </div>
                        <div className={styles.holidayList}>
                            {suggestedHolidays.map(item => {
                                const isPast = item.closedDate < today;
                                const isExisting = existingDateSet.has(item.closedDate);
                                const disabled = isPast || isExisting || submitting;
                                const checked = selectedHolidays.includes(item.closedDate);
                                return (
                                    <div key={item.closedDate} className={styles.holidayRow}>
                                        <Checkbox
                                            checked={checked}
                                            disabled={disabled}
                                            onChange={e => {
                                                setSelectedHolidays(prev =>
                                                    e.target.checked
                                                        ? [...prev, item.closedDate]
                                                        : prev.filter(d => d !== item.closedDate)
                                                );
                                            }}
                                        >
                                            <strong>{formatDateOnly(item.closedDate)}</strong> · {item.reason}
                                        </Checkbox>
                                        {isExisting ? <Tag>Đã thêm</Tag> : isPast ? <Tag>Đã qua</Tag> : null}
                                    </div>
                                );
                            })}
                        </div>
                        <p className={styles.holidayNote}>
                            Tết Nguyên đán, Giỗ Tổ và ngày nghỉ bù do quản trị viên nhập theo thông báo từng năm.
                        </p>
                        <div className={styles.modalActions}>
                            <Button disabled={submitting} onClick={() => setHolidayOpen(false)}>Đóng</Button>
                            <Button type="primary" disabled={submitting || selectedHolidays.length === 0} onClick={handleHolidaySubmit}>
                                {submitting ? 'Đang lưu...' : 'Lưu ngày lễ đã chọn'}
                            </Button>
                        </div>
                    </>
                )}
            </Modal>

            <Modal
                title={affectedModal.title || 'Lịch hẹn bị ảnh hưởng'}
                open={affectedModal.open}
                onCancel={() => { if (!panelBusy) { setAffectedModal(prev => ({ ...prev, open: false })); setActiveAction(null); } }}
                footer={null}
                width={680}
                destroyOnHidden
                mask={{ closable: !panelBusy }}
                closable={!panelBusy}
                keyboard={!panelBusy}
            >
                {actionNotice && <Alert className={styles.alertSpace} type="success" title={actionNotice} showIcon />}
                {affectedModal.loading ? (
                    <LoadingState message="Đang tải danh sách lịch hẹn..." />
                ) : affectedModal.error ? (
                    <InlineError message={affectedModal.error} onRetry={reloadAffectedModal} />
                ) : affectedModal.appointments.length === 0 ? (
                    <EmptyState title="Không còn lịch hẹn nào cần xử lý cho ngày nghỉ này." />
                ) : (
                    <>
                        <div className={styles.affectedList}>
                            {affectedModal.appointments.map(apt => (
                                <div key={apt.id} className={styles.affectedItem}>
                                    <div className={styles.affectedMeta}>
                                        <span className={styles.affectedCode}>
                                            {apt.appointmentCode} · {formatDateOnly(apt.date)} {hhmm(apt.startTime)}–{hhmm(apt.endTime)}
                                        </span>
                                        <span className={styles.subText}>{apt.patientName} · BS {apt.doctorName}</span>
                                    </div>
                                    <div className={styles.affectedActions}>
                                        <Button
                                            size="small"
                                            disabled={panelBusy}
                                            onClick={() => setActiveAction({ appointmentId: apt.id, action: 'reschedule' })}
                                        >
                                            Đổi giờ
                                        </Button>
                                        <Button
                                            size="small"
                                            danger
                                            disabled={panelBusy}
                                            onClick={() => setActiveAction({ appointmentId: apt.id, action: 'cancel' })}
                                        >
                                            Hủy lịch
                                        </Button>
                                    </div>
                                </div>
                            ))}
                        </div>
                        {activeAppointment && activeAction && (
                            <AffectedAppointmentActionPanel
                                key={`${activeAppointment.id}-${activeAction.action}`}
                                appointment={activeAppointment}
                                action={activeAction.action}
                                defaultCancelReason="Phòng khám nghỉ"
                                onClose={() => setActiveAction(null)}
                                onDone={message => void handleActionDone(message, activeAppointment.id)}
                                onBusyChange={setPanelBusy}
                            />
                        )}
                    </>
                )}
            </Modal>
        </section>
    );
};
