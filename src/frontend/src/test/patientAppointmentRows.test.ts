import { describe, expect, it } from 'vitest';
import { patientAppointmentRowText } from '../components/copilot/patientAppointmentRows';

describe('patient chat upcoming appointment rows', () => {
    it('shows date, time, specialty, doctor and status before the appointment code', () => {
        expect(patientAppointmentRowText({
            id: 41, appointmentCode: 'LH-7Q2K', appointmentDate: '2026-12-09', startTime: '14:30:00', endTime: '14:45:00',
            status: 'Confirmed', doctorName: 'Trần Minh Khoa', specialtyName: 'Tai mũi họng'
        })).toBe('09/12/2026 · 14:30 · Tai mũi họng · BS. Trần Minh Khoa · Đã xác nhận · LH-7Q2K');
    });

    it('keeps an existing title and skips missing fields without empty separators', () => {
        expect(patientAppointmentRowText({ id: 7, appointmentDate: '2026-12-15', startTime: '08:05', doctorName: 'ThS. Lê Hà', status: 'Pending' }))
            .toBe('15/12/2026 · 08:05 · ThS. Lê Hà · Chờ xác nhận · 7');
    });
});
