import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import type { AxiosRequestConfig } from 'axios';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, expect, it, vi } from 'vitest';
import axiosClient from '../api/axiosClient';
import { AdminLeaves } from '../pages/admin/AdminLeaves';

const showConfirm = vi.hoisted(() => vi.fn());
vi.mock('../api/axiosClient', () => ({ default: { get: vi.fn(), post: vi.fn() } }));
vi.mock('../contexts/DialogContext', () => ({ useDialog: () => ({ showConfirm, showAlert: vi.fn(), showToast: vi.fn() }) }));

afterEach(() => { cleanup(); vi.resetAllMocks(); });

const leave = {
    id: 7, doctorName: 'Phạm Văn Hùng', status: 'Pending', reason: 'Hội thảo',
    startDateTime: '2099-12-14T08:00:00', endDateTime: '2099-12-14T12:00:00', affectedAppointmentsCount: 3,
};
const appointment = (id: number, start: string, hasPendingChangeRequest = false) => ({
    id, appointmentCode: `LH${id}`, patientName: `Bệnh nhân ${id}`, date: '2099-12-14',
    startTime: `${start}:00`, endTime: `${start.slice(0, 3)}30:00`, status: 'Confirmed', hasPendingChangeRequest,
});

function mockApi(appointments: () => ReturnType<typeof appointment>[]) {
    vi.mocked(axiosClient.get).mockImplementation(async (url: string, config?: AxiosRequestConfig) => {
        if (url === '/admin/leave-requests/7') return { success: true, data: { ...leave, affectedAppointments: appointments() } };
        if (url.endsWith('/reassign-options')) return { success: true, data: [{ doctorId: 31, doctorName: 'Trần Minh Khoa', slotId: 501 }] };
        if (url.endsWith('/reschedule-options')) return { success: true, data: (config?.params as { date?: string } | undefined)?.date === '2099-12-15'
            ? [{ slotId: 777, doctorId: 30, doctorName: 'Phạm Văn Hùng', slotDate: '2099-12-15', startTime: '14:00:00', endTime: '14:30:00' }] : [] };
        return { success: true, data: { items: url.startsWith('/admin/doctors') ? [] : [leave], totalItems: 1 } };
    });
}

async function openDetail() {
    render(<MemoryRouter><AdminLeaves /></MemoryRouter>);
    fireEvent.click(within(await screen.findByRole('table')).getByRole('button', { name: 'Chi tiết' }));
    const modal = within(screen.getByRole('dialog'));
    return { modal, preview: within(await modal.findByRole('table', { name: 'Lịch hẹn bị ảnh hưởng' })) };
}

it('offers reassign, reschedule and cancel per appointment and links change requests only when one is pending', async () => {
    mockApi(() => [appointment(11, '08:00'), appointment(12, '09:00', true)]);
    const { preview } = await openDetail();

    for (const code of ['LH11', 'LH12']) {
        const row = within(preview.getByRole('cell', { name: code }).closest('tr')!);
        expect(row.getByRole('button', { name: `Chuyển bác sĩ ${code}` })).toBeEnabled();
        expect(row.getByRole('button', { name: `Đổi giờ ${code}` })).toBeEnabled();
        expect(row.getByRole('button', { name: `Hủy lịch ${code}` })).toBeEnabled();
    }
    expect(preview.queryByRole('link', { name: 'Xử lý LH11' })).not.toBeInTheDocument();
    expect(preview.getByRole('link', { name: 'Xử lý LH12' })).toHaveAttribute('href', '/reception/change-requests?appointmentId=12&status=Pending');
});

