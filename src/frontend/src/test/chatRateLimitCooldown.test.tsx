import { act, renderHook } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { ReactNode } from 'react';
import { ChatProvider } from '../contexts/ChatContext';
import { useAiBookingFlow } from '../hooks/useAiBookingFlow';
import type { AiAction } from '../types/ai';

const post = vi.hoisted(() => vi.fn());
const copilot = vi.hoisted(() => vi.fn());
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ user: { role: 'Patient', userId: 'cooldown-patient' }, identityVersion: 1, isAuthenticated: true }) }));
vi.mock('../api/axiosClient', () => ({ default: { post } }));
vi.mock('../api/aiCopilotApi', () => ({ sendRoleCopilotMessage: copilot }));
const wrapper = ({ children }: { children: ReactNode }) => <MemoryRouter><ChatProvider>{children}</ChatProvider></MemoryRouter>;
const rateLimited = { status: 429, errorCode: 'TOO_MANY_REQUESTS', message: 'Bạn đã gửi quá nhiều yêu cầu. Vui lòng thử lại sau 3 giây.', retryAfterSeconds: 3 };
const chatCalls = () => post.mock.calls.filter(([url]) => url === '/ai/chat');

beforeEach(() => { localStorage.clear(); sessionStorage.clear(); post.mockReset(); copilot.mockReset(); });
afterEach(() => vi.useRealTimers());

describe('a 429 on a typed message', () => {
    it('keeps the text, counts down, never opens the wizard, and allows sending again when the wait ends', async () => {
        vi.useFakeTimers();
        post.mockRejectedValueOnce(rateLimited);
        const { result } = renderHook(() => useAiBookingFlow(), { wrapper });

        act(() => result.current.setInput('tôi bị đau đầu'));
        await act(async () => result.current.handleSendMessage('tôi bị đau đầu'));

        expect(result.current.input).toBe('tôi bị đau đầu');
        expect(result.current.cooldownSeconds).toBe(3);
        expect(result.current.wizard).toBeNull();
        expect(post.mock.calls.some(([url]) => url === '/ai/booking-wizard')).toBe(false);

        await act(async () => result.current.handleSendMessage('tôi bị đau đầu'));
        expect(post).toHaveBeenCalledTimes(1);

        await act(async () => vi.advanceTimersByTime(3000));
        expect(result.current.cooldownSeconds).toBe(0);
        expect(result.current.errorMsg).toBe('');

        post.mockResolvedValueOnce({ success: true, data: { message: 'Bạn có thể khám Thần kinh.', actions: [] } });
        await act(async () => result.current.handleSendMessage(result.current.input));
        expect(chatCalls()).toHaveLength(2);
        expect(post.mock.calls[1][1]).toMatchObject({ message: 'tôi bị đau đầu' });
        expect(result.current.wizard).toBeNull();
    });

    it('hides the red rate-limit line of a wizard step once the wait ends and puts the typed text back', async () => {
        vi.useFakeTimers();
        post.mockRejectedValueOnce(rateLimited);
        const { result } = renderHook(() => useAiBookingFlow(), { wrapper });

        await act(async () => result.current.handleWizardStep('text', 'opaque-text-token', undefined, false, undefined, 'đau đầu'));
        expect(result.current.errorMsg).toMatch(/quá nhiều yêu cầu/);
        expect(result.current.input).toBe('đau đầu');

        await act(async () => vi.advanceTimersByTime(3000));
        expect(result.current.errorMsg).toBe('');
        expect(result.current.cooldownSeconds).toBe(0);
    });
});

describe('navigation-only buttons stay in the browser', () => {
    const action = (type: string, payload: Record<string, unknown> = {}) =>
        ({ id: type, type, label: type, style: 'secondary', requiresAuthentication: true, requiresConfirmation: false, payload }) as unknown as AiAction;

    it.each([
        ['ViewMyAppointments', { targetUrl: '/patient/appointments' }],
        ['ViewPrescriptions', { targetUrl: '/patient/prescriptions' }],
        ['ViewBills', { targetUrl: '/patient/invoices' }],
        ['ViewDiagnosticResults', { targetUrl: '/patient/diagnostic-results' }],
        ['ContactReception', {}],
        ['ViewDoctors', { targetUrl: '/doctors' }],
        ['ManualSpecialtySelection', { targetUrl: '/patient/book' }]
    ])('%s does not call /ai/chat', async (type, payload) => {
        const { result } = renderHook(() => useAiBookingFlow(), { wrapper });
        await act(async () => result.current.handleActionClick(action(type, payload)));
        expect(post).not.toHaveBeenCalled();
    });

    it.each(['patient.my_appointments', 'patient.my_prescriptions', 'patient.my_bills', 'patient.my_visits', 'patient.my_diagnostic_results'])(
        'the %s chip reads through the copilot endpoint, not /ai/chat', async code => {
            copilot.mockResolvedValueOnce({ message: 'Đã tải', cards: [], suggestions: [] });
            const { result } = renderHook(() => useAiBookingFlow(), { wrapper });
            await act(async () => result.current.handleSuggestion({ code, label: code }));
            expect(copilot).toHaveBeenCalledTimes(1);
            expect(chatCalls()).toHaveLength(0);
        });
});
