import { readFileSync } from 'node:fs';
import { cleanup, fireEvent, render, screen } from '@testing-library/react';
import { ConfigProvider } from 'antd';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import axiosClient from '../api/axiosClient';
import { DialogProvider } from '../contexts/DialogContext';
import { DoctorLeaveRequests } from '../pages/doctor/DoctorLeaveRequests';

vi.mock('../api/axiosClient', () => ({ default: { get: vi.fn(), post: vi.fn() } }));

const pendingLeave = { id: 7, startDateTime: '2099-11-20T08:15:00', endDateTime: '2099-11-21T17:45:00', reason: 'Hội thảo', status: 'Pending', adminNote: null };

beforeEach(() => {
    vi.resetAllMocks();
    vi.mocked(axiosClient.get).mockResolvedValue({ success: true, data: { items: [], totalItems: 0 } });
});
afterEach(cleanup);

const renderPage = () => render(<ConfigProvider theme={{ token: { motion: false } }}><DialogProvider><DoctorLeaveRequests /></DialogProvider></ConfigProvider>);

async function fillAndSubmit() {
    await screen.findByText('Chưa có yêu cầu nghỉ nào.');
    fireEvent.click(screen.getByRole('button', { name: 'Tạo yêu cầu mới' }));
    for (const [label, value] of [['Từ thời gian', '20/11/2099 08:15'], ['Đến thời gian', '21/11/2099 17:45']]) {
        const input = screen.getByLabelText(label);
        fireEvent.change(input, { target: { value } });
        fireEvent.blur(input);
    }
    fireEvent.change(screen.getByLabelText('Lý do nghỉ'), { target: { value: 'Hội thảo' } });
    fireEvent.click(screen.getByRole('button', { name: 'Gửi yêu cầu' }));
}

describe('Doctor leave form shared UI conventions', () => {
    it('shows the server message from getApiErrorMessage when creating fails', async () => {
        vi.mocked(axiosClient.post).mockRejectedValue({ status: 409, message: 'Khoảng nghỉ trùng với yêu cầu khác.' });
        renderPage();
        await fillAndSubmit();
        expect(await screen.findByText('Khoảng nghỉ trùng với yêu cầu khác.')).toBeInTheDocument();
    }, 15000);

    it('falls back instead of leaking a raw client error message', async () => {
        vi.mocked(axiosClient.post).mockRejectedValue(new Error('Network Error'));
        renderPage();
        await fillAndSubmit();
        expect(await screen.findByText('Có lỗi xảy ra.')).toBeInTheDocument();
        expect(screen.queryByText('Network Error')).toBeNull();
    }, 15000);

    it('locks the submit button with busy text while the request is in flight', async () => {
        let resolvePost: (value: unknown) => void = () => undefined;
        vi.mocked(axiosClient.post).mockReturnValue(new Promise(resolve => { resolvePost = resolve; }));
        renderPage();
        await fillAndSubmit();
        const busy = await screen.findByRole('button', { name: 'Đang gửi...' });
        expect(busy).toBeDisabled();
        expect(busy.querySelector('.ant-btn-loading-icon')).toBeNull();
        resolvePost({ success: true });
        await screen.findByText('Tạo yêu cầu nghỉ thành công.');
    }, 15000);

    it('shows the server message when withdrawing fails', async () => {
        vi.mocked(axiosClient.get).mockResolvedValue({ success: true, data: { items: [pendingLeave], totalItems: 1 } });
        vi.mocked(axiosClient.post).mockRejectedValue({ status: 400, message: 'Yêu cầu đã được duyệt, không thể rút.' });
        renderPage();
        fireEvent.click(await screen.findByRole('button', { name: /Rút yêu cầu/ }));
        fireEvent.click(await screen.findByRole('button', { name: 'Xác nhận' }));
        expect(await screen.findByText('Yêu cầu đã được duyệt, không thể rút.')).toBeInTheDocument();
    }, 15000);

    it('uses no DatePicker or loading button in the leave form', () => {
        const source = readFileSync('src/pages/doctor/DoctorLeaveRequests.tsx', 'utf8');
        expect(source).not.toMatch(/DatePicker/);
        expect(source).not.toMatch(/\sloading=\{/);
        expect(source).not.toMatch(/error\?\.message/);
    });
});
