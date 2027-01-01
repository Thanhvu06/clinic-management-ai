import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { ConfigProvider } from 'antd';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { MedicalChatWidget } from '../components/MedicalChatWidget';
import { BookAppointment } from '../pages/patient/BookAppointment';
import { ChatProvider } from '../contexts/ChatContext';
import '../theme/browserCompat';
import { answerInSteps, chooseSpecialty, chooseTime, confirmBooking, confirmButton, formPanel, typeReason } from './bookingFormInput';

const mocks = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn() }));
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ user: { userId: 'form-patient', fullName: 'Người Kiểm Thử', role: 'Patient' }, identityVersion: 1, isAuthenticated: true }) }));
vi.mock('../api/axiosClient', () => ({ default: { get: mocks.get, post: mocks.post } }));
vi.mock('../api/aiSuggestionApi', () => ({ getCopilotSuggestions: async () => ({ role: 'Patient', suggestions: [{ code: 'patient.start_booking', label: 'Đặt lịch khám' }, { code: 'patient.my_appointments', label: 'Lịch hẹn của tôi' }] }) }));

const ok = <T,>(data: T) => ({ success: true, message: '', data });
const slots = ['08:00', '14:00'].map((startTime, index) => ({
    slotId: index + 1, doctorId: 41, slotDate: '2027-01-05', startTime, endTime: startTime.replace(':00', ':30')
}));
const wizardStart = ok({ step: 'specialty', title: 'Chọn chuyên khoa', message: 'Chọn', options: [], actions: [], suggestions: [], canGoBack: false, assistantMode: 'Ready', providerWasCalled: false });
const postTo = (url: string) => mocks.post.mock.calls.filter(call => call[0] === url);

const mount = () => {
    render(<ConfigProvider theme={{ token: { motion: false } }}><MemoryRouter initialEntries={['/patient']}><ChatProvider><MedicalChatWidget /></ChatProvider></MemoryRouter></ConfigProvider>);
    fireEvent.click(screen.getByRole('button', { name: 'Mở Trợ lý ClinicCare AI' }));
};
const say = (text: string) => {
    fireEvent.change(screen.getByRole('textbox', { name: 'Nội dung tin nhắn gửi tới ClinicCare AI' }), { target: { value: text } });
    fireEvent.click(screen.getByRole('button', { name: 'Gửi tin nhắn' }));
};
const openFromChip = async () => { fireEvent.click(await screen.findByRole('button', { name: 'Gợi ý: Đặt lịch khám' })); await screen.findByRole('dialog', { name: 'Đặt lịch khám' }); };

beforeEach(() => {
    vi.clearAllMocks(); localStorage.clear(); sessionStorage.clear();
    vi.useFakeTimers({ toFake: ['Date'] }); vi.setSystemTime(new Date('2026-12-31T03:00:00Z'));
    HTMLElement.prototype.scrollIntoView = vi.fn();
    mocks.get.mockImplementation(async (url: string) => {
        if (url === '/appointments/online-eligibility') return ok({ isBlocked: false });
        if (url === '/specialties') return ok([{ id: 4, specialtyName: 'Da liễu', consultationFee: 200000 }]);
        if (url === '/specialties/4/doctors') return ok([{ id: 41, fullName: 'Đinh Thị Yến' }]);
        if (url.startsWith('/doctors/41/available-slots')) return ok(slots);
        return ok([]);
    });
    mocks.post.mockReset();
});
afterEach(() => { cleanup(); vi.useRealTimers(); });

const warning = 'đau ngực dữ dội, khó thở';

it.each(['EMERGENCY', 'SELF_HARM_RISK'])('ends an in-progress wizard on %s', async errorCode => {
    mocks.post.mockResolvedValueOnce(ok({ ...wizardStart.data, options: [{ token: 'specialty', label: 'Da liễu' }] }))
        .mockResolvedValueOnce(ok({ ...wizardStart.data, step: 'doctor', title: 'Chọn bác sĩ', textToken: 'doctor-text' }))
        .mockResolvedValueOnce(ok({ step: 'stopped', errorCode, message: 'Lời đáp an toàn', actions: [] }));
    mount(); await openFromChip(); await answerInSteps();
    fireEvent.click(await screen.findByRole('button', { name: 'Da liễu' }));
    await screen.findByText('Chọn bác sĩ');
    say(errorCode === 'EMERGENCY' ? warning : 'tôi muốn tự hại');
    await waitFor(() => expect(document.querySelector('[data-chat-messages]')).toHaveTextContent('Lời đáp an toàn'));
    expect(postTo('/ai/booking-wizard')[2][1]).toMatchObject({ step: 'text' });
    expect(screen.queryByRole('region', { name: 'Đặt lịch khám từng bước' })).toBeNull();
    expect(screen.queryByRole('button', { name: /^Gợi ý:/ })).toBeNull();
    if (errorCode === 'EMERGENCY') expect(screen.getByRole('link', { name: 'Gọi cấp cứu 115' })).toHaveAttribute('href', 'tel:115');
});

