import { cleanup, fireEvent, render as renderPage, screen, waitFor } from '@testing-library/react';
import { ConfigProvider } from 'antd';
import type { ReactNode } from 'react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import axiosClient from '../api/axiosClient';
import { BookAppointment } from '../pages/patient/BookAppointment';
import { PublicLanding } from '../pages/public/PublicLanding';
import { LocationsList } from '../pages/public/LocationsList';
import { ClinicContact } from '../pages/assistant/ClinicContact';
import { formatUpcomingClosedDays } from '../components/common/UpcomingClosedDaysNote';

vi.mock('../api/axiosClient', () => ({
    default: { get: vi.fn(), post: vi.fn(), put: vi.fn(), patch: vi.fn(), delete: vi.fn() },
}));
vi.mock('../auth/AuthContext', () => ({
    useAuth: () => ({ user: { id: 'pat-1', userId: 'pat-1', fullName: 'Nguyễn Đình Thành', role: 'Patient' }, isAuthenticated: true, loading: false }),
}));
vi.mock('../contexts/ChatContext', () => ({
    useChatContext: () => ({
        activeDraft: null,
        setActiveDraft: vi.fn(),
        pendingSpecialtyId: null,
        setPendingSpecialtyId: vi.fn(),
        bookingForm: null,
        closeBookingForm: vi.fn(),
        closeChat: vi.fn(),
        openChat: vi.fn(),
        isChatOpen: false,
    }),
    buildStandardBookingPayloadFingerprint: () => 'fp',
    readPersistedBookingAttempt: () => null,
    removePersistedBookingAttempt: vi.fn(),
    writePersistedBookingAttempt: vi.fn(),
}));
vi.mock('../api/onlineBookingEligibilityApi', () => ({
    getOnlineBookingEligibility: vi.fn(async () => ({ success: true, data: { canBookOnline: true } })),
}));

const get = vi.mocked(axiosClient.get);
const render = (ui: ReactNode, initialEntry = '/') =>
    renderPage(
        <ConfigProvider theme={{ token: { motion: false } }}>
            <MemoryRouter initialEntries={[initialEntry]}>{ui}</MemoryRouter>
        </ConfigProvider>
    );

const sampleLocation = {
    id: 1,
    code: 'CS01',
    name: 'ClinicCare Cơ sở 1',
    address: '123 Nguyễn Văn Cừ, Quận 5',
    city: 'TP.HCM',
    phone: '028 3838 1234',
    openingHours: 'Thứ 2 – Thứ 6: 08:00–17:00 · Thứ 7: 08:00–11:30 · Chủ nhật nghỉ',
    features: [],
};

const closedDaysFixture = [{ closedDate: '2027-01-01', reason: 'Tết Dương lịch' }];

beforeEach(() => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(new Date('2026-12-28T09:00:00+07:00'));
    vi.resetAllMocks();
});

afterEach(() => {
    cleanup();
    vi.useRealTimers();
});

