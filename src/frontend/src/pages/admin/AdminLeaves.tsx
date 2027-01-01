import React, { useState, useEffect, useCallback } from 'react';
import axiosClient from '../../api/axiosClient';
import { getApiErrorMessage } from '../../utils/apiError';
import type { ApiResponse } from '../../types';
import { User, CheckCircle, XCircle, Eye } from 'lucide-react';
import { Alert, Button, Descriptions, Form, Input, Modal, Select, Space, Typography } from 'antd';
import { Link } from 'react-router-dom';
import { formatDateOnly } from '../../utils/formatters';
import { PageHeader, FilterBar, DataTable, Pagination, StatusBadge, EmptyState, LoadingState, InlineError } from '../../components/common';
import styles from './AdminLeaves.module.css';
import { useDialog } from '../../contexts/DialogContext';
import { AffectedAppointmentActionPanel, type AffectedAppointmentAction } from './AffectedAppointmentActionPanel';

interface LeaveRequest {
    id: number;
    doctorId: number;
    doctorName: string;
    startDateTime: string;
    endDateTime: string;
    reason: string;
    status: string;
    adminNote: string | null;
    affectedAppointmentsCount?: number;
    affectedAppointments?: AffectedAppointment[];
}

interface AffectedAppointment {
    id: number;
    appointmentCode: string;
    patientName: string;
    date: string;
    startTime: string;
    endTime: string;
    hasPendingChangeRequest?: boolean;
}

type LeavePreview =
    | { status: 'loading' }
    | { status: 'error', message: string }
    | { status: 'ready', appointments: AffectedAppointment[] };

const actionLabels: Record<AffectedAppointmentAction, string> = { reassign: 'Chuyển bác sĩ', reschedule: 'Đổi giờ', cancel: 'Hủy lịch' };

// Row actions use Typography.Link: antd Button inside table cells makes jsdom role queries take seconds per button.
const ActionTrigger: React.FC<{ label: string, code: string, danger: boolean, disabled: boolean, onTrigger: () => void }> = ({ label, code, danger, disabled, onTrigger }) => {
    const trigger = () => { if (!disabled) onTrigger(); };
    return <Typography.Link role="button" tabIndex={disabled ? -1 : 0} aria-label={`${label} ${code}`} type={danger ? 'danger' : undefined}
        disabled={disabled} onClick={trigger}
        onKeyDown={event => { if (event.key === 'Enter' || event.key === ' ') { event.preventDefault(); trigger(); } }}>{label}</Typography.Link>;
};

const formatLeaveTime = (value: string) => `${formatDateOnly(value)} ${value.slice(11, 16)}`;

