import { Button, Calendar, Input, Popover, type InputProps } from 'antd';
import viVN from 'antd/es/calendar/locale/vi_VN';
import dayjs, { type Dayjs } from 'dayjs';
import 'dayjs/locale/vi';
import { useState } from 'react';
import { CalendarDays } from 'lucide-react';
import styles from './DateField.module.css';

const isoFormat = 'YYYY-MM-DD';

type DateFieldProps = Omit<InputProps, 'value' | 'onChange' | 'type' | 'min' | 'max' | 'suffix'> & {
    value?: string;
    onChange?: (value: string) => void;
    min?: string;
    max?: string;
    // Pages that validate the range themselves get the typed date so their own message shows; the calendar still blocks it.
    allowOutOfRange?: boolean;
};

export function DateField({value = '', onChange, min, max, allowOutOfRange = false, status, ...props}: DateFieldProps) {
    const [draft, setDraft] = useState<{text: string; forValue: string; invalid: boolean} | null>(null);
    const [panel, setPanel] = useState<Dayjs | null>(null);
    const editing = draft?.forValue === value ? draft : null;
    const disabledDate = (date: Dayjs) => {
        const iso = date.format(isoFormat);
        return Boolean((min && iso < min) || (max && iso > max));
    };
    const commit = () => {
        if (!editing) return;
        const text = editing.text.trim();
        const match = /^(\d{2})\/(\d{2})\/(\d{4})$/.exec(text);
        const iso = match ? `${match[3]}-${match[2]}-${match[1]}` : '';
        const date = dayjs(iso);
        const invalid = Boolean(text && (!iso || date.format(isoFormat) !== iso || (!allowOutOfRange && disabledDate(date))));
        setDraft(invalid ? {text, forValue: '', invalid: true} : null);
        const nextValue = invalid ? '' : iso;
        if (nextValue !== value) onChange?.(nextValue);
    };

    return <Input {...props} placeholder="dd/MM/yyyy"
        value={editing?.text ?? (value ? dayjs(value).format('DD/MM/YYYY') : '')}
        status={editing?.invalid ? 'error' : status}
        aria-invalid={editing?.invalid || props['aria-invalid']}
        onChange={event => setDraft({text: event.target.value, forValue: value, invalid: false})}
        onBlur={event => { commit(); props.onBlur?.(event); }}
        onKeyDown={event => {
            if (event.key === 'Enter') {
                event.preventDefault();
                commit();
            }
            if (event.key === 'Escape') setPanel(null);
            props.onKeyDown?.(event);
        }}
        suffix={<Popover trigger="click" placement="bottomRight" open={panel !== null}
            onOpenChange={open => setPanel(open ? dayjs(value || undefined) : null)}
            content={<div role="dialog" aria-label="Chọn ngày" className={styles.calendar} onKeyDown={event => {
                if (event.key === 'Escape') setPanel(null);
            }}>
                {panel && <Calendar fullscreen={false} locale={viVN} value={panel} disabledDate={disabledDate}
                    onSelect={(date, info) => {
                        if (info.source !== 'date') {
                            setPanel(date);
                            return;
                        }
                        setDraft(null);
                        setPanel(null);
                        onChange?.(date.format(isoFormat));
                    }} />}
            </div>}>
            <Button type="text" size="small" className={styles.openButton} aria-label="Mở lịch" aria-haspopup="dialog" aria-expanded={panel !== null} disabled={props.disabled}
                icon={<CalendarDays size={16} />} />
        </Popover>} />;
}
