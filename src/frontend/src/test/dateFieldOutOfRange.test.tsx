import { render, screen } from '@testing-library/react';
import { useState, type ComponentProps } from 'react';
import { describe, expect, it, vi } from 'vitest';
import { DateField } from '../components/common/DateField';
import { enterDate, isCalendarDayDisabled, openCalendar } from './dateFieldInput';

const sources = import.meta.glob(['../pages/**/*.tsx', '../components/**/*.tsx'], { query: '?raw', import: 'default', eager: true }) as Record<string, string>;

function ControlledDateField({ onChange, value: initial, ...props }: ComponentProps<typeof DateField>) {
    const [value, setValue] = useState(initial);
    return <DateField {...props} value={value} onChange={next => { setValue(next); onChange?.(next); }} />;
}

describe('DateField range handling', () => {
    it('rejects a typed date outside min/max by default', () => {
        const change = vi.fn();
        render(<ControlledDateField aria-label="Ngày" value="2026-10-12" min="2026-10-12" onChange={change} />);
        const input = screen.getByLabelText('Ngày');
        enterDate(input, '2026-10-11');
        expect(change).toHaveBeenCalledWith('');
        expect(input).toHaveAttribute('aria-invalid', 'true');
    });

    it('passes a typed out-of-range ISO date through when the page validates the range itself', async () => {
        const change = vi.fn();
        render(<ControlledDateField aria-label="Ngày" value="2026-10-12" min="2026-10-12" allowOutOfRange onChange={change} />);
        const input = screen.getByLabelText('Ngày');
        enterDate(input, '2026-10-11');
        expect(change).toHaveBeenCalledWith('2026-10-11');
        expect(input).not.toHaveAttribute('aria-invalid', 'true');
        const calendar = await openCalendar(input);
        expect(isCalendarDayDisabled(calendar, '2026-10-11')).toBe(true);
        expect(isCalendarDayDisabled(calendar, '2026-10-12')).toBe(false);
    });

    it('still rejects malformed text when out-of-range dates are allowed', () => {
        const change = vi.fn();
        render(<ControlledDateField aria-label="Ngày" value="2026-10-12" allowOutOfRange onChange={change} />);
        const input = screen.getByLabelText('Ngày');
        enterDate(input, '2026-02-31');
        expect(change).toHaveBeenCalledWith('');
        expect(input).toHaveAttribute('aria-invalid', 'true');
    });

    it('leaves no native date input in pages or components', () => {
        const offenders = Object.entries(sources).filter(([, source]) => /type=["']date["']/.test(source)).map(([path]) => path);
        expect(offenders).toEqual([]);
    });
});
