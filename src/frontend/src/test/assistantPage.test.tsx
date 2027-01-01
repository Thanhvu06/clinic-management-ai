import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { ConfigProvider } from 'antd';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { MedicalChatWidget } from '../components/MedicalChatWidget';
import { ChatProvider } from '../contexts/ChatContext';
import { AssistantPage } from '../pages/assistant/AssistantPage';
import '../theme/browserCompat';

const mocks = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), role: 'Patient' as string | null, external: false as boolean | 'error' }));
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ loading: false, identityVersion: 1, isAuthenticated: Boolean(mocks.role), user: mocks.role ? { userId: 'assistant-page', fullName: 'Vũ Thị Mai', role: mocks.role } : null }) }));
vi.mock('../api/axiosClient', () => ({ default: { get: mocks.get, post: mocks.post } }));
vi.mock('../api/aiSuggestionApi', () => ({ getCopilotSuggestions: async () => ({ role: 'Patient', suggestions: ['start_booking', 'my_appointments', 'my_visits', 'my_diagnostic_results', 'my_bills'].map(code => ({ code: `patient.${code}`, label: code })) }) }));

const ok = (data: unknown) => ({ success: true, message: '', data });
const mount = async (route = '/tro-ly') => {
    await act(async () => { render(<ConfigProvider theme={{ token: { motion: false } }}><MemoryRouter initialEntries={[route]}><ChatProvider><MedicalChatWidget /><Routes>
        <Route path="/tro-ly" element={<AssistantPage />} /><Route path="/forbidden" element={<p>Không có quyền</p>} /><Route path="*" element={<p>Trang khác</p>} />
    </Routes></ChatProvider></MemoryRouter></ConfigProvider>); });
};

beforeEach(() => {
    vi.clearAllMocks(); localStorage.clear(); sessionStorage.clear(); mocks.role = 'Patient'; mocks.external = false;
    HTMLElement.prototype.scrollIntoView = vi.fn();
    mocks.get.mockImplementation(async (url: string) => {
        if (url === '/locations') return ok([{ id: 1, name: 'Phòng khám Thủ Dầu Một', address: 'Số 20 Trần Văn Ơn', phone: '0900 000 020', openingHours: 'Thứ 2 – Thứ 6: 08:00–17:00' }]);
        if (url === '/assistant/data-use') { if (mocks.external === 'error') throw new Error('offline'); return ok({ externalProviderEnabled: mocks.external, externalProviderName: mocks.external ? 'Gemini' : null }); }
        if (url === '/appointments/online-eligibility') return ok({ isBlocked: false });
        return ok([]);
    });
    mocks.post.mockResolvedValue(ok({ message: 'Phòng khám mở cửa từ 08:00.', urgency: 'ROUTINE' }));
});
afterEach(cleanup);

