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
    fromDate: '2026-11-26', toDate: '2026-12-02', total: 4, unclear: 0, unsupported: 1, error: 0, missingInfo: 3,
    groups: [
        { question: 'Phòng khám có chỗ gửi xe máy qua đêm không?', count: 3, roles: ['Patient'], outcomes: ['MissingInfo'],
            intentGroup: 'Thông tin phòng khám', lastSeenAtUtc: '2026-12-02T02:00:00Z' },
        { question: 'Tỷ giá đô la hôm nay?', count: 1, roles: ['Patient'], outcomes: ['Unsupported'], intentGroup: 'Khác', lastSeenAtUtc: '2026-12-01T02:00:00Z' },
    ],
};

beforeEach(() => {
    vi.clearAllMocks();
    mocks.report.mockResolvedValue({ success: true, message: 'Success', data: report });
});
afterEach(() => cleanup());

describe('Admin unanswered questions: missing information', () => {
    it('labels knowledge gaps as "Thiếu thông tin", counts them and filters by that type', async () => {
        render(<ConfigProvider theme={{ token: { motion: false } }}><MemoryRouter initialEntries={['/admin/ai-unanswered?fromDate=2026-11-26&toDate=2026-12-02']}><Routes>
            <Route path="/admin/ai-unanswered" element={<AdminAiUnanswered />} />
        </Routes></MemoryRouter></ConfigProvider>);
        const table = await screen.findByRole('table', { name: 'Nhóm câu hỏi chưa trả lời được' });
        expect(within(table).getByText('Phòng khám có chỗ gửi xe máy qua đêm không?').closest('tr')).toHaveTextContent('Thiếu thông tin');
        const metrics = screen.getByRole('group', { name: 'Tổng hợp theo loại' });
        expect(within(metrics).getByText('Thiếu thông tin').parentElement).toHaveTextContent('3');

        fireEvent.mouseDown(screen.getByRole('combobox', { name: 'Loại' }));
        fireEvent.click(await screen.findByTitle('Thiếu thông tin'));
        fireEvent.click(screen.getByRole('button', { name: 'Xem' }));
        await waitFor(() => expect(mocks.report).toHaveBeenLastCalledWith({ fromDate: '2026-11-26', toDate: '2026-12-02', role: '', outcome: 'MissingInfo' }));
    });
});
