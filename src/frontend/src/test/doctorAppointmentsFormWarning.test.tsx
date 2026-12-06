import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { render, screen, fireEvent, within, cleanup, waitFor } from '@testing-library/react';
import { ConfigProvider } from 'antd';
import { MemoryRouter } from 'react-router-dom';
import '../theme/browserCompat';
import { DoctorAppointments } from '../pages/doctor/DoctorAppointments';
import { DialogProvider } from '../contexts/DialogContext';
import axiosClient from '../api/axiosClient';

vi.mock('../api/axiosClient', () => ({ default: { get: vi.fn(), post: vi.fn() } }));

const appointment = {
    id: 5, appointmentCode: 'APPT-5', patientId: 15, patientName: 'Bệnh nhân tái khám', patientPhone: '0901234567',
    patientGender: 'Nam', patientDob: null, specialtyId: 1, appointmentDate: '2026-10-11', startTime: '08:30',
    endTime: '09:00', reason: 'Khám định kỳ', status: 'Completed',
};
const confirmed = { ...appointment, id: 4, appointmentCode: 'APPT-4', patientName: 'Bệnh nhân chờ khám', status: 'Confirmed' };

const renderPage = () => render(
    <ConfigProvider theme={{ token: { motion: false } }}>
        <MemoryRouter initialEntries={['/doctor/appointments']}>
            <DialogProvider><DoctorAppointments /></DialogProvider>
        </MemoryRouter>
    </ConfigProvider>
);

const unhookedWarnings = (spy: { mock: { calls: unknown[][] } }) =>
    spy.mock.calls.filter(args => args.some(arg => String(arg).includes('is not connected to any Form element')));

describe('DoctorAppointments revisit form', () => {
    let errorSpy: ReturnType<typeof vi.spyOn>;
    beforeEach(() => {
        vi.resetAllMocks();
        errorSpy = vi.spyOn(console, 'error');
        vi.mocked(axiosClient.get).mockImplementation(async (url: string) => {
            if (url.startsWith('/doctor/appointments?')) return { success: true, data: { items: [confirmed, appointment], totalItems: 2 } };
            if (url.endsWith('/history')) return { success: true, data: [] };
            if (url.endsWith('/prescription')) return { success: true, data: null };
            throw new Error(`Unexpected GET ${url}`);
        });
    });
    afterEach(() => {
        errorSpy.mockRestore();
        cleanup();
    });

    it('opens detail and revisit views without the unconnected useForm warning', async () => {
        renderPage();
        const confirmedRow = (await screen.findByText('Bệnh nhân chờ khám')).closest('tr')!;
        const row = screen.getByText('Bệnh nhân tái khám').closest('tr')!;
        fireEvent.click(within(confirmedRow).getByText('Chi tiết').closest('button')!);
        await waitFor(() => expect(axiosClient.get).toHaveBeenCalledWith('/doctor/appointments/4/history'));
        fireEvent.click(screen.getByRole('button', { name: /close/i }));
        fireEvent.click(within(row).getByText('Tái khám').closest('button')!);
        expect(await screen.findByLabelText('Tin nhắn / lý do tái khám (tùy chọn)')).toBeInTheDocument();
        await new Promise(resolve => setTimeout(resolve, 20));
        expect(unhookedWarnings(errorSpy)).toHaveLength(0);
    }, 15000);

    it('starts the revisit form empty each time it is reopened', async () => {
        renderPage();
        const row = (await screen.findByText('Bệnh nhân tái khám')).closest('tr')!;
        fireEvent.click(within(row).getByText('Tái khám').closest('button')!);
        const note = await screen.findByLabelText('Tin nhắn / lý do tái khám (tùy chọn)');
        fireEvent.change(note, { target: { value: 'Ghi chú cũ' } });
        expect(note).toHaveValue('Ghi chú cũ');
        fireEvent.click(screen.getByRole('button', { name: /close/i }));
        await waitFor(() => expect(screen.queryByLabelText('Tin nhắn / lý do tái khám (tùy chọn)')).not.toBeInTheDocument());
        fireEvent.click(within(row).getByText('Tái khám').closest('button')!);
        expect(await screen.findByLabelText('Tin nhắn / lý do tái khám (tùy chọn)')).toHaveValue('');
        await new Promise(resolve => setTimeout(resolve, 20));
        expect(unhookedWarnings(errorSpy)).toHaveLength(0);
    }, 15000);
});