export const AdminLeaves: React.FC = () => {
    const { showAlert, showConfirm } = useDialog();
    const [requests, setRequests] = useState<LeaveRequest[]>([]);
    const [loading, setLoading] = useState(true);
    const [loadError, setLoadError] = useState('');
    const [doctorsError, setDoctorsError] = useState('');
    const [doctorsLoading, setDoctorsLoading] = useState(true);
    const [formError, setFormError] = useState('');
    const [formErrorType, setFormErrorType] = useState<'warning' | 'error'>('error');
    const [totalItems, setTotalItems] = useState(0);
    const [page, setPage] = useState(1);
    
    // Filters
    const [statusFilter, setStatusFilter] = useState(() => new URLSearchParams(window.location.search).get('status') === 'Pending' ? 'Pending' : '');
    const [doctors, setDoctors] = useState<any[]>([]);
    const [doctorIdFilter, setDoctorIdFilter] = useState('');

    // Modal
    const [modal, setModal] = useState<{ isOpen: boolean, req: LeaveRequest | null }>({ isOpen: false, req: null });
    const [adminNote, setAdminNote] = useState('');
    const [actionLoading, setActionLoading] = useState(false);
    const [preview, setPreview] = useState<LeavePreview>({ status: 'ready', appointments: [] });
    const [previewAttempt, setPreviewAttempt] = useState(0);
    const [activeAction, setActiveAction] = useState<{ appointmentId: number, action: AffectedAppointmentAction } | null>(null);
    const [actionNotice, setActionNotice] = useState('');
    const [panelBusy, setPanelBusy] = useState(false);
    const modalBusy = actionLoading || panelBusy;
    const previewId = modal.req?.status === 'Pending' && modal.req.affectedAppointmentsCount !== undefined
        ? modal.req.id : undefined;
    const canApprove = preview.status === 'ready' && preview.appointments.length === 0;

    const fetchDoctors = async () => {
        setDoctorsLoading(true);
        setDoctorsError('');
        try {
            const res = await axiosClient.get<any, ApiResponse<any>>('/admin/doctors?isActive=true&pageSize=100');
            if (!res.success || !res.data) throw new Error(res.message || 'Không thể tải danh sách bác sĩ.');
            if (res.success) setDoctors(res.data.items);
        } catch (error) {
            setDoctorsError((error as Error)?.message || 'Không thể tải danh sách bác sĩ.');
        } finally {
            setDoctorsLoading(false);
        }
    };
    useEffect(() => {
        fetchDoctors();
    }, []);

    const fetchRequests = useCallback(async () => {
        setLoading(true);
        setLoadError('');
        try {
            const params = new URLSearchParams({
                page: page.toString(),
                pageSize: '10'
            });
            if (statusFilter) params.append('status', statusFilter);
            if (doctorIdFilter) params.append('doctorId', doctorIdFilter);

            const res = await axiosClient.get<any, ApiResponse<any>>(`/admin/leave-requests?${params.toString()}`);
            if (!res.success || !res.data) throw new Error(res.message || 'Không thể tải yêu cầu nghỉ.');
            if (res.success && res.data) {
                setRequests(res.data.items);
                setTotalItems(res.data.totalItems);
            }
        } catch (error) {
            setLoadError((error as Error)?.message || 'Không thể tải yêu cầu nghỉ.');
        } finally {
            setLoading(false);
        }
    }, [page, statusFilter, doctorIdFilter]);

    useEffect(() => {
        fetchRequests();
    }, [fetchRequests]);

    useEffect(() => {
        if (previewId === undefined) return;
        const controller = new AbortController();
        const fallback = 'Không thể tải lịch hẹn bị ảnh hưởng.';
        async function loadPreview() {
            try {
                const res = await axiosClient.get<unknown, ApiResponse<LeaveRequest>>(
                    `/admin/leave-requests/${previewId}`, { signal: controller.signal });
                if (controller.signal.aborted) return;
                if (!res.success || !res.data?.affectedAppointments) {
                    setPreview({ status: 'error', message: fallback });
                    return;
                }
                const { affectedAppointments } = res.data;
                setPreview({ status: 'ready', appointments: affectedAppointments });
                setRequests(current => current.map(request => request.id === previewId
                    ? { ...request, affectedAppointmentsCount: affectedAppointments.length } : request));
                if (res.data.status !== 'Pending') {
                    setModal(current => current.req?.id === previewId ? { ...current, req: res.data! } : current);
                }
            } catch (error) {
                if (!controller.signal.aborted)
                    setPreview({ status: 'error', message: getApiErrorMessage(error, fallback) });
            }
        }
        void loadPreview();
        return () => controller.abort();
    }, [previewId, previewAttempt]);

    const refreshPreview = () => {
        setPreview({ status: 'loading' });
        setPreviewAttempt(attempt => attempt + 1);
    };

    const openModal = (request: LeaveRequest) => {
        const needsPreview = request.status === 'Pending' && request.affectedAppointmentsCount !== undefined;
        setPreview(needsPreview ? { status: 'loading' } : { status: 'ready', appointments: [] });
        setModal({ isOpen: true, req: request });
        setAdminNote('');
        setFormError('');
        setActiveAction(null);
        setActionNotice('');
    };

    const handleActionDone = (message: string) => {
        setActiveAction(null);
        setActionNotice(message);
        setFormError('');
        refreshPreview();
    };

    const activeAppointment = activeAction && preview.status === 'ready'
        ? preview.appointments.find(appointment => appointment.id === activeAction.appointmentId) : undefined;

    const handleProcess = (action: 'approve' | 'reject') => {
        if (!modal.req || actionLoading || (action === 'approve' && !canApprove)) return;
        const requestId = modal.req.id;
        
        showConfirm(`Bạn có chắc chắn muốn ${action === 'approve' ? 'duyệt' : 'từ chối'} yêu cầu này?`, async () => {
            setActionLoading(true);
            setFormError('');
            setFormErrorType('error');
            try {
                const res = await axiosClient.post<any, ApiResponse<any>>(`/admin/leave-requests/${requestId}/${action}`, {
                    adminNote
                });
                if (res.success) {
                    showAlert(action === 'approve' ? 'Đã duyệt yêu cầu nghỉ.' : 'Đã từ chối yêu cầu nghỉ.', 'Thành công', 'success');
                    setModal({ isOpen: false, req: null });
                    fetchRequests();
                }
            } catch (error: any) {
                if (error?.errorCode === 'LEAVE_HAS_AFFECTED_APPOINTMENTS') {
                    setFormError(getApiErrorMessage(error, error?.message || 'Không thể tải chi tiết lịch hẹn bị ảnh hưởng.'));
                    setFormErrorType('warning');
                    if (previewId !== undefined) refreshPreview();
                } else {
                    setFormError(error?.message || 'Có lỗi xảy ra.');
                    setFormErrorType('error');
                }
            } finally {
                setActionLoading(false);
            }
        }, 'Xác nhận', { tone: action === 'approve' ? 'primary' : 'danger' });
    };

    const getStatusBadge = (status: string) => {
        switch(status) {
            case 'Expired': return <StatusBadge status="Cancelled" label="Hết hạn" />;
            case 'Pending': return <StatusBadge status={status} label="Chờ xử lý" />;
            case 'Approved': return <StatusBadge status={status} label="Đã duyệt" />;
            case 'Rejected': return <StatusBadge status={status} label="Đã từ chối" />;
            case 'Cancelled': return <StatusBadge status={status} label="Đã hủy" />;
            default: return <StatusBadge status={status} />;
        }
    };

    const closeModal = () => { if (!modalBusy) setModal({ isOpen: false, req: null }); };

    return (
        <div className={styles.leavesPage}>
            <PageHeader title="Duyệt nghỉ phép" />
            <FilterBar>
                <Select className={styles.leaveDoctorFilter} aria-label="Bác sĩ" value={doctorIdFilter} loading={doctorsLoading} disabled={!!doctorsError}
                    onChange={value => { setDoctorIdFilter(value); setPage(1); }}
                    options={[{ value: '', label: 'Tất cả bác sĩ' }, ...doctors.map(doctor => ({ value: String(doctor.id), label: doctor.fullName }))]} />
                <Select className={styles.leaveStatusFilter} aria-label="Trạng thái" value={statusFilter}
                    onChange={value => { setStatusFilter(value); setPage(1); }} options={[
                        { value: '', label: 'Tất cả trạng thái' }, { value: 'Pending', label: 'Chờ xử lý' },
                        { value: 'Approved', label: 'Đã duyệt' }, { value: 'Rejected', label: 'Đã từ chối' }, { value: 'Cancelled', label: 'Đã hủy' }
                    ]} />
                {doctorsError && <Alert className={styles.leaveDoctorWarning} type="warning" title={`Danh sách bác sĩ: ${doctorsError}`} showIcon action={<Button size="small" aria-label="Thử lại danh sách bác sĩ" onClick={fetchDoctors}>Thử lại</Button>} />}
            </FilterBar>
            {loading ? <LoadingState /> : loadError ? <InlineError message={loadError} onRetry={fetchRequests} />
                : requests.length === 0 ? <EmptyState title="Không tìm thấy yêu cầu nào." /> : <>
                    <div className={styles.leaveTable}>
                        <DataTable stackOnMobile data={requests} keyExtractor={request => request.id} columns={[
                            { header: 'Bác sĩ', accessor: request => <div className={styles.leaveDoctor}><User size={16} />{request.doctorName}</div> },
                            { header: 'Thời gian nghỉ', accessor: request => <><div>Từ: {formatLeaveTime(request.startDateTime)}</div><div>Đến: {formatLeaveTime(request.endDateTime)}</div></> },
                            { header: 'Trạng thái', accessor: request => getStatusBadge(request.status) },
                            { header: 'Lịch hẹn bị ảnh hưởng', align: 'right', accessor: request => request.status === 'Pending' ? request.affectedAppointmentsCount ?? 0 : '—' },
                            { header: 'Thao tác', align: 'right', accessor: request => <Button size="small" icon={<Eye size={14} />} onClick={() => openModal(request)}>Chi tiết</Button> }
                        ]} />
                    </div>
                    <Pagination page={page} totalPages={Math.ceil(totalItems / 10)} totalRecords={totalItems} onPageChange={setPage} />
                </>}
            {!loading && !loadError && <div className={styles.leaveTotal}>Tổng cộng: {totalItems} yêu cầu</div>}
            <Modal title="Chi tiết yêu cầu nghỉ" open={modal.isOpen} onCancel={closeModal} footer={null} destroyOnHidden width={720}
                mask={{ closable: !modalBusy }} closable={!modalBusy} keyboard={!modalBusy}>
                {modal.req && <>
                    {formError && (formErrorType !== 'warning' || previewId === undefined) && <Alert className={styles.leaveFormError} type={formErrorType} title={formError} showIcon />}
                    <Descriptions column={1} items={[
                        { key: 'doctor', label: 'Bác sĩ', children: <strong>{modal.req.doctorName}</strong> },
                        { key: 'time', label: 'Thời gian', children: <strong>{formatLeaveTime(modal.req.startDateTime)} - {formatLeaveTime(modal.req.endDateTime)}</strong> },
                        { key: 'status', label: 'Trạng thái', children: getStatusBadge(modal.req.status) }
                    ]} />
                    <div className={styles.leaveReasonBox}><span className={styles.leaveNoteLabel}>Lý do xin nghỉ:</span>{modal.req.reason}</div>
                    {modal.req.adminNote && <div className={styles.leaveAdminNoteBox}><span className={styles.leaveNoteLabel}>Ghi chú quản trị:</span>{modal.req.adminNote}</div>}
                    {modal.req.status === 'Pending' ? <>
                        {actionNotice && <Alert className={styles.leaveFormError} type="success" showIcon title={actionNotice} />}
                        {preview.status === 'loading' && <LoadingState message="Đang tải lịch hẹn bị ảnh hưởng..." />}
                        {preview.status === 'error' && <InlineError message={preview.message} onRetry={refreshPreview} />}
                        {preview.status === 'ready' && (preview.appointments.length > 0
                            ? <>
                                <Alert type="warning" showIcon className={styles.leaveFormError}
                                    title={`Có ${preview.appointments.length} lịch hẹn bị ảnh hưởng. Cần giải quyết lịch hẹn trước khi duyệt.`}
                                    action={<Button size="small" onClick={refreshPreview}>Làm mới</Button>} />
                                <div className={styles.leaveTable}>
                                    <DataTable stackOnMobile ariaLabel="Lịch hẹn bị ảnh hưởng" data={preview.appointments} keyExtractor={appointment => appointment.id} columns={[
                                        { header: 'Mã lịch', accessor: appointment => appointment.appointmentCode },
                                        { header: 'Bệnh nhân', accessor: appointment => appointment.patientName },
                                        { header: 'Giờ khám', accessor: appointment => `${formatDateOnly(appointment.date)} ${appointment.startTime.slice(0, 5)}–${appointment.endTime.slice(0, 5)}` },
                                        { header: 'Thao tác', accessor: appointment => <div className={styles.affectedActions}>
                                            {(['reassign', 'reschedule', 'cancel'] as const).map(action => <ActionTrigger key={action}
                                                label={actionLabels[action]} code={appointment.appointmentCode} danger={action === 'cancel'} disabled={modalBusy}
                                                onTrigger={() => { setActionNotice(''); setActiveAction({ appointmentId: appointment.id, action }); }} />)}
                                            {appointment.hasPendingChangeRequest && <Link target="_blank" rel="noopener"
                                                to={`/reception/change-requests?appointmentId=${appointment.id}&status=Pending`}>Xử lý {appointment.appointmentCode}</Link>}
                                        </div> },
                                    ]} />
                                </div>
                                {activeAction && activeAppointment && <AffectedAppointmentActionPanel
                                    key={`${activeAction.appointmentId}-${activeAction.action}`} appointment={activeAppointment}
                                    action={activeAction.action} onClose={() => setActiveAction(null)} onDone={handleActionDone} onBusyChange={setPanelBusy} />}
                            </>
                            : previewId !== undefined && <EmptyState title="Không có lịch hẹn bị ảnh hưởng." />)}
                        <Form layout="vertical">
                            <Form.Item label="Ghi chú xử lý (tùy chọn)" htmlFor="leaveAdminNote">
                                <Input.TextArea id="leaveAdminNote" rows={2} value={adminNote} onChange={e => setAdminNote(e.target.value)} placeholder="Ghi chú thêm về quyết định duyệt/từ chối..." />
                            </Form.Item>
                        </Form>
                        <Space className={styles.leaveActions}>
                            <Button danger icon={<XCircle size={18} />} disabled={modalBusy} onClick={() => handleProcess('reject')}>{actionLoading ? 'Từ chối…' : 'Từ chối'}</Button>
                            <Button type="primary" icon={<CheckCircle size={18} />} disabled={modalBusy || !canApprove} onClick={() => handleProcess('approve')}>{actionLoading ? 'Duyệt yêu cầu…' : 'Duyệt yêu cầu'}</Button>
                        </Space>
                    </> : <div className={styles.leaveActions}><Button disabled={actionLoading} onClick={closeModal}>Đóng</Button></div>}
                </>}
            </Modal>
        </div>
    );
};
