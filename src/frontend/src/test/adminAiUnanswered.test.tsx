import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { ConfigProvider } from 'antd';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { AdminAiUnanswered } from '../pages/admin/AdminAiUnanswered';
import type { UnansweredReport } from '../api/aiUnansweredApi';
import '../theme/browserCompat';

const mocks = vi.hoisted(() => ({ report: vi.fn(), exportCsv: vi.fn() }));
vi.mock('../api/aiUnansweredApi', () => ({ aiUnansweredApi: { report: mocks.report, exportCsv: mocks.exportCsv } }));

const report: UnansweredReport = {
    fromDate: '2026-11-30', toDate: '2026-12-06', total: 5, unclear: 1, unsupported: 3, error: 1,
    groups: [
        { question: 'Bảng lương của [TÊN] tuần này?', count: 3, roles: ['Doctor', 'Receptionist'], outcomes: ['Unsupported'],
            intentGroup: 'Nhân sự, lịch trực', lastSeenAtUtc: '2026-12-02T03:15:00Z' },
        { question: 'Gọi [SĐT] giúp tôi', count: 2, roles: ['Patient'], outcomes: ['Unclear', 'Error'], intentGroup: 'Khác', lastSeenAtUtc: '2026-12-01T01:00:00Z' },
    ],
};
const ok = <T,>(data: T) => ({ success: true, message: 'Success', data });

function mount(path = '/admin/ai-unanswered?fromDate=2026-11-30&toDate=2026-12-06') {
    return render(<ConfigProvider theme={{ token: { motion: false } }}><MemoryRouter initialEntries={[path]}><Routes>
        <Route path="/admin/ai-unanswered" element={<AdminAiUnanswered />} />
    </Routes></MemoryRouter></ConfigProvider>);
}

beforeEach(() => {
    vi.clearAllMocks();
    mocks.report.mockResolvedValue(ok(report));
});
afterEach(() => cleanup());

describe('Admin unanswered questions page', () => {
    it('opens on the range from the assistant link and groups masked questions with counts', async () => {
        mount();
        const table = await screen.findByRole('table', { name: 'Nhóm câu hỏi chưa trả lời được' });
        expect(mocks.report).toHaveBeenCalledWith({ fromDate: '2026-11-30', toDate: '2026-12-06', role: '', outcome: '' });
        expect(screen.getByLabelText('Từ ngày')).toHaveValue('2026-11-30');
        expect(screen.getByText('Từ 30/11/2026 đến 06/12/2026 · Dữ liệu cá nhân đã được che, tự xóa sau 90 ngày')).toBeInTheDocument();
        const first = within(table).getByText('Bảng lương của [TÊN] tuần này?').closest('tr')!;
        expect(first).toHaveTextContent('3');
        expect(first).toHaveTextContent('Không hỗ trợ');
        expect(first).toHaveTextContent('Bác sĩ, Lễ tân');
        expect(within(table).getByText('Gọi [SĐT] giúp tôi').closest('tr')).toHaveTextContent('Không hiểu, Lỗi');
        const metrics = screen.getByRole('group', { name: 'Tổng hợp theo loại' });
        expect(within(metrics).getByText('Tổng lượt').parentElement).toHaveTextContent('5');
        expect(within(metrics).getByText('Nhóm câu').parentElement).toHaveTextContent('2');
    });

    it('filters by role and outcome and rejects an inverted range without calling the API', async () => {
        mount();
        await screen.findByRole('table', { name: 'Nhóm câu hỏi chưa trả lời được' });
        fireEvent.change(screen.getByLabelText('Từ ngày'), { target: { value: '2026-12-07' } });
        fireEvent.click(screen.getByRole('button', { name: 'Xem' }));
        expect(screen.getByRole('alert')).toHaveTextContent('Từ ngày phải trước hoặc bằng đến ngày.');
        expect(mocks.report).toHaveBeenCalledTimes(1);

        fireEvent.change(screen.getByLabelText('Từ ngày'), { target: { value: '2026-12-01' } });
        fireEvent.mouseDown(screen.getByRole('combobox', { name: 'Loại' }));
        fireEvent.click(await screen.findByTitle('Lỗi'));
        fireEvent.click(screen.getByRole('button', { name: 'Xem' }));
        await waitFor(() => expect(mocks.report).toHaveBeenLastCalledWith({ fromDate: '2026-12-01', toDate: '2026-12-06', role: '', outcome: 'Error' }));
    });

    it('keeps loading, error with retry and empty states apart', async () => {
        mocks.report.mockRejectedValueOnce(new Error('Máy chủ bận'));
        mount();
        expect(screen.getByText('Đang tải câu hỏi chưa trả lời được...')).toBeInTheDocument();
        expect(await screen.findByText('Không tải được danh sách')).toBeInTheDocument();
        mocks.report.mockResolvedValueOnce(ok({ ...report, total: 0, unclear: 0, unsupported: 0, error: 0, groups: [] }));
        fireEvent.click(screen.getByRole('button', { name: 'Thử lại' }));
        expect(await screen.findByText('Không có câu hỏi nào chưa trả lời được trong kỳ này.')).toBeInTheDocument();
        expect(screen.getByRole('button', { name: /Xuất CSV/ })).toBeDisabled();
    });

    it('exports the current filter as a CSV download and shows the busy label', async () => {
        let finish!: (blob: Blob) => void;
        mocks.exportCsv.mockReturnValue(new Promise<Blob>(resolve => { finish = resolve; }));
        const createUrl = vi.fn(() => 'blob:csv');
        const revokeUrl = vi.fn();
        Object.assign(URL, { createObjectURL: createUrl, revokeObjectURL: revokeUrl });
        const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => undefined);
        mount();
        await screen.findByRole('table', { name: 'Nhóm câu hỏi chưa trả lời được' });
        fireEvent.click(screen.getByRole('button', { name: /Xuất CSV/ }));
        expect(screen.getByRole('button', { name: /Đang xuất…/ })).toBeDisabled();
        finish(new Blob(['csv'], { type: 'text/csv' }));
        await waitFor(() => expect(click).toHaveBeenCalledTimes(1));
        expect(mocks.exportCsv).toHaveBeenCalledWith({ fromDate: '2026-11-30', toDate: '2026-12-06', role: '', outcome: '' });
        expect(revokeUrl).toHaveBeenCalledWith('blob:csv');
        click.mockRestore();
    });
});
