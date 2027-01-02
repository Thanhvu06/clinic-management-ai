import { act, cleanup, fireEvent, render, screen, within } from '@testing-library/react';
import { ConfigProvider } from 'antd';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { MedicalChatWidget } from '../components/MedicalChatWidget';
import { ChatProvider } from '../contexts/ChatContext';
import { AssistantPage } from '../pages/assistant/AssistantPage';
import { getCalmGreeting, resolveUpcomingAppointmentNotice } from '../pages/assistant/assistantGreeting';
import '../theme/browserCompat';

const mocks = vi.hoisted(() => ({
    get: vi.fn(),
    post: vi.fn(),
    appointments: [] as Array<Record<string, unknown>>,
    closedDays: [] as Array<{ closedDate: string; reason: string }>,
    closedDaysError: false,
}));

vi.mock('../auth/AuthContext', () => ({
    useAuth: () => ({
        loading: false,
        identityVersion: 1,
        isAuthenticated: true,
        user: { userId: 'assistant-polish', fullName: 'Vũ Thị Mai', role: 'Patient' },
    }),
}));
vi.mock('../api/axiosClient', () => ({ default: { get: mocks.get, post: mocks.post } }));
vi.mock('../api/aiSuggestionApi', () => ({
    getCopilotSuggestions: async () => ({
        role: 'Patient',
        suggestions: [{ code: 'patient.start_booking', label: 'Đặt lịch khám' }],
    }),
}));

const ok = (data: unknown) => ({ success: true, message: '', data });

const mount = async (route = '/tro-ly') => {
    await act(async () => {
        render(
            <ConfigProvider theme={{ token: { motion: false } }}>
                <MemoryRouter initialEntries={[route]}>
                    <ChatProvider>
                        <MedicalChatWidget />
                        <Routes>
                            <Route path="/tro-ly" element={<AssistantPage />} />
                            <Route path="*" element={<p>Trang chủ</p>} />
                        </Routes>
                    </ChatProvider>
                </MemoryRouter>
            </ConfigProvider>
        );
    });
};

beforeEach(() => {
    vi.clearAllMocks();
    localStorage.clear();
    sessionStorage.clear();
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(new Date('2027-01-02T01:30:00Z')); // 08:30 VN
    HTMLElement.prototype.scrollIntoView = vi.fn();

    mocks.appointments = [];
    mocks.closedDays = [];
    mocks.closedDaysError = false;

    mocks.get.mockImplementation(async (url: string) => {
        if (url === '/locations') {
            return ok([{ id: 1, name: 'Phòng khám Thủ Dầu Một', address: 'Số 20 Trần Văn Ơn', phone: '0900 000 020', openingHours: 'Thứ 2 – Thứ 6: 08:00–17:00' }]);
        }
        if (url === '/assistant/data-use') {
            return ok({ externalProviderEnabled: false, externalProviderName: null });
        }
        if (url === '/appointments/online-eligibility') {
            return ok({ isBlocked: false });
        }
        if (url.startsWith('/appointments/my')) {
            return ok({ items: mocks.appointments });
        }
        if (url === '/clinic-closed-days') {
            if (mocks.closedDaysError) throw new Error('closed-days failed');
            return ok(mocks.closedDays);
        }
        if (url === '/specialties') {
            return ok([{ id: 4, specialtyName: 'Da liễu' }]);
        }
        return ok([]);
    });
    mocks.post.mockResolvedValue(ok({ message: 'Xin chào.', urgency: 'ROUTINE' }));
});

afterEach(() => {
    cleanup();
    vi.useRealTimers();
});

