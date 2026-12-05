import { fireEvent, render, screen, within } from '@testing-library/react';
import { expect, it, vi } from 'vitest';
import { DateField } from '../components/common/DateField';

it('opens the calendar from the field button and emits the selected date', async () => {
    const change = vi.fn();
    render(<DateField aria-label="Ngày sinh" value="1995-05-20" onChange={change} />);
    const trigger = screen.getByRole('button', {name: 'Mở lịch'});
    fireEvent.click(trigger);
    const dialog = await screen.findByRole('dialog', {name: 'Chọn ngày'});
    expect(trigger).toHaveAttribute('aria-expanded', 'true');
    fireEvent.click(within(dialog).getByTitle('1995-05-21'));
    expect(change).toHaveBeenCalledWith('1995-05-21');
    expect(trigger).toHaveAttribute('aria-expanded', 'false');
});
