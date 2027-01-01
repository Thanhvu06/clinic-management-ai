import { cleanup, fireEvent, render as renderPage, screen, waitFor, within } from '@testing-library/react';
import { ConfigProvider } from 'antd';
import type { ReactNode } from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import axiosClient from '../api/axiosClient';
import { AdminWorkSchedules } from '../pages/admin/AdminWorkSchedules';

const dialog = vi.hoisted(() => ({ showAlert: vi.fn(), showConfirm: vi.fn() }));
vi.mock('../api/axiosClient', () => ({
    default: { get: vi.fn(), post: vi.fn(), put: vi.fn(), patch: vi.fn(), delete: vi.fn() },
}));
vi.mock('../contexts/DialogContext', () => ({ useDialog: () => dialog }));

const get = vi.mocked(axiosClient.get);
const post = vi.mocked(axiosClient.post);
const del = vi.mocked(axiosClient.delete);
const render = (ui: ReactNode) => renderPage(<ConfigProvider theme={{ token: { motion: false } }}>{ui}</ConfigProvider>);

const sampleClosedDays = [
    {
        id: 11,
        closedDate: '2027-04-30',
        reason: 'Ngày Giải phóng miền Nam',
        createdByUserId: 'admin-1',
        createdByName: 'Nguyễn Hoàng Phúc',
        createdAtUtc: '2027-01-11T02:00:00Z',
        affectedAppointmentsCount: 1,
    },
];

const sampleAffected = [
    {
        id: 501,
        appointmentCode: 'APT-0501',
        date: '2027-04-30',
        startTime: '09:00:00',
        endTime: '09:30:00',
        patientName: 'Nguyễn Đình Thành',
        doctorName: 'Nguyễn Minh Khải',
        specialtyName: 'Nội tổng quát',
        status: 'Confirmed',
        hasPendingChangeRequest: false,
    },
];

beforeEach(() => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(new Date('2027-01-11T09:00:00+07:00'));
    vi.resetAllMocks();
    dialog.showConfirm.mockImplementation((_message: string, callback: () => void) => callback());
    get.mockImplementation(async (url: string) => {
        if (url.startsWith('/admin/doctors?')) return { success: true, data: { items: [{ id: 1, fullName: 'Bác sĩ Minh' }], totalItems: 1 } };
        if (url === '/admin/closed-days') return { success: true, data: sampleClosedDays };
        if (url === '/admin/closed-days/11/affected-appointments') return { success: true, data: sampleAffected };
        return { success: true, data: [] };
    });
});

afterEach(() => {
    cleanup();
    vi.useRealTimers();
});

