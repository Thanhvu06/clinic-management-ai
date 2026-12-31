import { Button, Calendar, Input, Popover, type InputProps } from 'antd';
import viVN from 'antd/es/calendar/locale/vi_VN';
import dayjs, { type Dayjs } from 'dayjs';
import 'dayjs/locale/vi';
import { useState } from 'react';
import { CalendarDays } from 'lucide-react';
import styles from './LeaveDateTimeField.module.css';

const valueFormat = 'YYYY-MM-DDTHH:mm:ss';
const defaultTime = '08:00';

type LeaveDateTimeFieldProps = Omit<InputProps, 'value' | 'onChange' | 'type' | 'suffix'> & {
    value?: string;
    onChange?: (value: string) => void;
};

// Same typed-text + calendar behaviour as DateField, extended with the clock time a leave request needs.
export function LeaveDateTimeField({ value = '', onChange, status, ...props }: LeaveDateTimeFieldProps) {
    const [draft, setDraft] = useState<{ text: string; forValue: string; invalid: boolean } | null>(null);
    const [panel, setPanel] = useState<Dayjs | null>(null);
    const editing = draft?.forValue === value ? draft : null;
    const current = value ? dayjs(value) : null;
    const time = current?.format('HH:mm') ?? '';

    const commit = () => {
        if (!editing) return;
        const text = editing.text.trim();
        const match = /^(\d{2})\/(\d{2})\/(\d{4}) (\d{2}):(\d{2})$/.exec(text);
        const parsed = match ? `${match[3]}-${match[2]}-${match[1]}T${match[4]}:${match[5]}:00` : '';
        const invalid = Boolean(text && (!parsed || dayjs(parsed).format(valueFormat) !== parsed));
        setDraft(invalid ? { text, forValue: '', invalid: true } : null);
        const nextValue = invalid ? '' : parsed;
        if (nextValue !== value) onChange?.(nextValue);
    };
    const pick = (date: string, clock: string) => {
        setDraft(null);
        onChange?.(`${date}T${clock}:00`);
    };

    return <Input {...props} placeholder="dd/MM/yyyy HH:mm"
        value={editing?.text ?? (current ? current.format('DD/MM/YYYY HH:mm') : '')}
        status={editing?.invalid ? 'error' : status}
        aria-invalid={editing?.invalid || props['aria-invalid']}
        onChange={event => setDraft({ text: event.target.value, forValue: value, invalid: false })}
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
            onOpenChange={open => setPanel(open ? (current ?? dayjs()) : null)}
            content={<div role="dialog" aria-label="Chọn ngày giờ" className={styles.panel} onKeyDown={event => {
                if (event.key === 'Escape') setPanel(null);
            }}>
                {panel && <Calendar fullscreen={false} locale={viVN} value={panel}
                    onSelect={(date, info) => {
                        setPanel(date);
                        if (info.source === 'date') pick(date.format('YYYY-MM-DD'), time || defaultTime);
                    }} />}
                <Input type="time" aria-label="Giờ" className={styles.time} value={time} disabled={!current}
                    onChange={event => {
                        if (current && event.target.value) pick(current.format('YYYY-MM-DD'), event.target.value);
                    }} />
            </div>}>
            <Button type="text" size="small" className={styles.openButton} aria-label="Mở lịch" aria-haspopup="dialog" aria-expanded={panel !== null} disabled={props.disabled}
                icon={<CalendarDays size={16} />} />
        </Popover>} />;
}
