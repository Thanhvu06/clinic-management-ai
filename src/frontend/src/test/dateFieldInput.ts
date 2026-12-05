import { fireEvent, screen, within } from '@testing-library/react';

export const toDisplayDate = (iso: string) => iso ? iso.split('-').reverse().join('/') : '';

export function enterDate(input: Element, iso: string) {
    fireEvent.change(input, { target: { value: toDisplayDate(iso) } });
    fireEvent.blur(input);
}

const calendarButton = (input: HTMLElement) =>
    within(input.closest('.ant-input-affix-wrapper') as HTMLElement).getByRole('button', { name: 'Mở lịch' });

export async function openCalendar(input: HTMLElement) {
    fireEvent.click(calendarButton(input));
    return screen.findByRole('dialog', { name: 'Chọn ngày' });
}

export function closeCalendar(input: HTMLElement) {
    fireEvent.click(calendarButton(input));
}

export const isCalendarDayDisabled = (calendar: HTMLElement, iso: string) =>
    within(calendar).getByTitle(iso).classList.contains('ant-picker-cell-disabled');
