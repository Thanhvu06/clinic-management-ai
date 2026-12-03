import { render, screen } from '@testing-library/react';
import { expect, it } from 'vitest';
import { StaffLookupCard } from '../components/copilot/StaffLookupCard';
import { classifyStaffTypedIntent } from '../components/copilot/staffTypedIntent';

const cases = [
    { role: 'Receptionist', title: 'Chi tiết lịch đã chọn', column: 'Giờ hẹn', value: '07:13',
        questions: ['Người đầu tiên đến mấy giờ?', 'Lịch hẹn thứ hai đứng tên ai?', 'Lịch đó ai đã đặt?'] },
    { role: 'Receptionist', title: 'Lịch chưa tiếp nhận', column: 'Trạng thái', value: 'Đã xác nhận · Quá giờ hẹn',
        questions: ['Hôm nay ai có lịch mà chưa tới?', 'Hôm nay lịch hẹn nào chưa tiếp nhận?', 'Khách đã hẹn hôm nay nào chưa đến quầy?'] },
    { role: 'Doctor', title: 'Ca khám', column: 'Bệnh nhân', value: 'Người bệnh mẫu',
        questions: ['Hôm nay tôi có người bệnh nào phải gặp?', 'Sáng nay tôi có những người bệnh nào?', 'Cho danh sách ca khám chiều nay'] },
    { role: 'Doctor', title: 'Ca được chọn', column: 'Lý do khám', value: 'Lý do được ghi trên lịch',
        questions: ['Ca đầu tiên đến khám vì sao?', 'Bệnh nhân thứ nhất khai triệu chứng gì?', 'Người thứ 1 đến khám vì lý do gì?'] },
    { role: 'Doctor', title: 'Top chẩn đoán', column: 'Chẩn đoán', value: 'Chẩn đoán kiểm thử',
        questions: ['Trong tháng tôi chẩn đoán nhóm bệnh nào nhiều nhất?', 'Tôi thường chẩn đoán gì tuần này?', 'Quý này chẩn đoán nào thường gặp?'] },
    { role: 'Doctor', title: 'Dị ứng thuốc', column: 'Phản ứng', value: 'Chưa ghi nhận',
        questions: ['Xem dị ứng thuốc của bệnh nhân Mai Quỳnh Tâm', 'Bệnh nhân Mai Quỳnh Tâm từng dị ứng gì?', 'Bệnh nhân Mai Quỳnh Tâm bị dị ứng thuốc nào?'] },
    { role: 'Admin', title: 'So sánh doanh thu', column: 'Cùng số ngày kỳ trước', value: '24.000.000 ₫',
        questions: ['So sánh doanh thu quý này với quý trước giúp tôi', 'Doanh thu quý này so với kỳ trước ra sao?', 'doanh thu quy nay so voi ky truoc'] },
    { role: 'Admin', title: 'Nghỉ phép bác sĩ', column: 'Trạng thái', value: 'Chờ duyệt',
        questions: ['Tuần tới ai có đơn xin nghỉ?', 'Cho tôi xem lịch nghỉ phép tháng tới', 'Liệt kê bác sĩ nghỉ phép ngày mai'] },
    { role: 'Admin', title: 'Xếp hạng chuyên khoa', column: 'Tỷ lệ lấp', value: '65,3%',
        questions: ['Tháng tới chuyên khoa nào kín lịch nhất?', 'Xếp hạng khoa theo tỷ lệ lấp khung giờ tuần tới', 'khoa nao dong nhat thang sau'] },
    { role: 'Admin', title: 'Hồ sơ bệnh nhân mới', column: 'Kỳ trước', value: '12',
        questions: ['Thống kê hồ sơ mới trong tuần này', 'Đếm số người bệnh mới của tháng hiện tại', 'So lượng hồ sơ bệnh nhân mới quý này với kỳ trước'] },
];

it.each(cases.flatMap(group => group.questions.map(question => ({ ...group, question }))))(
    'passes "$question" to the $role server and displays the returned $title field', ({ role, question, title, column, value }) => {
        expect(classifyStaffTypedIntent(role, question)).toBeNull();
        render(<StaffLookupCard data={{ summary: title, tables: [{ title, columns: [column], rows: [{ cells: [value] }] }] }} />);
        expect(screen.getByRole('table', { name: title })).toBeInTheDocument();
        expect(screen.getByRole('cell', { name: value })).toBeInTheDocument();
    }
);
