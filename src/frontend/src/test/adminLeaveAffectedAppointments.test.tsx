import { cleanup, fireEvent, render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, expect, it, vi } from 'vitest';
import axiosClient from '../api/axiosClient';
import { AdminLeaves } from '../pages/admin/AdminLeaves';

const showConfirm = vi.hoisted(() => vi.fn());
vi.mock('../api/axiosClient', () => ({ default: { get: vi.fn(), post: vi.fn() } }));
vi.mock('../contexts/DialogContext', () => ({ useDialog: () => ({ showConfirm, showAlert: vi.fn() }) }));

afterEach(() => { cleanup(); vi.resetAllMocks(); });

it('previews affected appointments and only enables primary approval after they are resolved', async () => {
    const leave = {
        id: 7, doctorName: 'Bác sĩ kiểm thử', status: 'Pending', reason: 'Việc gia đình',
        startDateTime: '2026-12-14T08:00:00', endDateTime: '2026-12-14T10:00:00', affectedAppointmentsCount: 1,
    };
    const appointment = {
        id: 15, appointmentCode: 'LH15', patientName: 'Bệnh nhân kiểm thử',
        date: '2026-12-14', startTime: '09:00:00', endTime: '09:30:00', hasPendingChangeRequest: true,
    };
    let appointments = [appointment];
    vi.mocked(axiosClient.get).mockImplementation(async url => ({
        success: true,
        data: String(url).endsWith('/7') ? { ...leave, affectedAppointments: appointments }
            : { items: String(url).startsWith('/admin/doctors') ? [] : [leave], totalItems: 1 },
    }));
    render(<MemoryRouter><AdminLeaves /></MemoryRouter>);

    const list = await screen.findByRole('table');
    expect(within(list).getByRole('columnheader', { name: 'Lịch hẹn bị ảnh hưởng' })).toBeInTheDocument();
    expect(within(list).getByRole('cell', { name: '1' })).toBeInTheDocument();
    fireEvent.click(within(list).getByRole('button', { name: 'Chi tiết' }));

    const modal = within(screen.getByRole('dialog'));
    const preview = within(await modal.findByRole('table', { name: 'Lịch hẹn bị ảnh hưởng' }));
    expect(preview.getByRole('cell', { name: 'LH15' })).toBeInTheDocument();
    expect(preview.getByRole('cell', { name: 'Bệnh nhân kiểm thử' })).toBeInTheDocument();
    expect(preview.getByRole('cell', { name: '14/12/2026 09:00–09:30' })).toBeInTheDocument();
    expect(preview.getByRole('link', { name: 'Xử lý LH15' })).toHaveAttribute('href', '/reception/change-requests?appointmentId=15&status=Pending');
    expect(modal.getByText(/Cần giải quyết lịch hẹn trước khi duyệt/)).toBeInTheDocument();
    const approve = modal.getByRole('button', { name: 'Duyệt yêu cầu' });
    expect(approve).toBeDisabled();
    expect(showConfirm).not.toHaveBeenCalled();
    expect(axiosClient.post).not.toHaveBeenCalled();

    appointments = [];
    fireEvent.click(modal.getByRole('button', { name: 'Làm mới' }));
    expect(await modal.findByText('Không có lịch hẹn bị ảnh hưởng.')).toBeInTheDocument();
    expect(within(list).getByRole('cell', { name: '0' })).toBeInTheDocument();
    expect(approve).toBeEnabled();
    fireEvent.click(approve);
    expect(showConfirm).toHaveBeenCalledWith(expect.any(String), expect.any(Function), 'Xác nhận', { tone: 'primary' });
});
