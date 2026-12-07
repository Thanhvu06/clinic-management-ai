import { fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, expect, it, vi } from 'vitest';
import { MedicalChatWidget } from '../components/MedicalChatWidget';

const mocks = vi.hoisted(() => ({ flow: {} as Record<string, unknown> }));
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ isAuthenticated: true, user: { role: 'Patient', fullName: 'An', userId: 'quick' } }) }));
vi.mock('../hooks/useAiBookingFlow', () => ({ useAiBookingFlow: () => mocks.flow }));
vi.mock('../components/copilot/useSuggestionMenu', async importOriginal => ({ ...await importOriginal<object>(), useSuggestionMenu: () => [] }));

const open = () => {
    const view = render(<MemoryRouter><MedicalChatWidget /></MemoryRouter>);
    fireEvent.click(screen.getByRole('button', { name: 'Mở Trợ lý ClinicCare AI' }));
    return view;
};
beforeEach(() => {
    mocks.flow = { input: '', setInput: vi.fn(), loading: false, submittingBooking: false, errorMsg: '', messages: [], activeDraft: null,
        clearChat: vi.fn(), handleSendMessage: vi.fn(), handleSuggestion: vi.fn(), wizard: null, handleWizardStep: vi.fn(),
        handleActionClick: vi.fn(), confirmToolAction: vi.fn(), cancelToolAction: vi.fn(), formatVietnameseDate: (s: string) => s,
        retryLastRequest: vi.fn(), canRetry: false, retryAfterSeconds: 0, cooldownSeconds: 0 };
});

it.each([
    ['Xem lịch hẹn của tôi.', 'ViewMyAppointments'],
    ['Xem kết quả cận lâm sàng.', 'ViewDiagnosticResults'],
    ['Liên hệ lễ tân.', 'ContactReception']
])('quick prompt "%s" is handled as a %s action without a chat request', (label, type) => {
    open();
    fireEvent.click(screen.getByRole('button', { name: label }));
    expect(mocks.flow.handleActionClick).toHaveBeenCalledWith(expect.objectContaining({ type }));
    expect(mocks.flow.handleSendMessage).not.toHaveBeenCalled();
});

it('still asks the assistant for the symptom question prompt', () => {
    open();
    fireEvent.click(screen.getByRole('button', { name: 'Tôi nên khám chuyên khoa nào?' }));
    expect(mocks.flow.handleSendMessage).toHaveBeenCalledWith('Tôi nên khám chuyên khoa nào?', { intent: undefined });
});

it('shows the countdown, keeps the typed text, blocks sending and hides the notice when the wait ends', () => {
    mocks.flow.input = 'tôi bị đau đầu';
    mocks.flow.cooldownSeconds = 12;
    mocks.flow.errorMsg = 'Bạn đã gửi quá nhiều yêu cầu. Vui lòng thử lại sau 12 giây.';
    const view = open();

    expect(screen.getByText(/Bạn có thể gửi lại sau 12 giây; nội dung đã nhập vẫn được giữ/)).toBeInTheDocument();
    expect(screen.getByLabelText('Nội dung tin nhắn gửi tới ClinicCare AI')).toHaveValue('tôi bị đau đầu');
    expect(screen.getByRole('button', { name: 'Gửi tin nhắn' })).toBeDisabled();
    fireEvent.keyDown(screen.getByLabelText('Nội dung tin nhắn gửi tới ClinicCare AI'), { key: 'Enter' });
    expect(mocks.flow.handleSendMessage).not.toHaveBeenCalled();

    mocks.flow.cooldownSeconds = 0;
    mocks.flow.errorMsg = '';
    view.rerender(<MemoryRouter><MedicalChatWidget /></MemoryRouter>);
    expect(screen.queryByText(/Bạn có thể gửi lại sau/)).toBeNull();
    expect(screen.queryByText(/quá nhiều yêu cầu/)).toBeNull();
    expect(screen.getByRole('button', { name: 'Gửi tin nhắn' })).toBeEnabled();
    fireEvent.click(screen.getByRole('button', { name: 'Gửi tin nhắn' }));
    expect(mocks.flow.handleSendMessage).toHaveBeenCalledWith('tôi bị đau đầu');
});