describe('AdminClosedDaysSection in AdminWorkSchedules', () => {
    it('renders upcoming closed days and lets admin delete a closed day', async () => {
        del.mockResolvedValue({ success: true } as never);
        render(<AdminWorkSchedules />);

        expect(await screen.findByText('30/04/2027')).toBeInTheDocument();
        expect(screen.getByText('Ngày Giải phóng miền Nam')).toBeInTheDocument();
        expect(screen.getByText('1 lịch hẹn')).toBeInTheDocument();

        fireEvent.click(screen.getByRole('button', { name: 'Xóa' }));
        await waitFor(() => expect(del).toHaveBeenCalledWith('/admin/closed-days/11'));
    });

    it('shows fixed solar holiday suggestions with note and saves only after admin selects them', async () => {
        post.mockResolvedValue({
            success: true,
            data: { saved: true, requiresConfirmation: false, affectedAppointmentsCount: 0, affectedAppointments: [], createdDays: [], message: 'Đã thêm 2 ngày nghỉ phòng khám.' },
        } as never);
        render(<AdminWorkSchedules />);
        await screen.findByText('30/04/2027');

        fireEvent.click(screen.getByRole('button', { name: 'Gợi ý ngày lễ' }));
        const modal = await screen.findByRole('dialog');
        expect(within(modal).getByText(/01\/01\/2027/)).toBeInTheDocument();
        expect(within(modal).getByText(/30\/04\/2027/)).toBeInTheDocument();
        expect(within(modal).getByText(/01\/05\/2027/)).toBeInTheDocument();
        expect(within(modal).getByText(/02\/09\/2027/)).toBeInTheDocument();
        expect(within(modal).getByText(/Tết Nguyên đán, Giỗ Tổ và ngày nghỉ bù/)).toBeInTheDocument();

        // Save button disabled until at least one holiday is checked; does NOT auto-add.
        const saveBtn = within(modal).getByRole('button', { name: 'Lưu ngày lễ đã chọn' });
        expect(saveBtn).toBeDisabled();
        expect(post).not.toHaveBeenCalled();

        fireEvent.click(within(modal).getByRole('checkbox', { name: /01\/05\/2027/ }));
        fireEvent.click(within(modal).getByRole('checkbox', { name: /02\/09\/2027/ }));
        fireEvent.click(saveBtn);

        await waitFor(() => expect(post).toHaveBeenCalledWith('/admin/closed-days', {
            items: [
                { closedDate: '2027-05-01', reason: 'Ngày Quốc tế Lao động' },
                { closedDate: '2027-09-02', reason: 'Ngày Quốc khánh' },
            ],
            confirmAffectedAppointments: false,
        }));
    });

    it('requires confirmation when adding a closed day with affected appointments and opens staff resolution panel', async () => {
        post
            .mockResolvedValueOnce({
                success: true,
                data: {
                    saved: false,
                    requiresConfirmation: true,
                    affectedAppointmentsCount: 1,
                    affectedAppointments: sampleAffected,
                    createdDays: [],
                    message: 'Có 1 lịch hẹn đang hoạt động.',
                },
            } as never)
            .mockResolvedValueOnce({
                success: true,
                data: {
                    saved: true,
                    requiresConfirmation: false,
                    affectedAppointmentsCount: 1,
                    affectedAppointments: sampleAffected,
                    createdDays: [{ ...sampleClosedDays[0], id: 22, closedDate: '2027-05-01', reason: 'Nghỉ lễ' }],
                    message: 'Đã thêm ngày nghỉ 01/05/2027.',
                },
            } as never);

        render(<AdminWorkSchedules />);
        await screen.findByText('30/04/2027');

        fireEvent.click(screen.getByRole('button', { name: 'Thêm ngày nghỉ' }));
        const dialogEl = await screen.findByRole('dialog');
        const fromInput = within(dialogEl).getByLabelText('Từ ngày (*)');
        fireEvent.change(fromInput, { target: { value: '01/05/2027' } });
        fireEvent.blur(fromInput);
        fireEvent.change(within(dialogEl).getByLabelText('Lý do nghỉ (*)'), { target: { value: 'Nghỉ lễ' } });
        fireEvent.click(within(dialogEl).getByRole('button', { name: 'Lưu ngày nghỉ' }));

        expect(await screen.findByText(/Có 1 lịch hẹn bị ảnh hưởng — hệ thống không tự hủy lịch/)).toBeInTheDocument();
        expect(screen.getByText(/APT-0501/)).toBeInTheDocument();

        fireEvent.click(screen.getByRole('button', { name: 'Xác nhận lưu ngày nghỉ' }));
        await waitFor(() => expect(post).toHaveBeenLastCalledWith('/admin/closed-days', {
            fromDate: '2027-05-01',
            toDate: '2027-05-01',
            reason: 'Nghỉ lễ',
            confirmAffectedAppointments: true,
        }));

        // Resolution modal opens with reschedule & cancel buttons for staff
        expect(await screen.findByText('Lịch hẹn cần nhân viên xử lý')).toBeInTheDocument();
        fireEvent.click(screen.getByRole('button', { name: 'Hủy lịch' }));
        expect(await screen.findByLabelText('Lý do hủy')).toHaveValue('Phòng khám nghỉ');
    });

    it('rejects ranges over 15 days before calling API', async () => {
        render(<AdminWorkSchedules />);
        await screen.findByText('30/04/2027');

        fireEvent.click(screen.getByRole('button', { name: 'Thêm ngày nghỉ' }));
        const dialogEl = await screen.findByRole('dialog');
        const fromInput = within(dialogEl).getByLabelText('Từ ngày (*)');
        const toInput = within(dialogEl).getByLabelText('Đến ngày (tùy chọn, tối đa 15 ngày)');
        fireEvent.change(fromInput, { target: { value: '01/05/2027' } });
        fireEvent.blur(fromInput);
        fireEvent.change(toInput, { target: { value: '20/05/2027' } });
        fireEvent.blur(toInput);
        fireEvent.change(within(dialogEl).getByLabelText('Lý do nghỉ (*)'), { target: { value: 'Nghỉ dài ngày' } });
        fireEvent.click(within(dialogEl).getByRole('button', { name: 'Lưu ngày nghỉ' }));

        expect(await screen.findByText('Khoảng ngày nghỉ tối đa 15 ngày mỗi lần.')).toBeInTheDocument();
        expect(post).not.toHaveBeenCalled();
    });
});