it('refreshes the affected list after each action and enables approval once none remain', async () => {
    let remaining = [appointment(11, '08:00'), appointment(12, '09:00'), appointment(13, '10:00')];
    mockApi(() => remaining);
    vi.mocked(axiosClient.post).mockImplementation(async (url: string) => {
        const id = Number(url.split('/')[3]);
        remaining = remaining.filter(item => item.id !== id);
        return { success: true, message: 'Đã xử lý.' };
    });
    const { modal, preview } = await openDetail();
    const approve = modal.getByRole('button', { name: 'Duyệt yêu cầu' });
    expect(approve).toBeDisabled();

    fireEvent.click(preview.getByRole('button', { name: 'Chuyển bác sĩ LH11' }));
    const reassign = within(await modal.findByRole('region', { name: /Chuyển bác sĩ LH11/ }));
    fireEvent.click(await reassign.findByRole('radio', { name: 'Trần Minh Khoa' }));
    fireEvent.click(reassign.getByRole('button', { name: 'Xác nhận chuyển' }));
    await waitFor(() => expect(axiosClient.post).toHaveBeenCalledWith('/reception/appointments/11/reassign', { targetDoctorId: 31, note: undefined }));
    expect(await modal.findByText('LH11: Đã xử lý.')).toBeInTheDocument();
    await waitFor(() => expect(modal.queryByRole('cell', { name: 'LH11' })).not.toBeInTheDocument());

    fireEvent.click(modal.getByRole('button', { name: 'Đổi giờ LH12' }));
    const reschedule = within(await modal.findByRole('region', { name: /Đổi giờ LH12/ }));
    expect(await reschedule.findByText('Không còn khung giờ trống trong ngày này.')).toBeInTheDocument();
    const day = reschedule.getByRole('textbox', { name: 'Ngày khám mới' });
    fireEvent.change(day, { target: { value: '15/12/2099' } });
    fireEvent.blur(day);
    fireEvent.click(await reschedule.findByRole('radio', { name: '14:00–14:30 · Phạm Văn Hùng' }));
    fireEvent.click(reschedule.getByRole('button', { name: 'Xác nhận đổi giờ' }));
    await waitFor(() => expect(axiosClient.post).toHaveBeenCalledWith('/reception/appointments/12/reschedule', { slotId: 777, note: undefined }));
    await waitFor(() => expect(modal.queryByRole('cell', { name: 'LH12' })).not.toBeInTheDocument());

    fireEvent.click(modal.getByRole('button', { name: 'Hủy lịch LH13' }));
    const cancel = within(await modal.findByRole('region', { name: /Hủy lịch LH13/ }));
    const reason = cancel.getByRole('textbox', { name: /Lý do hủy/ });
    expect(reason).toHaveValue('Bác sĩ nghỉ');
    fireEvent.change(reason, { target: { value: '  ' } });
    expect(cancel.getByRole('button', { name: 'Xác nhận hủy lịch' })).toBeDisabled();
    fireEvent.change(reason, { target: { value: 'Bác sĩ nghỉ hội thảo' } });
    fireEvent.click(cancel.getByRole('button', { name: 'Xác nhận hủy lịch' }));
    await waitFor(() => expect(axiosClient.post).toHaveBeenCalledWith('/reception/appointments/13/cancel', { reason: 'Bác sĩ nghỉ hội thảo' }));

    expect(await modal.findByText('Không có lịch hẹn bị ảnh hưởng.')).toBeInTheDocument();
    expect(modal.getByRole('button', { name: 'Duyệt yêu cầu' })).toBeEnabled();
});

it('keeps the appointment and shows the server message when an action fails', async () => {
    mockApi(() => [appointment(11, '08:00')]);
    vi.mocked(axiosClient.post).mockRejectedValue({ status: 409, message: 'Khung giờ vừa được đặt bởi người khác, vui lòng chọn khung khác.' });
    const { modal, preview } = await openDetail();

    fireEvent.click(preview.getByRole('button', { name: 'Chuyển bác sĩ LH11' }));
    const reassign = within(await modal.findByRole('region', { name: /Chuyển bác sĩ LH11/ }));
    fireEvent.click(await reassign.findByRole('radio', { name: 'Trần Minh Khoa' }));
    fireEvent.click(reassign.getByRole('button', { name: 'Xác nhận chuyển' }));

    expect(await reassign.findByText('Khung giờ vừa được đặt bởi người khác, vui lòng chọn khung khác.')).toBeInTheDocument();
    expect(modal.getByRole('cell', { name: 'LH11' })).toBeInTheDocument();
    expect(modal.getByRole('button', { name: 'Duyệt yêu cầu' })).toBeDisabled();
});
