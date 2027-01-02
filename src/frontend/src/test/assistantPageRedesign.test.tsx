import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { ConfigProvider } from 'antd';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { MedicalChatWidget } from '../components/MedicalChatWidget';
import { ChatProvider } from '../contexts/ChatContext';
import { AssistantPage } from '../pages/assistant/AssistantPage';
import { formatNextUpcomingAppointment, getGivenName, getVietnamDayPart, getVietnamGreeting } from '../pages/assistant/assistantGreeting';
import '../theme/browserCompat';

const mocks = vi.hoisted(() => ({
    get: vi.fn(),
    post: vi.fn(),
    role: 'Patient' as string | null,
    fullName: 'Vũ Thị Mai',
    appointments: [] as Array<Record<string, unknown>>,
    appointmentsError: false,
    specialties: [
        { id: 4, specialtyName: 'Da liễu', consultationFee: 200000 },
        { id: 6, specialtyName: 'Tim mạch', consultationFee: 250000 },
        { id: 8, specialtyName: 'Nội tổng quát', consultationFee: 150000 },
    ] as Array<Record<string, unknown>>,
    specialtiesError: false,
    doctorsBySpecialty: {
        4: [
            { id: 41, fullName: 'Đinh Thị Yến', academicTitle: 'BS.CKI' },
            { id: 42, fullName: 'Phạm Văn Hùng', academicTitle: 'ThS.BS' },
            { id: 43, fullName: 'Trần Quốc Bảo', academicTitle: 'BS' },
        ],
    } as Record<number, Array<Record<string, unknown>>>,
    doctorsError: false,
    slotsByDoctor: {
        41: [
            { slotId: 411, doctorId: 41, slotDate: '2027-01-05', startTime: '08:00', endTime: '08:30', facilityId: 1, facilityName: 'Cơ sở 1' },
            { slotId: 412, doctorId: 41, slotDate: '2027-01-05', startTime: '09:00', endTime: '09:30', facilityId: 1, facilityName: 'Cơ sở 1' },
            { slotId: 413, doctorId: 41, slotDate: '2027-01-05', startTime: '10:00', endTime: '10:30', facilityId: 1, facilityName: 'Cơ sở 1' },
            { slotId: 414, doctorId: 41, slotDate: '2027-01-05', startTime: '14:00', endTime: '14:30', facilityId: 1, facilityName: 'Cơ sở 1' },
        ],
        42: [
            { slotId: 421, doctorId: 42, slotDate: '2027-01-05', startTime: '08:30', endTime: '09:00', facilityId: 1, facilityName: 'Cơ sở 1' },
            { slotId: 422, doctorId: 42, slotDate: '2027-01-05', startTime: '13:30', endTime: '14:00', facilityId: 1, facilityName: 'Cơ sở 1' },
        ],
        43: [
            { slotId: 431, doctorId: 43, slotDate: '2027-01-06', startTime: '08:00', endTime: '08:30', facilityId: 1, facilityName: 'Cơ sở 1' },
        ],
    } as Record<number, Array<Record<string, unknown>>>,
    slotsError: false,
}));

