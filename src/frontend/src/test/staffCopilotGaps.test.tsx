import { render, screen, within } from '@testing-library/react';
import { expect, it } from 'vitest';
import { StaffLookupCard } from '../components/copilot/StaffLookupCard';
import { copilotCardEmptyMessage, renderCopilotCardData } from '../components/copilot/copilotDataRenderers';
import { classifyStaffTypedIntent } from '../components/copilot/staffTypedIntent';

it.each([
    ['Admin', 'So sánh doanh thu tháng này với tháng trước', 'admin.revenue_this_month'],
    ['Admin', 'Thống kê ca khám đang mở quý này', 'admin.dashboard_metrics'],
    ['Receptionist', 'Lịch chờ xác nhận còn bao nhiêu?', 'receptionist.queue'],
    ['Receptionist', 'Tìm lịch hẹn bệnh nhân Kiểm Thử', 'receptionist.today_appointments'],
    ['Doctor', 'Tóm tắt lịch khám mã LH0012', 'doctor.today_appointments'],
    ['Doctor', 'Hôm kia tôi khám ai?', 'doctor.my_queue'],
])('forwards the full %s question to the server', (role, query, suggestion) => {
    expect(classifyStaffTypedIntent(role, query, [suggestion])).toBeNull();
});

it('renders both revenue periods and their absolute and percentage changes', () => {
    render(<StaffLookupCard data={{
        summary: 'Doanh thu 200.000 ₫ từ 3 giao dịch thành công.',
        tables: [{
            title: 'So sánh doanh thu',
            columns: ['Chỉ số', 'Tháng 6', 'Tháng 5', 'Chênh lệch', 'Thay đổi (%)'],
            rows: [
                { cells: ['Doanh thu', '200.000 ₫', '100.000 ₫', '100.000 ₫', '100%'] },
                { cells: ['Giao dịch', '3', '2', '1', '50%'] },
            ],
        }],
    }} />);
    const table = screen.getByRole('table', { name: 'So sánh doanh thu' });
    expect(within(table).getByRole('columnheader', { name: 'Tháng 5' })).toBeInTheDocument();
    expect(within(table).getByRole('row', { name: /Doanh thu.*200.000.*100.000.*100%/ })).toBeInTheDocument();
    expect(within(table).getByRole('row', { name: 'Giao dịch 3 2 1 50%' })).toBeInTheDocument();
});

it('shows the pending appointment deadline and links to the confirmation screen', () => {
    render(<StaffLookupCard data={{
        summary: 'Có 1 lịch chờ xác nhận.',
        tables: [{
            title: 'Lịch hẹn',
            columns: ['Ngày', 'Mã', 'Trạng thái'],
            rows: [{ cells: ['2026-11-30', 'LH0112', 'Chờ xác nhận · tự hủy lúc 10:30'],
                actions: [{ label: 'Xác nhận', route: '/reception/appointments?appointmentId=12' }] }],
        }],
        actions: [{ label: 'Mở trang xác nhận', route: '/reception/appointments' }],
    }} />);
    expect(screen.getByRole('row', { name: /30\/11\/2026.*LH0112.*tự hủy lúc 10:30/ })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Xác nhận' })).toHaveAttribute('href', '/reception/appointments?appointmentId=12');
    expect(screen.getByRole('link', { name: 'Mở trang xác nhận' })).toHaveAttribute('href', '/reception/appointments');
}, 15000);

it.each<[string, string, string[], string[]]>([
    ['Có 1 lượt khám đang mở.', 'Lượt khám đang mở', ['Mã lượt khám', 'Mở từ', 'Quá giờ'],
        ['LK1298', '28/11/2026 14:40', '9 giờ 10 phút']],
    ['Tất cả lịch hẹn của Bệnh nhân Kiểm Thử', 'Lịch hẹn', ['Ngày', 'Mã'],
        ['2026-11-25', 'LH0153']],
    ['Bệnh nhân Kiểm Thử (LK1298)', 'Sinh hiệu', ['Mạch'],
        ['76 lần/phút']],
    ['Tổng 1 ca · Vắng mặt 0', 'Ca khám', ['Ngày', 'Giờ', 'Mã', 'Bệnh nhân', 'Trạng thái'],
        ['2026-11-27', '09:13', 'LK1298', 'Bệnh nhân Kiểm Thử', 'Đã hoàn tất']],
])('renders %s in the staff card dispatcher', (summary, title, columns, cells) => {
    const card = {
        type: 'staff_lookup', title: 'Dữ liệu đã kiểm chứng',
        data: { summary, tables: [{ title, columns, rows: [{ cells }] }] },
    };
    expect(copilotCardEmptyMessage(card)).toBeNull();
    render(<>{renderCopilotCardData(card)}</>);
    expect(screen.getByText(summary)).toBeInTheDocument();
    const table = screen.getByRole('table', { name: title });
    for (const header of columns) expect(within(table).getByRole('columnheader', { name: header })).toBeInTheDocument();
});