describe('Assistant greeting closed-day & status rules (item 1)', () => {
    it('flags a closed-day appointment conflict, marks Pending separately, and confirms Confirmed only', () => {
        const now = new Date('2027-01-02T02:00:00Z');
        const closed = new Set(['2027-01-04']);

        expect(resolveUpcomingAppointmentNotice(
            [{ appointmentDate: '2027-01-04', startTime: '10:00:00', status: 'Confirmed' }],
            closed,
            now
        )).toEqual({
            text: 'Lịch 04/01 lúc 10:00 trùng ngày phòng khám nghỉ',
            isClosedDayConflict: true,
        });

        expect(resolveUpcomingAppointmentNotice(
            [{ appointmentDate: '2027-01-05', startTime: '08:00:00', status: 'Pending' }],
            closed,
            now
        )).toEqual({
            text: 'Lịch 05/01 lúc 08:00 đang chờ xác nhận',
            isClosedDayConflict: false,
        });

        expect(resolveUpcomingAppointmentNotice(
            [{ appointmentDate: '2027-01-05', startTime: '08:00:00', status: 'Confirmed' }],
            closed,
            now
        )).toEqual({
            text: 'Bạn có lịch khám 05/01 lúc 08:00',
            isClosedDayConflict: false,
        });

        expect(getCalmGreeting('Nguyễn Đình Thành')).toBe('Chào Thành');
    });

    it('renders closed-day conflict message with link to /patient/appointments', async () => {
        mocks.appointments = [{ id: 10, appointmentDate: '2027-01-04', startTime: '10:00:00', status: 'Confirmed' }];
        mocks.closedDays = [{ closedDate: '2027-01-04', reason: 'Nghỉ bù Tết Dương lịch' }];

        await mount();
        expect(await screen.findAllByText('Lịch 04/01 lúc 10:00 trùng ngày phòng khám nghỉ')).not.toHaveLength(0);
        const rescheduleLinks = screen.getAllByRole('link', { name: 'Xem và đổi lịch' });
        expect(rescheduleLinks.length).toBeGreaterThan(0);
        expect(rescheduleLinks[0]).toHaveAttribute('href', '/patient/appointments');
    });

    it('renders pending wording when the next appointment is awaiting confirmation', async () => {
        mocks.appointments = [{ id: 11, appointmentDate: '2027-01-05', startTime: '08:00:00', status: 'Pending' }];

        await mount();
        expect(await screen.findAllByText('Lịch 05/01 lúc 08:00 đang chờ xác nhận')).not.toHaveLength(0);
        expect(screen.queryByText(/Bạn có lịch khám/)).not.toBeInTheDocument();
        expect(screen.queryByRole('link', { name: 'Xem và đổi lịch' })).not.toBeInTheDocument();
    });
});

