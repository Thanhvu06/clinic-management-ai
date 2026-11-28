import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { sendRoleCopilotMessage } from '../api/aiCopilotApi';
import { StaffLookupCard } from '../components/copilot/StaffLookupCard';
import { classifyStaffTypedIntent } from '../components/copilot/staffTypedIntent';

vi.mock('../api/aiCopilotApi', () => ({
    sendRoleCopilotMessage: vi.fn()
}));

function resultRow(id: number) {
    return {
        cells: ['2026-11-26', `LK${id}`],
        actions: [{ label: 'Mở bàn khám', route: `/doctor/visits/${id}/examination` }]
    };
}

const firstPage = {
    summary: 'Tổng 21 ca · Vắng mặt 2',
    query: 'danh sach benh nhan toi kham ngay 26/11/2026',
    nextPage: 2,
    tables: [{ title: 'Ca khám', columns: ['Ngày', 'Mã'], rows: Array.from({ length: 20 }, (_, index) => resultRow(index + 1)) }]
};

describe('staff lookup results', () => {
    beforeEach(() => { vi.mocked(sendRoleCopilotMessage).mockReset(); });

    it('shows the total, the first 20 rows, local action links and the next page', async () => {
        vi.mocked(sendRoleCopilotMessage).mockResolvedValue({
            cards: [{ type: 'staff_lookup', title: 'Dữ liệu đã kiểm chứng', data: {
                summary: firstPage.summary, tables: [{ ...firstPage.tables[0], rows: [resultRow(21)] }]
            } }]
        } as Awaited<ReturnType<typeof sendRoleCopilotMessage>>);
        render(<StaffLookupCard data={firstPage} />);
        expect(screen.getByText(firstPage.summary)).toBeInTheDocument();
        const table = screen.getByRole('table', { name: 'Ca khám' });
        const rows = (table as HTMLTableElement).tBodies[0].rows;
        expect(rows).toHaveLength(20);
        expect(rows[0].cells[0]).toHaveTextContent('26/11/2026');
        expect(within(rows[0]).getByRole('link', { name: 'Mở bàn khám' })).toHaveAttribute('href', '/doctor/visits/1/examination');
        expect(screen.queryByText('LK21')).not.toBeInTheDocument();

        fireEvent.click(screen.getByRole('button', { name: 'Xem thêm' }));
        expect(await screen.findByText('LK21')).toBeInTheDocument();
        expect(sendRoleCopilotMessage).toHaveBeenCalledWith({ message: firstPage.query, lookupPage: 2 }, expect.any(AbortSignal));
        expect(screen.queryByRole('button', { name: 'Xem thêm' })).not.toBeInTheDocument();
    }, 12000);

    it('keeps the current rows after a page failure and offers a retry', async () => {
        vi.mocked(sendRoleCopilotMessage).mockRejectedValue(new Error('Lỗi kết nối'));
        render(<StaffLookupCard data={firstPage} />);
        fireEvent.click(screen.getByRole('button', { name: 'Xem thêm' }));
        expect(await screen.findByText('Không tải được thêm kết quả')).toBeInTheDocument();
        expect(screen.getByText('LK1')).toBeInTheDocument();
        fireEvent.click(screen.getByRole('button', { name: 'Thử lại' }));
        await waitFor(() => expect(sendRoleCopilotMessage).toHaveBeenCalledTimes(2));
        await screen.findByText('Không tải được thêm kết quả');
    });

    it('lets staff select duplicate names by patient code and omits off-site actions', () => {
        const onChoose = vi.fn();
        render(<StaffLookupCard onChoose={onChoose} data={{
            summary: 'Tìm thấy 2 bệnh nhân',
            tables: [],
            actions: [{ label: 'Mở không hợp lệ', route: '//external.invalid' }],
            choices: [
                { name: 'Vũ Thị Mai', detail: 'BN0001 · Năm sinh 1985', query: 'Tìm lịch hẹn của bệnh nhân BN0001' },
                { name: 'Vũ Thị Mai', detail: 'BN0002 · Năm sinh 1990', query: 'Tìm lịch hẹn của bệnh nhân BN0002' }
            ]
        }} />);
        fireEvent.click(screen.getByRole('button', { name: /BN0002/ }));
        expect(onChoose).toHaveBeenCalledWith('Tìm lịch hẹn của bệnh nhân BN0002');
        expect(screen.queryByRole('link', { name: 'Mở không hợp lệ' })).not.toBeInTheDocument();
    });

    it.each([
        ['Receptionist', 'Lịch hẹn ngày mai khoa Nhi', 'receptionist.upcoming_appointments'],
        ['Receptionist', 'Ngày mai có bao nhiêu lịch hẹn, khoa nào đông nhất', 'receptionist.upcoming_appointments'],
        ['Doctor', 'Tuần này tôi khám bao nhiêu ca, bao nhiêu ca vắng mặt?', 'doctor.my_queue'],
        ['Doctor', 'Ngày mai tôi có lịch khám những ai', 'doctor.today_appointments'],
        ['Admin', 'Doanh thu tháng 11 theo khoa', 'admin.revenue_today'],
        ['Admin', 'Tổng quan tuần này', 'admin.dashboard_metrics']
    ])('sends the full %s question to the server without replacing its filters', (role, message, code) => {
        expect(classifyStaffTypedIntent(role, message, [code])).toBeNull();
    });
});
