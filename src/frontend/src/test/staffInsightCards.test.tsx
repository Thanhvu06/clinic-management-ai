import { render, screen, within } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { StaffLookupCard } from '../components/copilot/StaffLookupCard';

vi.mock('../api/aiCopilotApi', () => ({ sendRoleCopilotMessage: vi.fn() }));

describe('Doctor period stats card', () => {
    it('shows every status, including zero, with the previous period and the comparison table', () => {
        render(<StaffLookupCard data={{
            summary: 'Tổng 5 ca · Đã khám xong 3 · Vắng mặt 1 · Đã hủy 0 · Đang khám 1. Thời gian khám trung bình 15 phút.',
            metrics: [
                { label: 'Đã khám xong', value: '3', hint: 'Kỳ trước 1 · +2' },
                { label: 'Vắng mặt', value: '1', hint: 'Kỳ trước 0 · +1' },
                { label: 'Đã hủy', value: '0', hint: 'Kỳ trước 1 · −1' },
                { label: 'Đang khám', value: '1', hint: 'Kỳ trước 0 · +1' },
            ],
            tables: [
                { title: 'So với kỳ trước (01/02/2019 – 28/02/2019)', columns: ['Chỉ số', 'Kỳ này', 'Kỳ trước', 'Chênh lệch', 'Thay đổi (%)'],
                    rows: [{ cells: ['Tổng ca', '5', '2', '+3', '+150%'] }, { cells: ['Thời gian khám trung bình', '15 phút', 'Chưa có dữ liệu', '—', '—'] }] },
                { title: 'Top 5 chẩn đoán', columns: ['Chẩn đoán', 'Số ca'], rows: [{ cells: ['J06 · Viêm họng cấp', '2'] }] },
                { title: 'Top 5 thuốc đã kê', columns: ['Thuốc', 'Số đơn', 'Tổng số lượng'], rows: [] },
            ],
        }} />);
        const metrics = screen.getByRole('group', { name: 'Số liệu chính' });
        expect(within(metrics).getAllByText(/^(Đã khám xong|Vắng mặt|Đã hủy|Đang khám)$/)).toHaveLength(4);
        const cancelled = within(metrics).getByText('Đã hủy').parentElement!;
        expect(cancelled).toHaveTextContent('0');
        expect(cancelled).toHaveTextContent('Kỳ trước 1 · −1');
        const compared = screen.getByRole('table', { name: 'So với kỳ trước (01/02/2019 – 28/02/2019)' });
        expect(within(compared).getByRole('row', { name: 'Tổng ca 5 2 +3 +150%' })).toBeInTheDocument();
        expect(screen.getByRole('table', { name: 'Top 5 chẩn đoán' })).toHaveTextContent('J06 · Viêm họng cấp');
        expect(screen.getByText('Không có dữ liệu trong mục này.')).toBeInTheDocument();
    });
});

describe('Operational suggestions card', () => {
    it('lists each suggestion with its evidence and the rules that lack data', () => {
        render(<StaffLookupCard data={{
            summary: '2 gợi ý cần xem trong kỳ, mỗi gợi ý kèm số liệu làm căn cứ.',
            tables: [
                { title: 'Gợi ý vận hành', columns: ['Nhóm', 'Gợi ý', 'Căn cứ số liệu'], rows: [
                    { cells: ['Khoa quá tải', 'Mở thêm ca hoặc điều phối bác sĩ cho Nhi.', 'Đã lấp 9/10 khung giờ (90%).'] },
                    { cells: ['Thuốc sắp hết', 'Lập phiếu nhập cho các thuốc đã chạm mức đặt lại.', '1 thuốc ở mức đặt lại hoặc thấp hơn: Paracetamol còn 2/10 viên.'] },
                ] },
                { title: 'Chưa đủ dữ liệu', columns: ['Nhóm', 'Lý do'], rows: [
                    { cells: ['Vắng mặt theo khoa, khung giờ', 'Cần ít nhất 20 lịch đã đến giờ, kỳ này có 4.'] },
                ] },
            ],
        }} />);
        const suggestions = screen.getByRole('table', { name: 'Gợi ý vận hành' });
        expect(within(suggestions).getByRole('row', { name: /Khoa quá tải.*Đã lấp 9\/10 khung giờ \(90%\)/ })).toBeInTheDocument();
        expect(within(suggestions).getByText(/Paracetamol còn 2\/10 viên/)).toBeInTheDocument();
        expect(screen.getByRole('table', { name: 'Chưa đủ dữ liệu' })).toHaveTextContent('kỳ này có 4');
        expect(screen.queryByRole('group', { name: 'Số liệu chính' })).not.toBeInTheDocument();
    });
});

describe('Unanswered questions card', () => {
    it('links to the admin page for the same period and drops routes outside the allow list', () => {
        render(<StaffLookupCard data={{
            summary: '5 lượt chưa trả lời được, gộp thành 2 nhóm câu · Không hiểu 1 · Không hỗ trợ 3 · Lỗi 1.',
            tables: [{ title: 'Nhóm câu hỏi gặp nhiều nhất', columns: ['Câu hỏi (đã che)', 'Số lần', 'Loại', 'Vai trò', 'Nhóm ý định'],
                rows: [{ cells: ['Bảng lương của [TÊN]?', '3', 'Không hỗ trợ', 'Bác sĩ', 'Nhân sự, lịch trực'] }] }],
            actions: [
                { label: 'Mở trang câu hỏi chưa trả lời được', route: '/admin/ai-unanswered?fromDate=2026-11-30&toDate=2026-12-06' },
                { label: 'Trang lạ', route: '/admin/ai-unanswered?fromDate=2026-11-30&toDate=2026-12-06&role=x' },
            ],
        }} />);
        expect(screen.getByRole('link', { name: 'Mở trang câu hỏi chưa trả lời được' }))
            .toHaveAttribute('href', '/admin/ai-unanswered?fromDate=2026-11-30&toDate=2026-12-06');
        expect(screen.queryByRole('link', { name: 'Trang lạ' })).not.toBeInTheDocument();
        expect(screen.getByRole('table', { name: 'Nhóm câu hỏi gặp nhiều nhất' })).toHaveTextContent('Bảng lương của [TÊN]?');
    });
});