vi.mock('../auth/AuthContext', () => ({
    useAuth: () => ({
        loading: false,
        identityVersion: 1,
        isAuthenticated: Boolean(mocks.role),
        user: mocks.role ? { userId: 'assistant-redesign', fullName: mocks.fullName, role: mocks.role } : null,
    }),
}));
vi.mock('../api/axiosClient', () => ({ default: { get: mocks.get, post: mocks.post } }));
vi.mock('../api/aiSuggestionApi', () => ({
    getCopilotSuggestions: async () => ({
        role: 'Patient',
        suggestions: [
            { code: 'patient.start_booking', label: 'Đặt lịch khám' },
            { code: 'patient.my_appointments', label: 'Lịch hẹn của tôi' },
        ],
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
                            <Route path="*" element={<p>Trang khác</p>} />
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
    vi.setSystemTime(new Date('2027-01-02T01:30:00Z')); // 08:30 Vietnam time
    HTMLElement.prototype.scrollIntoView = vi.fn();

    mocks.role = 'Patient';
    mocks.fullName = 'Vũ Thị Mai';
    mocks.appointments = [];
    mocks.appointmentsError = false;
    mocks.specialtiesError = false;
    mocks.doctorsError = false;
    mocks.slotsError = false;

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
            if (mocks.appointmentsError) throw new Error('appointments failed');
            return ok({ items: mocks.appointments });
        }
        if (url === '/specialties') {
            if (mocks.specialtiesError) throw new Error('specialties failed');
            return ok(mocks.specialties);
        }
        const bySpec = /^\/specialties\/(\d+)\/doctors$/.exec(url);
        if (bySpec) {
            if (mocks.doctorsError) throw new Error('doctors failed');
            return ok(mocks.doctorsBySpecialty[Number(bySpec[1])] ?? []);
        }
        const byDoc = /^\/doctors\/(\d+)\/available-slots/.exec(url);
        if (byDoc) {
            if (mocks.slotsError) throw new Error('slots failed');
            return ok(mocks.slotsByDoctor[Number(byDoc[1])] ?? []);
        }
        return ok([]);
    });
    mocks.post.mockResolvedValue(ok({ message: 'Xin chào.', urgency: 'ROUTINE' }));
});

afterEach(() => {
    cleanup();
    vi.useRealTimers();
});

describe('Vietnam time-of-day greeting helpers', () => {
    it.each([
        ['2027-01-02T01:00:00Z', 'sáng'],  // 08:00 VN
        ['2027-01-02T05:00:00Z', 'trưa'],  // 12:00 VN
        ['2027-01-02T08:30:00Z', 'chiều'], // 15:30 VN
        ['2027-01-02T13:00:00Z', 'tối'],   // 20:00 VN
        ['2027-01-02T20:00:00Z', 'tối'],   // 03:00 VN
    ])('maps %s to buổi %s', (iso, expected) => {
        expect(getVietnamDayPart(new Date(iso))).toBe(expected);
        expect(getVietnamGreeting('Nguyễn Văn An', new Date(iso))).toBe(`Chào An, buổi ${expected} vui vẻ`);
    });

    it('falls back to "bạn" when name is empty', () => {
        expect(getGivenName('')).toBe('bạn');
        expect(getGivenName(null)).toBe('bạn');
    });

    it('picks the earliest future active appointment and ignores past or cancelled ones', () => {
        const now = new Date('2027-01-02T02:00:00Z'); // 09:00 VN
        expect(formatNextUpcomingAppointment([
            { appointmentDate: '2027-01-01', startTime: '08:00', status: 'Confirmed' },
            { appointmentDate: '2027-01-03', startTime: '09:00', status: 'Cancelled' },
            { appointmentDate: '2027-01-06', startTime: '14:00', status: 'Confirmed' },
            { appointmentDate: '2027-01-05', startTime: '08:00:00', status: 'Pending' },
        ], now)).toBe('Bạn có lịch khám 05/01 lúc 08:00');
    });
});

