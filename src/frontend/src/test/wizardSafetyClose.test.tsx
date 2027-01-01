import { answerInSteps } from './bookingFormInput';
import '../theme/browserCompat';
import { cleanup, fireEvent, render, screen } from '@testing-library/react';
import type { ReactNode } from 'react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { MedicalChatWidget } from '../components/MedicalChatWidget';
import { ChatProvider } from '../contexts/ChatContext';
import type { AiBookingWizardResponse, AiChatResponse } from '../types/ai';

const post = vi.hoisted(() => vi.fn());
vi.mock('../auth/AuthContext', () => ({
    useAuth: () => ({ isAuthenticated: true, user: { userId: 'wizard-safety-patient', role: 'Patient' } })
}));
vi.mock('../api/axiosClient', () => ({ default: { post, get: async () => ({ success: true, data: [] }) } }));
vi.mock('../api/aiSuggestionApi', () => ({
    getCopilotSuggestions: async () => ({ role: 'Patient', suggestions: [{ code: 'patient.start_booking', label: 'Đặt lịch khám' }] })
}));

const wrapper = ({ children }: { children: ReactNode }) => <MemoryRouter><ChatProvider>{children}</ChatProvider></MemoryRouter>;
const response = (data: object) => ({ success: true, data });
const step = (name: AiBookingWizardResponse['step'], title: string): AiBookingWizardResponse => ({
    step: name, title, message: `${title} để tiếp tục.`, textToken: `${name}-text`,
    options: [{ token: `${name}-option`, label: 'Lựa chọn A' }], canGoBack: name !== 'specialty', backToken: 'back',
    actions: [], suggestions: [], assistantMode: 'Ready', providerWasCalled: false
});
const call115 = { id: 'act-emergency-115', type: 'CallEmergency', label: 'Gọi cấp cứu 115', style: 'danger', requiresAuthentication: false, requiresConfirmation: false, payload: { targetUrl: 'tel:115' } };
const booking = { id: 'act-support-booking', type: 'StartBooking', label: 'Đặt lịch khám', style: 'primary', requiresAuthentication: false, requiresConfirmation: false, payload: { targetUrl: '/patient/book' } };
const support = 'Mình rất tiếc vì bạn đang trải qua chuyện khó khăn như vậy. Đường dây nóng 096 306 1414. Nếu đang gặp nguy hiểm tức thời, hãy gọi 115.';
const selfHarm = { message: support, urgency: 'ROUTINE', dialogueOutcome: 'SafetySelfHarm', providerState: 'SafetyBlocked', actions: [call115, booking] } as unknown as AiChatResponse;
const emergency = { message: 'Dấu hiệu có thể là tình huống cấp cứu. Hãy gọi 115 ngay.', urgency: 'EMERGENCY', safetyNotice: 'TÌNH HUỐNG Y TẾ CẤP CỨU: Gọi 115 hoặc đến cơ sở cấp cứu gần nhất.', dialogueOutcome: 'SafetyEmergency', providerState: 'SafetyBlocked', actions: [call115] } as unknown as AiChatResponse;
const stopped = (safety: AiChatResponse): AiBookingWizardResponse => ({
    ...step('stopped', 'Không thể tiếp tục'), textToken: undefined, options: [], message: safety.message,
    errorCode: safety.urgency === 'EMERGENCY' ? 'EMERGENCY' : 'SELF_HARM_RISK', assistantMode: 'SafetyBlocked', actions: safety.actions, patientSafety: safety
});

beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
    post.mockReset();
});
afterEach(cleanup);

function send(message: string) {
    fireEvent.change(screen.getByRole('textbox', { name: 'Nội dung tin nhắn gửi tới ClinicCare AI' }), { target: { value: message } });
    fireEvent.click(screen.getByRole('button', { name: 'Gửi tin nhắn' }));
}

async function openWizardAt(name: AiBookingWizardResponse['step'], title: string) {
    render(<MedicalChatWidget />, { wrapper });
    fireEvent.click(screen.getByRole('button', { name: 'Mở Trợ lý ClinicCare AI' }));
    post.mockResolvedValueOnce(response(step(name, title)));
    send('đặt lịch khám');
    await answerInSteps();
    expect(await screen.findByText(`${title} để tiếp tục.`)).toBeVisible();
}

const call115Control = () => {
    expect(screen.getByText('Đã chặn vì an toàn')).toBeInTheDocument();
    const links = screen.getAllByRole('link', { name: 'Gọi cấp cứu 115' });
    expect(links).toHaveLength(1);
    expect(links[0]).toHaveAttribute('href', 'tel:115');
    return links[0];
};

