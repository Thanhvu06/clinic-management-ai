import { act, renderHook } from '@testing-library/react';
import type { ReactNode } from 'react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, expect, it, vi } from 'vitest';
import { ChatProvider, useChatContext } from '../contexts/ChatContext';
import { useAiBookingFlow } from '../hooks/useAiBookingFlow';

const post = vi.hoisted(() => vi.fn());
vi.mock('../auth/AuthContext', () => ({
    useAuth: () => ({ user: { role: 'Patient', userId: 'semantic-presentation-patient' }, identityVersion: 1, isAuthenticated: true })
}));
vi.mock('../api/axiosClient', () => ({ default: { post } }));

const wrapper = ({ children }: { children: ReactNode }) => <MemoryRouter><ChatProvider>{children}</ChatProvider></MemoryRouter>;
const reply = (message: string, fields: Record<string, unknown> = {}) => ({ success: true, data: { message, actions: [], ...fields } });

beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
    post.mockReset();
});

it.each([
    ['Bước lên bậc thì gối tôi đau', 'Cơ xương khớp', 'SP07'],
    ['Đầu gối nhức mỗi lần đứng dậy', 'Cơ xương khớp', 'SP07'],
    ['dau goi khi xuong lau', 'Cơ xương khớp', 'SP07'],
    ['Mắt hơi đỏ và hay ứa nước', 'Nhãn khoa', 'SP10'],
    ['Chớp mắt thấy cộm, nhìn vẫn rõ', 'Nhãn khoa', 'SP10'],
    ['mat do va hoi com tu hom qua', 'Nhãn khoa', 'SP10'],
])('carries the returned specialty for "%s" into chat', async (question, specialtyName, specialtyCode) => {
    post.mockResolvedValue(reply("Gợi ý " + specialtyName, { specialtySuggestions: [{ specialtyId: 1, specialtyName, specialtyCode, rank: 1 }] }));
    const { result } = renderHook(() => useAiBookingFlow(), { wrapper });
    await act(async () => result.current.handleSendMessage(question));
    expect(post).toHaveBeenLastCalledWith('/ai/chat', expect.objectContaining({ message: question }), expect.anything());
    expect(result.current.messages.at(-1)?.suggestions?.[0]?.specialtyName).toBe(specialtyName);
});

it.each([
    ['Toa thuốc mới nhất của mình gồm gì?', 'Toa ấy dùng thế nào?'],
    ['Cho tôi coi đơn thuốc gần đây nhất', 'Bác sĩ dặn dùng đơn đó thế nào?'],
    ['don thuoc moi nhat cua toi', 'toa vua xem ghi huong dan gi'],
])('renders prescribed facts and keeps the earlier question when asking "%s" then "%s"', async (question, followUp) => {
    const details = "DT0402 · Ngày kê 02/12/2026 · Bác sĩ Phạm An\n- Thuốc mẫu · Hàm lượng 20 mg · Số lượng 8 · Cách dùng theo đơn.";
    post.mockImplementation(async (_path, body: { sessionId: string }) => reply(details, { sessionId: body.sessionId }));
    const { result } = renderHook(() => useAiBookingFlow(), { wrapper });
    await act(async () => result.current.handleSendMessage(question));
    const sessionId = post.mock.calls.at(-1)?.[1].sessionId;
    expect(result.current.messages.at(-1)?.content).toContain('DT0402');
    await act(async () => result.current.handleSendMessage(followUp));
    expect(post).toHaveBeenLastCalledWith('/ai/chat', expect.objectContaining({
        message: followUp, sessionId, context: expect.arrayContaining([expect.objectContaining({ role: 'user', content: question })])
    }), expect.anything());
    expect(result.current.messages.at(-1)?.content).toBe(details);
});

it.each([
    ['Mình còn hóa đơn nào chưa thanh toán?', 'Bạn không còn hóa đơn nào chưa thanh toán.'],
    ['Cho xem biên lai chờ thanh toán', 'Bạn không còn hóa đơn nào chưa thanh toán.'],
    ['hoa don chua thanh toan cua toi', 'Bạn không còn hóa đơn nào chưa thanh toán.'],
    ['Sáng tác một khổ lục bát về mưa', 'Câu hỏi này nằm ngoài phạm vi hỗ trợ của trợ lý ClinicCare.'],
    ['Giải thích luật chơi cờ vua', 'Câu hỏi này nằm ngoài phạm vi hỗ trợ của trợ lý ClinicCare.'],
    ['Gợi ý câu chuyện cho bức tranh mùa thu', 'Câu hỏi này nằm ngoài phạm vi hỗ trợ của trợ lý ClinicCare.'],
])('preserves the server wording for "%s"', async (question, message) => {
    post.mockResolvedValue(reply(message));
    const { result } = renderHook(() => useAiBookingFlow(), { wrapper });
    await act(async () => result.current.handleSendMessage(question));
    expect(result.current.messages.at(-1)?.content).toBe(message);
});

it.each(['Phòng khám mở cửa lúc nào?', 'Tôi muốn xem lịch của mình', 'Hóa đơn này đã thanh toán chưa?'])(
    'mentions the real booking draft only on an active 429 for "%s"', async (question) => {
        post.mockRejectedValue({ status: 429, message: 'Bạn đã gửi quá nhiều yêu cầu' });
        const { result } = renderHook(() => ({ flow: useAiBookingFlow(), chat: useChatContext() }), { wrapper });
        await act(async () => result.current.flow.handleSendMessage(question));
        expect(result.current.flow.messages.at(-1)?.content).toMatch(/quá nhiều/i);
        expect(result.current.flow.messages.at(-1)?.content).not.toMatch(/bản nháp/i);
        act(() => result.current.chat.setActiveDraft({ specialtyId: 3, specialtyName: 'Nhi khoa', isComplete: false }));
        await act(async () => result.current.flow.handleSendMessage(question));
        expect(result.current.flow.messages.at(-1)?.content).toMatch(/bản nháp đặt lịch vẫn được giữ nguyên/i);
    }
);