describe('Calm emergency / self-harm mode (item 2) & updated prompt (item 3)', () => {
    it('shows the updated first-visit sample question', async () => {
        await mount();
        expect(screen.getByRole('button', { name: 'Đi khám lần đầu cần mang theo gì?' })).toBeInTheDocument();
        expect(screen.queryByRole('button', { name: 'Khám sức khỏe tổng quát cần chuẩn bị gì?' })).not.toBeInTheDocument();
    });

    it.each([
        ['emergency', { message: 'Dấu hiệu nguy hiểm. Hãy gọi 115 ngay.', urgency: 'EMERGENCY', actions: [{ id: 'act-115', type: 'CallEmergency', label: 'Gọi cấp cứu 115', payload: { targetUrl: 'tel:115' } }] }],
        ['self-harm', { message: 'Hãy gọi 115 nếu bạn đang gặp nguy hiểm.', urgency: 'ROUTINE', dialogueOutcome: 'SafetySelfHarm', actions: [{ id: 'act-115', type: 'CallEmergency', label: 'Gọi cấp cứu 115', payload: { targetUrl: 'tel:115' } }] }],
    ])('calms greeting, removes smiling mascot, hides specialty ask task on %s, and restores on clear chat', async (_label, reply) => {
        mocks.post.mockResolvedValueOnce(ok(reply));
        await mount();

        const input = screen.getByRole('textbox', { name: 'Nội dung tin nhắn gửi tới ClinicCare AI' });
        fireEvent.change(input, { target: { value: 'cần giúp khẩn cấp' } });
        fireEvent.click(screen.getByRole('button', { name: 'Gửi tin nhắn' }));

        expect(await screen.findByRole('link', { name: 'Gọi cấp cứu 115' })).toBeVisible();
        // Greeting loses "buổi ... vui vẻ"
        expect(screen.getByRole('heading', { level: 1, name: 'Chào Mai' })).toBeInTheDocument();
        expect(screen.queryByText(/buổi .* vui vẻ/i)).not.toBeInTheDocument();
        // No smiling mascot SVG anywhere on the page during safety
        expect(document.querySelectorAll('[data-assistant-avatar]')).toHaveLength(0);
        // Only the 4 balanced record-lookup links remain in tasks nav
        const nav = within(screen.getAllByRole('navigation', { name: 'Việc thường làm' })[0]);
        expect(nav.queryByRole('button', { name: 'Đặt lịch khám' })).not.toBeInTheDocument();
        expect(nav.queryByRole('button', { name: 'Nên khám khoa nào' })).not.toBeInTheDocument();
        expect(nav.getAllByRole('link')).toHaveLength(4);

        // Clearing chat restores warm greeting, mascot, and all 6 tasks
        fireEvent.click(screen.getByRole('button', { name: 'Làm mới cuộc trò chuyện' }));
        expect(await screen.findByRole('heading', { level: 1, name: 'Chào Mai, buổi sáng vui vẻ' })).toBeInTheDocument();
        expect(document.querySelectorAll('[data-assistant-avatar]').length).toBeGreaterThan(0);
        expect(nav.getByRole('button', { name: 'Đặt lịch khám' })).toBeInTheDocument();
        expect(nav.getByRole('button', { name: 'Nên khám khoa nào' })).toBeInTheDocument();
    });

    it('uses calm stethoscope header in the floating chat widget during safety', async () => {
        mocks.post.mockResolvedValueOnce(ok({
            message: 'Gọi 115 ngay.',
            urgency: 'EMERGENCY',
            actions: [{ id: 'act-115', type: 'CallEmergency', label: 'Gọi cấp cứu 115', payload: { targetUrl: 'tel:115' } }],
        }));
        await mount('/');
        fireEvent.click(screen.getByRole('button', { name: 'Mở Trợ lý ClinicCare AI' }));
        const dialog = screen.getByRole('dialog', { name: 'ClinicCare AI' });
        expect(dialog.querySelectorAll('[data-assistant-avatar]').length).toBeGreaterThan(0);

        fireEvent.change(within(dialog).getByRole('textbox', { name: 'Nội dung tin nhắn gửi tới ClinicCare AI' }), { target: { value: 'méo miệng nói đớ' } });
        fireEvent.click(within(dialog).getByRole('button', { name: 'Gửi tin nhắn' }));
        expect(await within(dialog).findByRole('link', { name: 'Gọi cấp cứu 115' })).toBeVisible();
        expect(dialog.querySelectorAll('[data-assistant-avatar]')).toHaveLength(0);
    });
});

describe('Chat textarea overflow scrolling (item 4)', () => {
    it('enables data-scrollable only when textarea scrollHeight exceeds 120px', async () => {
        await mount();
        const textarea = screen.getByRole('textbox', { name: 'Nội dung tin nhắn gửi tới ClinicCare AI' }) as HTMLTextAreaElement;

        let mockScrollHeight = 40;
        Object.defineProperty(textarea, 'scrollHeight', {
            configurable: true,
            get: () => mockScrollHeight,
        });

        expect(textarea).not.toHaveAttribute('data-scrollable');

        mockScrollHeight = 180;
        fireEvent.change(textarea, { target: { value: 'A'.repeat(400) } });
        expect(textarea).toHaveAttribute('data-scrollable', 'true');

        mockScrollHeight = 40;
        fireEvent.change(textarea, { target: { value: '' } });
        expect(textarea).not.toHaveAttribute('data-scrollable');
    });
});