describe('Assistant page', () => {
    it('offers the six everyday tasks, real contact details and at most four questions', async () => {
        await mount();
        const tasks = within(screen.getAllByRole('navigation', { name: 'Việc thường làm' })[0]);
        for (const name of ['Đặt lịch khám', 'Nên khám khoa nào']) expect(tasks.getByRole('button', { name })).toBeInTheDocument();
        for (const [name, href] of [['Lịch hẹn của tôi', '/patient/appointments'], ['Kết quả xét nghiệm', '/patient/diagnostic-results'], ['Đơn thuốc', '/patient/prescriptions'], ['hóa đơn', '/patient/invoices'], ['Cấp cứu 115', 'tel:115']])
            expect(tasks.getByRole('link', { name })).toHaveAttribute('href', href);
        const contact = within(await screen.findByRole('region', { name: 'Giờ làm việc và liên hệ' }));
        expect(contact.getByText('Thứ 2 – Thứ 6: 08:00–17:00')).toBeInTheDocument();
        expect(contact.getByRole('link', { name: '0900 000 020' })).toHaveAttribute('href', 'tel:0900000020');
        expect(screen.getByText('Thông tin tham khảo, không thay thế bác sĩ.')).toBeInTheDocument();
        expect(screen.getByRole('heading', { name: 'Bạn cần giúp gì hôm nay?' })).toBeInTheDocument();
        expect(screen.getAllByRole('button').filter(button => button.textContent?.endsWith('?'))).toHaveLength(4);
    });

    it('has no floating button and opens the same booking form', async () => {
        await mount();
        expect(screen.queryByRole('button', { name: 'Mở Trợ lý ClinicCare AI' })).not.toBeInTheDocument();
        fireEvent.click(screen.getAllByRole('button', { name: 'Đặt lịch khám' })[0]);
        expect(await screen.findByRole('dialog', { name: 'Đặt lịch khám' })).toBeInTheDocument();
    });

    it('keeps the conversation shared with the bubble and shows at most three suggestions under a reply', async () => {
        await mount();
        fireEvent.click(screen.getByRole('button', { name: 'Phòng khám mở cửa lúc nào?' }));
        expect(await within(document.querySelector<HTMLElement>('[data-chat-messages]')!).findByText('Phòng khám mở cửa từ 08:00.')).toBeInTheDocument();
        await waitFor(() => expect(document.querySelectorAll('[data-suggestion-code]')).toHaveLength(3));
        cleanup(); await mount('/');
        fireEvent.click(screen.getByRole('button', { name: 'Mở Trợ lý ClinicCare AI' }));
        expect(within(screen.getByRole('dialog', { name: 'ClinicCare AI' })).getByText('Phòng khám mở cửa từ 08:00.')).toBeInTheDocument();
    });

    it('invites a visitor to sign in and never shows a conversation', async () => {
        mocks.role = null; await mount();
        expect(screen.getByRole('heading', { name: 'Đăng nhập để trò chuyện với trợ lý' })).toBeInTheDocument();
        expect(screen.queryByRole('textbox')).not.toBeInTheDocument();
        fireEvent.click(screen.getAllByRole('button', { name: 'Đặt lịch khám' })[0]);
        expect(screen.getByRole('button', { name: 'Đăng nhập tài khoản Bệnh nhân' })).toHaveFocus();
    });

    it.each(['Doctor', 'Receptionist', 'Admin', 'Pharmacist', 'DiagnosticTechnician', 'LabSupervisor'])('keeps %s out', async role => {
        mocks.role = role; await mount();
        expect(screen.getByText('Không có quyền')).toBeInTheDocument();
        expect(mocks.post).not.toHaveBeenCalled();
    });

    it.each([
        [false, /xử lý trên máy chủ của phòng khám/, /được gửi/],
        [true, /Gemini, một dịch vụ ngoài phòng khám\. Nội dung câu hỏi có thể được gửi tới/, /xử lý trên máy chủ của phòng khám/],
        ['error' as const, /có thể được gửi ra ngoài phòng khám/, /xử lý trên máy chủ của phòng khám/]
    ])('explains data use from the server status (external provider: %s)', async (external, shown, hidden) => {
        mocks.external = external; await mount();
        expect((await screen.findAllByText(shown)).length).toBeGreaterThan(0);
        expect(screen.queryByText(hidden)).not.toBeInTheDocument();
    });
});

it.each(['EMERGENCY', 'ROUTINE'])('shows one 115 link on the whole page for %s safety', async urgency => {
    mocks.post.mockResolvedValueOnce(ok({ message: 'Gọi 115 ngay.', urgency, dialogueOutcome: 'SafetySelfHarm',
        actions: [{ id: 'act-emergency-115', type: 'CallEmergency', label: 'Gọi cấp cứu 115', payload: { targetUrl: 'tel:115' } }] }));
    await mount();
    fireEvent.change(screen.getByRole('textbox', { name: 'Nội dung tin nhắn gửi tới ClinicCare AI' }), { target: { value: 'Tôi không muốn sống nữa' } });
    fireEvent.click(screen.getByRole('button', { name: 'Gửi tin nhắn' }));
    expect(await screen.findByRole('link', { name: 'Gọi cấp cứu 115' })).toBeVisible();
    expect(document.querySelectorAll('a[href="tel:115"]')).toHaveLength(1);
    expect(document.querySelectorAll('[data-suggestion-code]')).toHaveLength(0);
});
