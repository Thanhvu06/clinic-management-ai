import { render, screen, waitFor } from '@testing-library/react';
import { expect, it, vi } from 'vitest';
import axiosClient from '../api/axiosClient';
import { PatientAppointmentChangeForm } from '../components/copilot/PatientAppointmentChangeForm';
import { enterCalendarDate } from './enterCalendarDate';

vi.mock('../api/axiosClient', () => ({default: {get: vi.fn()}}));
vi.mock('../api/aiCopilotApi', () => ({prepareRoleAction: vi.fn()}));

it('requests available slots in ISO format after choosing a new date in the appointment assistant', async () => {
    vi.mocked(axiosClient.get).mockResolvedValue({success: true, data: [
        {slotId: 3, startTime: '09:00:00', endTime: '09:30:00'},
    ]});
    render(<PatientAppointmentChangeForm data={{
        operation: 'reschedule', appointmentId: 1, appointmentCode: 'LH0001',
        doctorId: 2, specialtyId: 3, day: '2030-06-14', sessionId: 'patient-reschedule', onPreview: vi.fn(),
    }} />);

    const date = screen.getByRole('textbox', {name: 'Ngày mới'});
    expect(date).toHaveValue('14/06/2030');
    enterCalendarDate(date, '2030-06-20');
    await waitFor(() => expect(axiosClient.get).toHaveBeenLastCalledWith(
        '/doctors/2/available-slots?fromDate=2030-06-20&toDate=2030-06-20&specialtyId=3',
        expect.objectContaining({signal: expect.any(AbortSignal)}),
    ));
    expect(date).toHaveValue('20/06/2030');
});
