import { Button } from 'antd';
import { useAuth } from '../../auth/AuthContext';
import { reviewFacility, reviewFee } from '../../pages/patient/bookingReview';
import { formatDateOnly } from '../../utils/formatters';
import type { BookingFormState } from './useBookingForm';
import styles from './BookingSummary.module.css';

const range = (form: BookingFormState) => form.selectedSlot ? `${form.selectedSlot.startTime.slice(0, 5)} - ${form.selectedSlot.endTime.slice(0, 5)}` : undefined;

/** Summary, fee and the single confirm button; a docked bar in the panel and on phones, a card beside the form on the page. */
export function BookingSummary({ form, variant }: { form: BookingFormState; variant: 'panel' | 'page' }) {
    const { user } = useAuth();
    const doctor = form.doctorName ?? (form.specialtyId ? 'Bác sĩ nào cũng được' : undefined);
    const time = range(form);
    const rows: Array<[string, string | undefined]> = [
        ['Người khám', user?.fullName],
        ['Khoa', form.specialtyName],
        ['Bác sĩ', doctor],
        ['Ngày', form.slotDate ? formatDateOnly(form.slotDate) : undefined],
        ['Giờ', time],
        ['Cơ sở', form.selectedSlot?.facilityName ? reviewFacility(form.selectedSlot.facilityName, form.selectedSlot.facilityAddress) : undefined],
        ['Phí khám', form.specialtyId ? reviewFee(form.consultationFee) : undefined]
    ];
    const headline = [form.slotDate && formatDateOnly(form.slotDate), time, form.specialtyName].filter(Boolean).join(' · ');
    return <section className={`${styles.summary} ${variant === 'page' ? styles.page : styles.panel}`} aria-label="Tóm tắt lịch khám">
        <div className={styles.details}>
            <h2 className={styles.title}>Tóm tắt lịch khám</h2>
            <dl className={styles.rows}>{rows.filter(([label, value]) => value || label !== 'Người khám').map(([label, value]) => <div key={label}>
                <dt>{label}</dt><dd className={value ? undefined : styles.unset}>{value ?? 'Chưa chọn'}</dd>
            </div>)}</dl>
        </div>
        <div className={styles.compact} aria-hidden="true">
            <strong>{headline || 'Chưa chọn lịch khám'}</strong>
            {form.specialtyId && <span>{[doctor, `Phí khám ${reviewFee(form.consultationFee)}`].filter(Boolean).join(' · ')}</span>}
        </div>
        {form.error && <p className={styles.error} role="alert">{form.error}</p>}
        <Button type={form.blocked ? 'default' : 'primary'} size="large" block onClick={() => void form.submit()} disabled={!form.canSubmit}>{form.submitting ? 'Đang đặt lịch...' : 'Xác nhận đặt lịch'}</Button>
        {!form.submitting && form.missing.length > 0 && <p className={styles.missing}>Còn thiếu: {form.missing.join(', ')}</p>}
    </section>;
}
