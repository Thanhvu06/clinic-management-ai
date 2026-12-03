import { render, screen, within } from '@testing-library/react';
import { expect, it } from 'vitest';
import { StaffLookupCard } from '../components/copilot/StaffLookupCard';
import { classifyStaffTypedIntent } from '../components/copilot/staffTypedIntent';

it.each([
    ['Admin', 'Còn tuần này thì sao?', 'admin.revenue_this_month'],
    ['Admin', 'Khoa nào đóng góp nhiều nhất?', 'admin.revenue_this_month'],
    ['Admin', 'Tuần sau có bao nhiêu lịch đã xác nhận?', 'admin.dashboard_metrics'],
    ['Receptionist', 'Thứ hai tuần sau có bao nhiêu lịch chờ xác nhận?', 'receptionist.queue'],
    ['Doctor', 'Tháng trước tôi khám bao nhiêu ca?', 'doctor.today_appointments'],
])('sends the %s follow-up "%s" to the server so it can use the conversation', (role, query, suggestion) => {
    expect(classifyStaffTypedIntent(role, query, [suggestion])).toBeNull();
});

it('shows a month-to-date comparison against the same days of last month with the full month as reference', () => {
    render(<StaffLookupCard data={{
        summary: 'Tháng này tính đến 02/12: doanh thu 4.500.000 ₫, giảm 10% so với cùng số ngày kỳ trước (01/11 – 02/11/2026). Kỳ trước chỉ có dữ liệu từ 01/11/2026.',
        tables: [{
            title: 'So sánh doanh thu',
            columns: ['Chỉ số', 'Tháng này tính đến 02/12 (Từ 01/12/2026 đến 02/12/2026)', 'Cùng số ngày kỳ trước (01/11 – 02/11/2026)',
                'Chênh lệch', 'Thay đổi (%)', 'Tham khảo: cả kỳ trước (Từ 01/11/2026 đến 30/11/2026)'],
            rows: [{ cells: ['Doanh thu', '4.500.000 ₫', '5.000.000 ₫', '-500.000 ₫', '-10%', '61.000.000 ₫'] }],
        }],
    }} />);
    const comparison = screen.getByRole('table', { name: 'So sánh doanh thu' });
    expect(within(comparison).getByRole('columnheader', { name: 'Tháng này tính đến 02/12 (Từ 01/12/2026 đến 02/12/2026)' })).toBeInTheDocument();
    expect(within(comparison).getByRole('columnheader', { name: 'Cùng số ngày kỳ trước (01/11 – 02/11/2026)' })).toBeInTheDocument();
    expect(screen.getByText(/Kỳ trước chỉ có dữ liệu từ 01\/11\/2026/)).toBeInTheDocument();
    expect(within(comparison).getByRole('columnheader', { name: 'Tham khảo: cả kỳ trước (Từ 01/11/2026 đến 30/11/2026)' })).toBeInTheDocument();
    expect(within(comparison).getByRole('row', { name: /Doanh thu.*-10%.*61.000.000/ })).toBeInTheDocument();
});

it('shows a doctor metric that cannot be compared without a percentage', () => {
    render(<StaffLookupCard data={{
        summary: 'Tháng 10: 31 ca.',
        tables: [{
            title: 'So với kỳ trước (01/09/2026 – 30/09/2026) · Kỳ trước chỉ có dữ liệu từ 20/09/2026',
            columns: ['Chỉ số', 'Kỳ này', 'Kỳ trước', 'Chênh lệch', 'Thay đổi'],
            rows: [
                { cells: ['Tổng số ca', '31', '9', '+22', '+244%'] },
                { cells: ['Bệnh nhân tái khám', '12', '0', '—', 'Không so sánh được'] },
            ],
        }],
    }} />);
    expect(screen.getByRole('row', { name: 'Bệnh nhân tái khám 12 0 — Không so sánh được' })).toBeInTheDocument();
});
