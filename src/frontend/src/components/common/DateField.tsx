import { DatePicker, type DatePickerProps } from 'antd';
import viVN from 'antd/es/date-picker/locale/vi_VN';
import dayjs, { type Dayjs } from 'dayjs';
import 'dayjs/locale/vi';

const isoFormat = 'YYYY-MM-DD';

type DateFieldProps = Omit<DatePickerProps<Dayjs, false>, 'value' | 'onChange' | 'minDate' | 'maxDate' | 'format' | 'locale' | 'multiple'> & {
    value?: string;
    onChange?: (value: string) => void;
    min?: string;
    max?: string;
};

export function DateField({value, onChange, min, max, ...props}: DateFieldProps) {
    return <DatePicker {...props} multiple={false} format="DD/MM/YYYY" locale={viVN} placeholder="dd/MM/yyyy"
        value={value ? dayjs(value, isoFormat) : null}
        minDate={min ? dayjs(min, isoFormat) : undefined}
        maxDate={max ? dayjs(max, isoFormat) : undefined}
        onChange={date => onChange?.(date?.format(isoFormat) ?? '')} />;
}