function expectSafetyShown(text: string, title: string) {
    expect(screen.queryByText(`${title} để tiếp tục.`)).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Lựa chọn A' })).not.toBeInTheDocument();
    expect(screen.getAllByText(text, { exact: false, selector: ':not([data-chat-announcement])' })[0]).toBeVisible();
    expect(call115Control()).toBeVisible();
}

it.each([
    ['specialty', 'Chọn chuyên khoa'], ['doctor', 'Chọn bác sĩ'], ['day', 'Chọn ngày khám'], ['slot', 'Chọn khung giờ']
] as const)('closes the wizard on the %s step for a self-harm reply and keeps the booking button', async (name, title) => {
    await openWizardAt(name, title);
    post.mockResolvedValueOnce(response(stopped(selfHarm)));
    send('dạo này tôi thấy sống chẳng còn ý nghĩa');
    await screen.findByRole('link', { name: 'Gọi cấp cứu 115' });
    expectSafetyShown('Mình rất tiếc', title);
    expect(screen.getByRole('button', { name: 'Đặt lịch khám' })).toBeEnabled();
    expect(post).toHaveBeenLastCalledWith('/ai/booking-wizard', expect.objectContaining({ step: 'text', optionToken: `${name}-text` }), expect.anything());
});

it('closes the wizard and shows the emergency card for an emergency typed on a wizard step', async () => {
    await openWizardAt('doctor', 'Chọn bác sĩ');
    post.mockResolvedValueOnce(response(stopped(emergency)));
    send('bố tôi tự nhiên méo miệng nói không rõ');
    await screen.findByRole('link', { name: 'Gọi cấp cứu 115' });
    expectSafetyShown('Dấu hiệu có thể là tình huống cấp cứu', 'Chọn bác sĩ');
    expect(screen.getByRole('link', { name: 'Gọi cấp cứu 115' })).toHaveAttribute('href', 'tel:115');
});

it('closes the wizard when a question sent to chat from an open step comes back as a safety reply', async () => {
    await openWizardAt('day', 'Chọn ngày khám');
    post.mockResolvedValueOnce(response(emergency));
    send('giá khám bao nhiêu');
    await screen.findByRole('link', { name: 'Gọi cấp cứu 115' });
    expectSafetyShown('Dấu hiệu có thể là tình huống cấp cứu', 'Chọn ngày khám');
    expect(post).toHaveBeenLastCalledWith('/ai/chat', expect.objectContaining({ hasOpenBookingWizard: true, openBookingWizardStep: 'day' }), expect.anything());
});

it('shows the chat safety reply when a quick read is stopped by the safety screen', async () => {
    render(<MedicalChatWidget />, { wrapper });
    fireEvent.click(screen.getByRole('button', { name: 'Mở Trợ lý ClinicCare AI' }));
    post.mockResolvedValueOnce(response({
        role: 'Patient', assistantStatus: 'SafetyBlocked', providerStatus: 'SafetyBlocked', providerState: 'SafetyBlocked',
        intent: 'UnclearOrOutOfScope', message: support, errorCode: 'SELF_HARM_RISK', patientSafety: selfHarm
    }));
    send('xem hóa đơn của tôi rồi biến mất luôn');
    expect(post.mock.calls.at(-1)?.[0]).toContain('copilot');
    await screen.findByRole('link', { name: 'Gọi cấp cứu 115' });
    expect(screen.getAllByText(/Mình rất tiếc/, { selector: ':not([data-chat-announcement])' })[0]).toBeVisible();
    expect(call115Control()).toBeVisible();
    expect(screen.getByRole('button', { name: 'Đặt lịch khám' })).toBeEnabled();
});

it('starts a new session when clearing the chat after an emergency', async () => {
    render(<MedicalChatWidget />, { wrapper });
    fireEvent.click(screen.getByRole('button', { name: 'Mở Trợ lý ClinicCare AI' }));
    post.mockResolvedValueOnce(response(emergency)).mockResolvedValueOnce(response({ message: 'Chưa thực hiện thao tác nào.' }));
    send('Đau ngực dữ dội và khó thở');
    await screen.findByRole('link', { name: 'Gọi cấp cứu 115' });
    fireEvent.click(screen.getByRole('button', { name: 'Làm mới cuộc trò chuyện' }));
    send('xác nhận');
    await screen.findAllByText('Chưa thực hiện thao tác nào.');
    expect(post.mock.calls[1][1].sessionId).not.toBe(post.mock.calls[0][1].sessionId);
    expect(screen.queryByRole('link', { name: 'Gọi cấp cứu 115' })).toBeNull();
});