describe('Patient closed-days UI', () => {
    it('BookAppointment shows exact closed-day reason (never "không còn chỗ") when URL date or picked date is closed', async () => {
        get.mockImplementation(async (url: string) => {
            if (url === '/clinic-closed-days') return { success: true, data: closedDaysFixture };
            if (url === '/specialties') return { success: true, data: [{ id: 1, specialtyName: 'Nội tổng quát', consultationFee: 200000 }] };
            if (url === '/specialties/1/doctors') return { success: true, data: [{ id: 10, fullName: 'Nguyễn Minh Khải', academicTitle: 'BS.CKI' }] };
            if (url === '/doctors/10/available-slots') {
                return {
                    success: true,
                    data: [{ slotId: 101, doctorId: 10, slotDate: '2026-12-29', startTime: '09:00:00', endTime: '09:30:00' }],
                };
            }
            return { success: true, data: [] };
        });

        render(<BookAppointment />, '/patient/book?specialtyId=1&date=2027-01-01');

        expect(await screen.findByText('Phòng khám nghỉ ngày 01/01/2027 (Tết Dương lịch). Bạn vui lòng chọn ngày khác.')).toBeInTheDocument();
        expect(screen.queryByText(/không còn chỗ/)).not.toBeInTheDocument();

        // Picking an open date restores selection; picking the closed date again shows the closed reason.
        const dateInput = screen.getByLabelText('Chọn ngày khác');
        fireEvent.change(dateInput, { target: { value: '29/12/2026' } });
        fireEvent.blur(dateInput);
        await waitFor(() => expect(screen.queryByText(/Phòng khám nghỉ ngày 01\/01\/2027/)).not.toBeInTheDocument());

        fireEvent.change(dateInput, { target: { value: '01/01/2027' } });
        fireEvent.blur(dateInput);
        expect(await screen.findByText('Phòng khám nghỉ ngày 01/01/2027 (Tết Dương lịch). Bạn vui lòng chọn ngày khác.')).toBeInTheDocument();
        expect(screen.queryByText(/không còn chỗ/)).not.toBeInTheDocument();
    });

    it('PublicLanding shows upcoming closed days next to opening hours when present and hides them when empty', async () => {
        get.mockImplementation(async (url: string) => {
            if (url === '/locations') return { success: true, data: [{ ...sampleLocation, upcomingClosedDays: closedDaysFixture }] };
            if (url === '/public/medicines') return { success: true, data: { items: [] } };
            return { success: true, data: [] };
        });

        render(<PublicLanding />);
        expect((await screen.findAllByText(/Ngày nghỉ sắp tới: 01\/01\/2027 \(Tết Dương lịch\)/)).length).toBeGreaterThan(0);

        cleanup();
        get.mockImplementation(async (url: string) => {
            if (url === '/locations') return { success: true, data: [{ ...sampleLocation, upcomingClosedDays: [] }] };
            if (url === '/public/medicines') return { success: true, data: { items: [] } };
            return { success: true, data: [] };
        });

        render(<PublicLanding />);
        await screen.findByText(sampleLocation.name);
        expect(screen.queryByText(/Ngày nghỉ sắp tới/)).not.toBeInTheDocument();
    });

    it('LocationsList and ClinicContact (/tro-ly) show upcoming closed-day line only when non-empty', async () => {
        get.mockImplementation(async (url: string) => {
            if (url === '/locations') return { success: true, data: [{ ...sampleLocation, upcomingClosedDays: closedDaysFixture }] };
            return { success: true, data: [] };
        });

        render(<LocationsList />);
        expect(await screen.findByText('Ngày nghỉ sắp tới: 01/01/2027 (Tết Dương lịch)')).toBeInTheDocument();

        cleanup();
        render(<ClinicContact />);
        expect(await screen.findByText('Ngày nghỉ sắp tới: 01/01/2027 (Tết Dương lịch)')).toBeInTheDocument();

        cleanup();
        get.mockImplementation(async (url: string) => {
            if (url === '/locations') return { success: true, data: [{ ...sampleLocation, upcomingClosedDays: [] }] };
            return { success: true, data: [] };
        });

        render(<ClinicContact />);
        await screen.findByText(sampleLocation.name);
        expect(screen.queryByText(/Ngày nghỉ sắp tới/)).not.toBeInTheDocument();
    });

    it('groups consecutive closed days with the same reason and summarizes more than 2 items', async () => {
        const sevenDays = [
            '2027-02-06', '2027-02-07', '2027-02-08', '2027-02-09', '2027-02-10', '2027-02-11', '2027-02-12',
        ].map(closedDate => ({ closedDate, reason: 'Nghỉ Tết' }));

        expect(formatUpcomingClosedDays(sevenDays)).toBe('06/02 – 12/02/2027 (Nghỉ Tết)');

        expect(formatUpcomingClosedDays([
            { closedDate: '2026-12-31', reason: 'Nghỉ Tết Dương lịch' },
            { closedDate: '2027-01-01', reason: 'Nghỉ Tết Dương lịch' },
        ])).toBe('31/12/2026 – 01/01/2027 (Nghỉ Tết Dương lịch)');

        expect(formatUpcomingClosedDays([
            { closedDate: '2027-01-01', reason: 'Tết Dương lịch' },
            { closedDate: '2027-01-02', reason: 'Nghỉ bù' },
        ])).toBe('01/01/2027 (Tết Dương lịch), 02/01/2027 (Nghỉ bù)');

        expect(formatUpcomingClosedDays([
            { closedDate: '2027-01-01', reason: 'Tết Dương lịch' },
            ...sevenDays,
            { closedDate: '2027-04-30', reason: 'Giải phóng miền Nam' },
            { closedDate: '2027-05-01', reason: 'Quốc tế Lao động' },
        ])).toBe('01/01/2027 (Tết Dương lịch), 06/02 – 12/02/2027 (Nghỉ Tết) và 2 ngày khác');

        get.mockImplementation(async (url: string) => {
            if (url === '/locations') return { success: true, data: [{ ...sampleLocation, upcomingClosedDays: sevenDays }] };
            if (url === '/public/medicines') return { success: true, data: { items: [] } };
            return { success: true, data: [] };
        });

        render(<PublicLanding />);
        expect((await screen.findAllByText(/Ngày nghỉ sắp tới: 06\/02 – 12\/02\/2027 \(Nghỉ Tết\)/)).length).toBeGreaterThan(0);
    });
});
