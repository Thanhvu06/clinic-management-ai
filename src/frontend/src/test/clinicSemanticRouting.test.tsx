import { render, screen } from '@testing-library/react';
import { expect, it } from 'vitest';
import { aiChatFailureMessage } from '../api/aiErrorMessages';
import { renderCopilotCardData } from '../components/copilot/copilotDataRenderers';
import { classifyStaffTypedIntent } from '../components/copilot/staffTypedIntent';

it.each([
    ['Receptionist', 'Lịch đầu tiên là của ai, mấy giờ?'],
    ['Receptionist', 'Hôm nay lịch hẹn nào chưa đến quầy?'],
    ['Receptionist', 'Những ai đặt lịch sáng nay mà chưa tới?'],
    ['Receptionist', 'Lịch thứ 2 có tên ai?'],
    ['Receptionist', 'Lịch đó ai đặt?'],
    ['Doctor', 'Người đầu tiên bị gì?'],
    ['Doctor', 'Bệnh nhân thứ hai có lý do khám gì?'],
    ['Doctor', 'Hôm nay tôi có những bệnh nhân nào?'],
    ['Doctor', 'Tháng này tôi hay chẩn đoán bệnh gì nhất?'],
    ['Doctor', 'Người bệnh Phan Linh có dị ứng thuốc gì không?'],
    ['Admin', 'Doanh thu quý này so với quý trước'],
    ['Admin', 'Bác sĩ nào nghỉ phép tuần sau?'],
    ['Admin', 'Tuần sau khoa nào đông nhất?'],
    ['Admin', 'Thống kê bệnh nhân mới tháng này'],
    ['Admin', 'Cho xem khoa có tỷ lệ lấp khung giờ cao nhất'],
])('keeps the typed question for the %s server router', (role, question) => {
    expect(classifyStaffTypedIntent(role, question)).toBeNull();
});

it.each([
    { status: 429 },
    { code: 'TOO_MANY_REQUESTS' },
    { response: { status: 429, data: { providerFailureCode: 'RateLimited', retryAfterSeconds: 6 } } },
    { message: 'quá nhiều lượt hỏi' },
])('mentions the preserved booking draft only if the caller has an active draft', (error) => {
    expect(aiChatFailureMessage(error, false)).not.toMatch(/bản nháp/i);
    expect(aiChatFailureMessage(error, true)).toMatch(/bản nháp đặt lịch vẫn được giữ nguyên/i);
});

it('renders the prescription number, recorded date, prescriber, strength, quantity and directions', () => {
    render(<>{renderCopilotCardData({
        type: 'patient_prescriptions', title: 'Đơn thuốc', description: '',
        data: [{ prescriptionCode: 'DT0421', prescribedDate: '2026-11-29', doctorName: 'Phạm Tùng',
            items: [{ medicine: 'Thuốc mẫu', strength: '100 mg', quantity: 12, instructions: 'Theo dòng hướng dẫn đã lưu' }] }],
    })}</>);
    for (const content of [/DT0421.*29\/11\/2026/, /Phạm Tùng/, /100 mg/, /12/, /Theo dòng hướng dẫn đã lưu/]) {
        expect(screen.getByText(content)).toBeInTheDocument();
    }
});
