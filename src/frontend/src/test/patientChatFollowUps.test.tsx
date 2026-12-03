import { act, renderHook } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import type { ReactNode } from 'react';
import { beforeEach, expect, it, vi } from 'vitest';
import { ChatProvider } from '../contexts/ChatContext';
import { useAiBookingFlow } from '../hooks/useAiBookingFlow';

const post = vi.hoisted(() => vi.fn());
vi.mock('../auth/AuthContext', () => ({
    useAuth: () => ({ user: { role: 'Patient', userId: 'follow-up-patient' }, identityVersion: 1, isAuthenticated: true })
}));
vi.mock('../api/axiosClient', () => ({ default: { post } }));

const wrapper = ({ children }: { children: ReactNode }) => <MemoryRouter><ChatProvider>{children}</ChatProvider></MemoryRouter>;
const reply = (message: string, extra: Record<string, unknown> = {}) =>
    ({ success: true, data: { message, actions: [], cards: [], suggestions: [], ...extra } });
const lastBody = () => post.mock.calls.at(-1)![1] as { message: string; sessionId?: string; context: Array<{ role: string; content: string }> };

beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
    post.mockReset();
});

it('sends a specialty follow-up to the server with the earlier fee question in the same session', async () => {
    post.mockResolvedValueOnce(reply('Chi phí khám chuyên khoa **Nội tổng quát** là 200.000 VND.'))
        .mockResolvedValueOnce(reply('Chi phí khám chuyên khoa **Da liễu** là 250.000 VND.'));
    const { result } = renderHook(() => useAiBookingFlow(), { wrapper });
    await act(async () => result.current.handleSendMessage('Khám nội tổng quát hết bao nhiêu vậy?'));
    const firstSession = lastBody().sessionId;
    await act(async () => result.current.handleSendMessage('Còn khoa mắt thì sao?'));

    expect(post).toHaveBeenLastCalledWith('/ai/chat', expect.objectContaining({ message: 'Còn khoa mắt thì sao?' }), expect.anything());
    expect(lastBody().sessionId).toBe(firstSession);
    expect(lastBody().context.map(item => item.content)).toContain('Khám nội tổng quát hết bao nhiêu vậy?');
});

it('asks the server about "lịch đó" right after the upcoming list and shows the resolved doctor', async () => {
    post.mockResolvedValueOnce(reply('Tìm thấy 1 lịch hẹn sắp tới của bạn.'))
        .mockResolvedValueOnce(reply('Lịch **LH-9Z1** (10/12/2026 lúc 09:00, chuyên khoa Nhi): bác sĩ **Phạm An** khám. Trạng thái: Đã xác nhận.'));
    const { result } = renderHook(() => useAiBookingFlow(), { wrapper });
    await act(async () => result.current.handleSendMessage('Tôi có lịch khám nào sắp tới không?'));
    await act(async () => result.current.handleSendMessage('Lịch đó do ai khám?'));

    expect(lastBody().message).toBe('Lịch đó do ai khám?');
    expect(lastBody().context.map(item => item.content)).toContain('Tôi có lịch khám nào sắp tới không?');
    expect(result.current.messages.at(-1)?.content).toContain('bác sĩ **Phạm An** khám');
});

it('keeps the out-of-scope reply and its suggestion buttons', async () => {
    post.mockResolvedValueOnce(reply('Xin lỗi, câu hỏi này nằm ngoài phạm vi hỗ trợ của trợ lý ClinicCare.', {
        actions: [
            { id: 'oos-book', type: 'StartBooking', label: 'Đặt lịch khám', style: 'primary', requiresAuthentication: false, requiresConfirmation: false },
            { id: 'oos-appointments', type: 'ViewMyAppointments', label: 'Xem lịch hẹn của tôi', style: 'secondary', requiresAuthentication: true, requiresConfirmation: false }
        ]
    }));
    const { result } = renderHook(() => useAiBookingFlow(), { wrapper });
    await act(async () => result.current.handleSendMessage('Tối nay đội nào đá bóng?'));

    const last = result.current.messages.at(-1);
    expect(last?.content).toContain('ngoài phạm vi hỗ trợ');
    expect(last?.actions?.map(action => action.label)).toEqual(['Đặt lịch khám', 'Xem lịch hẹn của tôi']);
});

it('does not send the earlier question as context after the conversation is cleared', async () => {
    post.mockResolvedValue(reply('Đã trả lời.'));
    const { result } = renderHook(() => useAiBookingFlow(), { wrapper });
    await act(async () => result.current.handleSendMessage('Phí khám tai mũi họng là bao nhiêu?'));
    act(() => result.current.clearChat());
    await act(async () => result.current.handleSendMessage('Còn khoa nhi thì sao?'));

    expect(lastBody().context.map(item => item.content)).not.toContain('Phí khám tai mũi họng là bao nhiêu?');
});
