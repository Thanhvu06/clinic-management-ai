import { cleanup, render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { doctorApi } from '../api/doctorApi';
import { DoctorDashboard } from '../pages/doctor/DoctorDashboard';
import { TechnicianDashboard } from '../pages/technician/TechnicianDashboard';

const mocks = vi.hoisted(() => ({ orders: vi.fn(), stats: vi.fn() }));
vi.mock('../api/doctorApi', () => ({ doctorApi: { getDashboard: vi.fn() } }));
vi.mock('../api/diagnosticApi', () => ({ diagnosticApi: { getTechnicianOrders: mocks.orders, getTechnicianStats: mocks.stats } }));
vi.mock('../contexts/DialogContext', () => ({ useDialog: () => ({ showAlert: vi.fn(), showToast: vi.fn(), showConfirm: vi.fn() }) }));
vi.mock('../components/notifications/WorkReminders', () => ({ WorkReminders: () => null }));

const ok = <T,>(data: T) => ({ success: true, message: '', data });
beforeEach(() => vi.clearAllMocks());
afterEach(cleanup);

describe('Thẻ bệnh nhân của bác sĩ', () => {
    const mount = (status: string) => {
        vi.mocked(doctorApi.getDashboard).mockResolvedValue(ok({
            kpis: {}, todayQueue: [], upcomingAppointments: [],
            nextPatient: { appointmentId: 5, appointmentCode: 'LH0005', patientName: 'Trần Thị Mai', patientPhone: '0912345678', patientGender: 'Female',
                appointmentDate: '2026-12-31', startTime: '09:30', endTime: '10:00', status },
        }) as never);
        render(<MemoryRouter><DoctorDashboard /></MemoryRouter>);
    };

    it.each(['InConsultation', 'WaitingForDiagnostics', 'InDiagnostics', 'ResultsReady'])('says "Đang khám" for %s', async status => {
        mount(status);
        expect(await screen.findByRole('heading', { name: 'Đang khám' })).toBeInTheDocument();
        expect(screen.queryByText('Bệnh nhân tiếp theo')).not.toBeInTheDocument();
        expect(screen.getByRole('button', { name: /Tiếp tục khám/ })).toBeInTheDocument();
    });

    it.each(['Confirmed', 'CheckedIn'])('says "Bệnh nhân tiếp theo" for %s', async status => {
        mount(status);
        expect(await screen.findByText('Trần Thị Mai')).toBeInTheDocument();
        expect(screen.getByRole('heading', { name: 'Bệnh nhân tiếp theo' })).toBeInTheDocument();
        expect(screen.queryByRole('heading', { name: 'Đang khám' })).not.toBeInTheDocument();
    });
});

it('shows minutes waited for open orders and labels the order time of closed ones', async () => {
    const order = (id: number, status: string, orderedAtUtc: string) => ({
        id, orderCode: `CL000${id}`, appointmentCode: 'LH1', patientName: `Bệnh nhân ${id}`, orderingDoctorName: 'BS', status, orderedAtUtc, items: [],
    });
    const minutesAgo = (minutes: number) => new Date(Date.now() - minutes * 60000).toISOString();
    mocks.orders.mockResolvedValue(ok({ items: [
        order(1, 'Ordered', minutesAgo(12)), order(2, 'InProgress', minutesAgo(25)),
        order(3, 'Completed', '2026-10-24T01:50:00Z'), order(4, 'Cancelled', '2026-10-24T02:05:00Z'),
    ], totalItems: 4 }));
    mocks.stats.mockResolvedValue(ok({}));
    render(<MemoryRouter><TechnicianDashboard /></MemoryRouter>);

    const row = async (id: number) => within((await screen.findByText(`Bệnh nhân ${id}`)).closest('tr')!);
    expect((await row(1)).getByText('Chờ 12 phút')).toBeInTheDocument();
    expect((await row(2)).getByText('Chờ 25 phút')).toBeInTheDocument();
    expect((await row(3)).getByText('08:50 24/10').parentElement).toHaveTextContent('Chỉ định lúc08:50 24/10');
    expect((await row(4)).getByText('Chỉ định lúc')).toBeInTheDocument();
    expect((await row(3)).queryByText(/^Chờ/)).not.toBeInTheDocument();
});
