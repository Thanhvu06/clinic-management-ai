import { act, cleanup, fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { BookAppointment } from '../pages/patient/BookAppointment';
import { ChatProvider } from '../contexts/ChatContext';
import { chooseDay, chooseDoctor, chooseSpecialty, dayButton } from './bookingFormInput';

const mocks = vi.hoisted(() => ({ get: vi.fn(), showAlert: vi.fn() }));
vi.mock('../api/axiosClient', () => ({ default: { get: mocks.get } }));
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ user: { userId: 'date-patient', role: 'Patient' }, isAuthenticated: true }) }));
vi.mock('../contexts/DialogContext', () => ({ useDialog: () => ({ showAlert: mocks.showAlert }) }));

const today = '2026-11-27';
const available = (slotDate: string, startTime: string) => ({ slotId: Number(slotDate.slice(-2)), doctorId: 2, slotDate, startTime, endTime: '22:30' });
type Slot = ReturnType<typeof available>;
const success = (data: unknown) => ({ success: true, data });

function mockSlots(slots: Slot[]) {
    mocks.get.mockImplementation(async (url: string) => {
        if (url === '/appointments/online-eligibility') return success({ isBlocked: false });
        if (url === '/specialties') return success([{ id: 1, specialtyName: 'Nội tổng quát' }]);
        if (url === '/specialties/1/doctors') return success([{ id: 2, fullName: 'Nguyễn Minh Khải', specialtyId: 1 }]);
        const params = new URL(url, 'http://localhost').searchParams;
        const from = params.get('fromDate')!;
        const to = params.get('toDate')!;
        return success(slots.filter(slot => slot.slotDate >= from && slot.slotDate <= to));
    });
}

async function chooseClinician() {
    render(<MemoryRouter initialEntries={['/patient/book']}><ChatProvider><BookAppointment /></ChatProvider></MemoryRouter>);
    await chooseSpecialty('Nội tổng quát');
    await chooseDoctor('Nguyễn Minh Khải');
}

beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
    mocks.get.mockReset();
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(new Date('2026-11-26T18:30:00Z'));
});
afterEach(() => {
    cleanup();
    vi.useRealTimers();
});

it('uses today in Vietnam when the server returns a bookable slot for today', async () => {
    mockSlots([available('2026-11-29', '08:00'), available(today, '16:30')]);
    await chooseClinician();
    expect(await screen.findByRole('button', { name: '16:30' })).toHaveAttribute('aria-pressed', 'false');
    expect(await dayButton(today)).toHaveAttribute('aria-pressed', 'true');
    expect(screen.queryByRole('button', { name: '08:00' })).not.toBeInTheDocument();
    expect(mocks.get).toHaveBeenCalledWith('/doctors/2/available-slots?fromDate=2026-11-27&toDate=2026-12-28&specialtyId=1');
});

it('skips multiple empty days and shows the earliest returned day', async () => {
    mockSlots([available('2026-12-03', '08:00'), available('2026-12-01', '17:00')]);
    await chooseClinician();
    expect(await screen.findByRole('button', { name: '17:00' })).toBeInTheDocument();
    expect(await dayButton('2026-12-01')).toHaveAttribute('aria-pressed', 'true');
    expect(screen.queryByRole('button', { name: /27\/11\/2026/ })).not.toBeInTheDocument();
});

it('offers no day when the whole range is empty and still lets the patient look further ahead', async () => {
    mockSlots([available('2027-01-05', '09:00')]);
    await chooseClinician();
    expect(await screen.findByText(/Bác sĩ chưa có lịch trống/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /\d{2}\/\d{2}\/\d{4}/ })).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Xem ngày xa hơn' }));
    expect(await dayButton('2027-01-05')).toHaveAttribute('aria-pressed', 'true');
    expect(mocks.get).toHaveBeenCalledWith('/doctors/2/available-slots?fromDate=2026-12-29&toDate=2027-01-29&specialtyId=1');
});

it('keeps a manual date when the availability request of an earlier doctor finishes afterwards', async () => {
    let finishEarlier!: (slots: Slot[]) => void;
    const earlier = new Promise<Slot[]>(resolve => { finishEarlier = resolve; });
    mockSlots([]);
    const base = mocks.get.getMockImplementation()!;
    mocks.get.mockImplementation(async (url: string) => {
        if (url === '/specialties/1/doctors') return success([{ id: 2, fullName: 'Nguyễn Minh Khải' }, { id: 3, fullName: 'Trần Thu Hà' }]);
        if (url.startsWith('/doctors/2/')) return success(await earlier);
        if (url.startsWith('/doctors/3/')) return success([available('2026-12-02', '09:00'), available('2026-12-05', '17:00')].map(slot => ({ ...slot, doctorId: 3 })));
        return base(url);
    });
    await chooseClinician();
    await chooseDoctor('Trần Thu Hà');
    await chooseDay('2026-12-05');
    expect(await screen.findByRole('button', { name: '17:00' })).toBeInTheDocument();
    await act(async () => { finishEarlier([available(today, '16:30')]); });
    expect(await dayButton('2026-12-05')).toHaveAttribute('aria-pressed', 'true');
    expect(screen.queryByRole('button', { name: '16:30' })).not.toBeInTheDocument();
});