describe('Assistant page redesign', () => {
    it('shows the Vietnam-time greeting and nearest upcoming appointment, or fallback when empty or failed', async () => {
        mocks.appointments = [
            { id: 1, appointmentDate: '2027-01-05', startTime: '08:00:00', status: 'Confirmed' },
            { id: 2, appointmentDate: '2027-01-08', startTime: '14:00:00', status: 'Pending' },
        ];
        await mount();
        expect(screen.getByRole('heading', { level: 1, name: 'Chào Mai, buổi sáng vui vẻ' })).toBeInTheDocument();
        expect(await screen.findAllByText('Bạn có lịch khám 05/01 lúc 08:00')).not.toHaveLength(0);

        cleanup();
        mocks.appointments = [];
        await mount();
        expect(screen.getAllByText('Mình giúp bạn đặt lịch và tra cứu hồ sơ').length).toBeGreaterThan(0);

        cleanup();
        mocks.appointmentsError = true;
        await mount();
        expect(screen.getAllByText('Mình giúp bạn đặt lịch và tra cứu hồ sơ').length).toBeGreaterThan(0);
    });

    it('renders 6 separated task cards with accessible names preserved and descriptions linked via aria-describedby', async () => {
        await mount();
        const nav = within(screen.getAllByRole('navigation', { name: 'Việc thường làm' })[0]);

        const expectedButtons: Array<[string, string]> = [
            ['Đặt lịch khám', 'Chọn khoa, ngày, giờ'],
            ['Nên khám khoa nào', 'Kể triệu chứng của bạn'],
        ];
        for (const [name, desc] of expectedButtons) {
            const btn = nav.getByRole('button', { name });
            expect(btn).toHaveAccessibleDescription(desc);
        }

        const expectedLinks: Array<[string, string, string]> = [
            ['Lịch hẹn của tôi', '/patient/appointments', 'Xem, đổi, hủy lịch'],
            ['Kết quả xét nghiệm', '/patient/diagnostic-results', 'Xét nghiệm, siêu âm'],
            ['Đơn thuốc', '/patient/prescriptions', 'Thuốc bác sĩ đã kê'],
            ['hóa đơn', '/patient/invoices', 'Chi phí, thanh toán'],
        ];
        for (const [name, href, desc] of expectedLinks) {
            const link = nav.getByRole('link', { name });
            expect(link).toHaveAttribute('href', href);
            expect(link).toHaveAccessibleDescription(desc);
        }
        expect(nav.getByText('Hóa đơn')).toBeInTheDocument();
    });

    it('loads specialty pills and opens the booking modal with the clicked specialty pre-selected', async () => {
        await mount();
        const specRegion = await screen.findByRole('region', { name: 'Chọn nhanh chuyên khoa' });
        const dermatologyPill = within(specRegion).getByRole('button', { name: 'Da liễu' });
        expect(within(specRegion).getByRole('button', { name: 'Tim mạch' })).toBeInTheDocument();

        fireEvent.click(dermatologyPill);
        const dialog = await screen.findByRole('dialog', { name: 'Đặt lịch khám' });
        expect(await within(dialog).findByText('Da liễu', { selector: '.ant-select-content *, .ant-select-content' })).toBeInTheDocument();
    });

    it('shows InlineError with retry when specialty pills fail to load', async () => {
        mocks.specialtiesError = true;
        await mount();
        expect(await screen.findByText('Không tải được danh sách chuyên khoa')).toBeInTheDocument();
        mocks.specialtiesError = false;
        fireEvent.click(screen.getByRole('button', { name: 'Thử lại' }));
        expect(await screen.findByRole('button', { name: 'Da liễu' })).toBeInTheDocument();
    });

    it('shows up to 2 earliest doctors and 3 slots each under a single-specialty reply and opens booking form with exact slotId', async () => {
        mocks.post.mockResolvedValueOnce(ok({
            message: 'Triệu chứng ngứa và nổi mẩn thường phù hợp khám Da liễu.',
            urgency: 'ROUTINE',
            specialtySuggestions: [{ specialtyId: 4, specialtyCode: 'DL', specialtyName: 'Da liễu', rank: 1, reason: 'Dấu hiệu bạn nêu: ngứa, nổi mẩn' }],
            actions: [],
        }));
        await mount();
        fireEvent.click(screen.getByRole('button', { name: 'Tôi bị ngứa và nổi mẩn, nên khám khoa nào?' }));

        const doctorBox = await screen.findByLabelText('Bác sĩ có giờ trống sớm nhất khoa Da liễu');
        const doctorGroups = within(doctorBox).getAllByRole('group');
        expect(doctorGroups).toHaveLength(2);
        expect(within(doctorBox).getByText('BS.CKI Đinh Thị Yến')).toBeInTheDocument();
        expect(within(doctorBox).getByText('ThS.BS Phạm Văn Hùng')).toBeInTheDocument();
        expect(within(doctorBox).queryByText(/Trần Quốc Bảo/)).not.toBeInTheDocument();

        const firstDocSlots = within(doctorGroups[0]).getAllByRole('button');
        expect(firstDocSlots).toHaveLength(3);
        expect(firstDocSlots.map(btn => btn.textContent)).toEqual(['08:00 · 05/01', '09:00 · 05/01', '10:00 · 05/01']);

        // Click slot 412 (09:00 · 05/01) and confirm it opens the booking modal pre-selected without auto-booking
        fireEvent.click(firstDocSlots[1]);
        const dialog = await screen.findByRole('dialog', { name: 'Đặt lịch khám' });
        await waitFor(() => expect(within(dialog).getByRole('button', { name: '09:00' })).toHaveAttribute('aria-pressed', 'true'));
        expect(mocks.post.mock.calls.filter(call => call[0] === '/appointments')).toHaveLength(0);
    });

    it('keeps the existing specialty card when doctor or slot API fails or has no slots', async () => {
        mocks.slotsError = true;
        mocks.post.mockResolvedValueOnce(ok({
            message: 'Bạn nên khám Da liễu.',
            urgency: 'ROUTINE',
            specialtySuggestions: [{ specialtyId: 4, specialtyCode: 'DL', specialtyName: 'Da liễu', rank: 1, reason: 'Ngứa da' }],
            actions: [],
        }));
        await mount();
        fireEvent.click(screen.getByRole('button', { name: 'Tôi bị ngứa và nổi mẩn, nên khám khoa nào?' }));
        expect(await screen.findByRole('button', { name: 'Xem lịch khám khoa Da liễu' })).toBeInTheDocument();
        expect(screen.queryByLabelText(/Bác sĩ có giờ trống sớm nhất/)).not.toBeInTheDocument();
    });

    it('does not fetch doctors or show avatar or specialty pills for emergency replies', async () => {
        mocks.post.mockResolvedValueOnce(ok({
            message: 'Dấu hiệu méo miệng nói đớ là tình huống khẩn cấp. Hãy gọi 115 ngay.',
            urgency: 'EMERGENCY',
            specialtySuggestions: [{ specialtyId: 4, specialtyCode: 'DL', specialtyName: 'Da liễu', rank: 1, reason: 'Test' }],
            actions: [{ id: 'act-115', type: 'CallEmergency', label: 'Gọi cấp cứu 115', payload: { targetUrl: 'tel:115' } }],
        }));
        await mount();
        const input = screen.getByRole('textbox', { name: 'Nội dung tin nhắn gửi tới ClinicCare AI' });
        fireEvent.change(input, { target: { value: 'ba em tự nhiên méo miệng nói đớ luôn' } });
        fireEvent.click(screen.getByRole('button', { name: 'Gửi tin nhắn' }));

        expect(await screen.findByRole('link', { name: 'Gọi cấp cứu 115' })).toBeVisible();
        expect(mocks.get.mock.calls.filter(call => String(call[0]).includes('/doctors'))).toHaveLength(0);
        expect(screen.queryByLabelText(/Bác sĩ có giờ trống sớm nhất/)).not.toBeInTheDocument();
        expect(screen.queryByRole('region', { name: 'Chọn nhanh chuyên khoa' })).not.toBeInTheDocument();
        expect(document.querySelectorAll('a[href="tel:115"]')).toHaveLength(1);
        const emergencyBubble = screen.getByRole('alert').closest('[data-chat-bubble]')!;
        expect(emergencyBubble.parentElement?.querySelector('svg[viewBox="0 0 96 96"]')).toBeNull();
    });
});
