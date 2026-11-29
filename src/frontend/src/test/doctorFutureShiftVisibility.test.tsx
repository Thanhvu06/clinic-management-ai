import { render, screen, within } from '@testing-library/react';
import { expect, it } from 'vitest';
import { DoctorWeekSchedule } from '../pages/doctor/DoctorWeekSchedule';
import type { DoctorScheduleDayDto } from '../types';

it('hides future shifts with zero assigned slots while retaining roster history', () => {
    const empty = { scheduleId: 1, shiftName: 'Ca sáng', startTime: '00:00:00', endTime: '08:00:00',
        isActive: true, totalSlots: 0, bookedSlots: 0, availableSlots: 0, slots: [] };
    const day: DoctorScheduleDayDto = {
        date: '2026-11-30', dayOfWeekName: 'Thứ Hai',
        shifts: [empty, {
            scheduleId: 2, shiftName: 'Ca sáng', startTime: '08:00:00', endTime: '11:30:00',
            isActive: true, totalSlots: 1, bookedSlots: 0, availableSlots: 1,
            slots: [{ slotId: 12, slotDate: '2026-11-30', startTime: '08:00:00', endTime: '08:30:00', isBooked: false, isPast: false }],
        }],
    };
    render(<DoctorWeekSchedule today="2026-11-29" days={[
        { date: '2026-11-28', dayOfWeekName: 'Thứ Bảy', shifts: [empty] }, day,
    ]} />);
    const future = within(screen.getByTestId('schedule-day-2026-11-30'));
    expect(future.getByText('Ca sáng: 08:00 - 11:30')).toBeVisible();
    expect(future.queryByText('Ca sáng: 00:00 - 08:00')).toBeNull();
    expect(within(screen.getByTestId('schedule-day-2026-11-28')).getByText('Ca sáng: 00:00 - 08:00')).toBeVisible();
});
