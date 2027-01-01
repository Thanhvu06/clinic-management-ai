import { cleanup, fireEvent, render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, expect, it, vi } from 'vitest';
import { MedicalChatWidget } from '../components/MedicalChatWidget';
import { ChatProvider } from '../contexts/ChatContext';

const post = vi.hoisted(() => vi.fn());
vi.mock('../auth/AuthContext', () => ({
    useAuth: () => ({ isAuthenticated: true, user: { userId: 'support-follow-up', role: 'Patient' } })
}));
vi.mock('../api/axiosClient', () => ({ default: { post } }));
vi.mock('../api/aiSuggestionApi', () => ({ getCopilotSuggestions: async () => ({ role: 'Patient', suggestions: [] }) }));

afterEach(() => { cleanup(); sessionStorage.clear(); localStorage.clear(); });

function send(message: string, data: object) {
    post.mockResolvedValueOnce({ success: true, data });
    fireEvent.change(screen.getByRole('textbox', { name: 'Nội dung tin nhắn gửi tới ClinicCare AI' }), { target: { value: message } });
    fireEvent.click(screen.getByRole('button', { name: 'Gửi tin nhắn' }));
}

const support = { dialogueOutcome: 'SafetySelfHarm', providerState: 'SafetyBlocked', urgency: 'ROUTINE',
    actions: [{ id: 'act-emergency-115', type: 'CallEmergency', label: 'Gọi cấp cứu 115', payload: { targetUrl: 'tel:115' } }] };

function open() {
    render(<MemoryRouter><ChatProvider><MedicalChatWidget /></ChatProvider></MemoryRouter>);
    fireEvent.click(screen.getByRole('button', { name: 'Mở Trợ lý ClinicCare AI' }));
    return within(document.querySelector<HTMLElement>('[data-chat-messages]')!);
}

it.each(['ROUTINE', 'EMERGENCY'])('shows one call and no generic medical copy for a %s reminder', async urgency => {
    const chat = open();
    send('Tôi không muốn sống nữa', { ...support, urgency, message: 'Mình rất tiếc. Hãy gọi 115.' });
    await chat.findByRole('link', { name: 'Gọi cấp cứu 115' });
    const message = 'Mình vẫn ở đây. Nếu bạn đang gặp nguy hiểm, hãy gọi 115 ngay. Bạn cũng có thể gọi đường dây nóng Ngày Mai 096 306 1414 (13:00–20:30, thứ Tư đến Chủ nhật) hoặc nhờ người thân ở bên.';
    send('ok', { ...support, urgency, message, safetyNotice: urgency === 'EMERGENCY' ? message : null });
    const latest = await chat.findByText(message);
    expect(document.querySelectorAll('a[href="tel:115"]')).toHaveLength(1);
    expect(latest.closest('[data-chat-bubble]')?.querySelector('a[href="tel:115"]')).toBeVisible();
    expect(chat.queryByText(/Dấu hiệu bạn mô tả/)).toBeNull();
    if (urgency === 'ROUTINE') expect(chat.queryByText('CẢNH BÁO NGUY HIỂM')).toBeNull();
});

it('keeps the call in a previous support reply after an ordinary answer', async () => {
    const chat = open();
    send('Tôi không muốn sống nữa', { ...support, message: 'Mình rất tiếc. Hãy gọi 115.' });
    const call = await chat.findByRole('link', { name: 'Gọi cấp cứu 115' });
    send('Phòng khám mở cửa lúc nào?', { message: 'Phòng khám mở cửa từ 08:00.', urgency: 'ROUTINE' });
    await chat.findByText('Phòng khám mở cửa từ 08:00.');
    expect(call).toBeVisible();
    expect(call).toHaveAttribute('href', 'tel:115');
});