it('closes the open panel for a safety reply and restores the draft on explicit booking', async () => {
    mocks.post.mockResolvedValueOnce(ok({ message: 'Hãy gọi 115 ngay.', urgency: 'EMERGENCY', actions: [] }))
        .mockResolvedValueOnce(wizardStart);
    mount(); await openFromChip();
    await chooseSpecialty('Da liễu'); await chooseTime('08:00'); typeReason('Nổi mẩn ngứa ba ngày nay');
    say(warning);
    await screen.findByRole('link', { name: 'Gọi cấp cứu 115' });
    await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Đặt lịch khám' })).toBeNull());
    expect(screen.queryByRole('button', { name: /đặt lịch/i })).toBeNull();
    say('đặt lịch khám');
    await screen.findByRole('dialog', { name: 'Đặt lịch khám' });
    expect(await screen.findByRole('textbox', { name: 'Lý do khám' })).toHaveValue('Nổi mẩn ngứa ba ngày nay');
    expect(await screen.findByRole('button', { name: '08:00' })).toHaveAttribute('aria-pressed', 'true');
});

it('keeps confirmation blocked across time changes until the reason changes', async () => {
    mocks.post.mockResolvedValueOnce(ok({ allowed: false, code: 'EMERGENCY', message: 'Gọi 115 ngay.' }));
    mount(); await openFromChip(); await chooseSpecialty('Da liễu');
    await chooseTime('08:00'); typeReason(warning); await confirmBooking();
    await screen.findByText('Lịch khám chưa được đặt.');
    expect(confirmButton()).toBeDisabled();
    expect(confirmButton()).not.toHaveClass('ant-btn-primary');
    await chooseTime('14:00');
    expect(formPanel().getByRole('link', { name: 'Gọi cấp cứu 115' })).toHaveAttribute('href', 'tel:115');
    expect(confirmButton()).toBeDisabled();
    typeReason('Nổi mẩn ngứa ba ngày nay');
    expect(confirmButton()).toBeEnabled();
    expect(confirmButton()).toHaveClass('ant-btn-primary');
    expect(postTo('/appointments')).toHaveLength(0);
});

it('shows only the connection failure and retry without booking prompts', async () => {
    mocks.post.mockRejectedValueOnce(new Error('Network Error'));
    mount(); say('Xin chào phòng khám');
    expect(await screen.findByRole('button', { name: 'Thử lại' })).toBeEnabled();
    expect(screen.queryByText(/Trợ lý đang ở chế độ nội bộ/)).toBeNull();
    expect(screen.queryByRole('button', { name: /đặt lịch|^Gợi ý:/i })).toBeNull();
    expect(document.querySelector('[data-provider-status]')).not.toBeVisible();
});

it.each([2, 99])('uses the requested landing slot %i or reports it taken', async slotId => {
    render(<MemoryRouter initialEntries={[`/patient/book?doctorId=41&date=2027-01-05&specialtyId=4&slotId=${slotId}`]}>
        <ChatProvider><BookAppointment /></ChatProvider>
    </MemoryRouter>);
    const time = await screen.findByRole('button', { name: '14:00' });
    if (slotId === 99) {
        expect(await screen.findByText('Giờ bạn chọn vừa có người đặt. Bạn chọn giờ khác bên dưới.')).toBeInTheDocument();
        expect(time).toHaveAttribute('aria-pressed', 'false');
    } else {
        expect(time).toHaveAttribute('aria-pressed', 'true');
    }
    expect(screen.getByRole('button', { name: '08:00' })).toHaveAttribute('aria-pressed', 'false');
});

it.each(['SafetySelfHarm', 'SafetySelfHarmCheckIn', 'SafetySelfHarmThirdParty'])('renders 115 alone for %s from chat and preserves the panel', async dialogueOutcome => {
    mocks.post.mockResolvedValueOnce(ok({ message: 'Hãy gọi 115 nếu nguy hiểm.', urgency: 'ROUTINE', dialogueOutcome, providerState: 'SafetyBlocked', actions: [] }))
        .mockResolvedValueOnce(wizardStart);
    mount(); await openFromChip();
    await chooseSpecialty('Da liễu'); await chooseTime('08:00'); typeReason('Nổi mẩn ngứa ba ngày nay');
    say('tôi không muốn sống nữa');
    expect(await screen.findByRole('link', { name: 'Gọi cấp cứu 115' })).toHaveAttribute('href', 'tel:115');
    expect(postTo('/ai/chat')).toHaveLength(1);
    expect(screen.queryByRole('dialog', { name: 'Đặt lịch khám' })).toBeNull();
    expect(screen.queryByRole('button', { name: /đặt lịch|^Gợi ý:/i })).toBeNull();
    say('đặt lịch khám');
    await screen.findByRole('dialog', { name: 'Đặt lịch khám' });
    expect(await screen.findByRole('textbox', { name: 'Lý do khám' })).toHaveValue('Nổi mẩn ngứa ba ngày nay');
    expect(await screen.findByRole('button', { name: '08:00' })).toHaveAttribute('aria-pressed', 'true');
});
