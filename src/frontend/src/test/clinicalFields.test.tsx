import { fireEvent, render, screen } from '@testing-library/react';
import { useState } from 'react';
import { expect, it, vi } from 'vitest';
import { DateField } from '../components/common/DateField';
import { DoctorVitalSigns } from '../pages/doctor/DoctorVitalSigns';
import { vitalValues } from '../pages/doctor/vitalSigns';
import { enterCalendarDate } from './enterCalendarDate';

it('shows a warning for an abnormal measurement and blocks an invalid temperature and pressure', () => {
    const save = vi.fn();
    function Form() {
        const [values, setValues] = useState(() => vitalValues({temperature: 38.5}));
        return <DoctorVitalSigns values={values} previousHeight={null} saving={false} onSave={save}
            onChange={(field, value) => setValues(current => ({...current, [field]: value}))} />;
    }
    render(<Form />);
    const input = screen.getByLabelText('Nhiệt độ (°C)');
    expect(input).toHaveClass('ant-input-status-warning');
    expect(screen.getByText('Nhiệt độ cao')).toBeVisible();
    const button = screen.getByRole('button', {name: 'Lưu sinh hiệu'});
    expect(button).toBeEnabled();
    fireEvent.change(input, {target: {value: '45'}});
    fireEvent.change(screen.getByLabelText('Huyết áp tâm thu'), {target: {value: '300'}});
    fireEvent.change(screen.getByLabelText('Huyết áp tâm trương'), {target: {value: '20'}});
    expect(input).toHaveClass('ant-input-status-error');
    expect(screen.getByText('Nhập nhiệt độ từ 30 đến 44,9 °C.')).toBeVisible();
    expect(button).toBeDisabled();
    fireEvent.click(button);
    expect(save).not.toHaveBeenCalled();
});

it('displays a date in Vietnamese order and emits ISO for the API', () => {
    const change = vi.fn();
    render(<DateField aria-label="Ngày sinh" value="1995-05-20" onChange={change} />);
    const date = screen.getByRole('textbox', {name: 'Ngày sinh'});
    expect(date).toHaveValue('20/05/1995');
    enterCalendarDate(date, '2001-09-27');
    expect(change).toHaveBeenCalledWith('2001-09-27');
});
