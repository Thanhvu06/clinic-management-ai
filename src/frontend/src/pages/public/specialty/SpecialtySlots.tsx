import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { Skeleton } from 'antd';
import { loadBookingWindow, type BookingSlot } from '../../../components/booking/bookingAvailability';
import { InlineError } from '../../../components/common/InlineError';
import { getApiErrorMessage } from '../../../utils/apiError';
import { formatDoctorName } from '../../../utils/doctorNameHelper';
import { slotLabel, slotTimestamp, vietnamDate } from '../landing/slotHelpers';
import type { Doctor } from './specialtyTypes';
import styles from './SpecialtySlots.module.css';

const VISIBLE_SLOTS = 3;

/** Two doctors free at the same moment are one choice of time for the patient. */
function earliest(slots: BookingSlot[]): BookingSlot[] {
    const times = new Set<number>();
    return slots.filter(slot => {
        const time = slotTimestamp(slot);
        if (time <= Date.now() || times.has(time)) return false;
        times.add(time);
        return true;
    }).slice(0, VISIBLE_SLOTS);
}

export function SpecialtySlots({ specialtyId, doctors }: { specialtyId: number; doctors: Doctor[] }) {
    const [attempt, setAttempt] = useState(0);
    const [result, setResult] = useState<{ key: string; slots?: BookingSlot[]; error?: string }>();
    const doctorIds = doctors.map(doctor => doctor.id).join(',');
    const key = `${specialtyId}|${doctorIds}|${attempt}`;
    useEffect(() => {
        if (!doctorIds) return;
        let active = true;
        loadBookingWindow(doctorIds.split(',').map(Number), specialtyId, vietnamDate(), 0)
            .then(slots => { if (active) setResult({ key, slots: earliest(slots) }); })
            .catch(error => { if (active) setResult({ key, error: getApiErrorMessage(error, 'Không thể tải giờ trống của khoa.') }); });
        return () => { active = false; };
    }, [doctorIds, key, specialtyId]);

    const bookingPath = `/patient/book?specialtyId=${specialtyId}`;
    const current = result?.key === key ? result : undefined;
    const slots = current?.slots ?? [];
    return <section className={styles.card} aria-labelledby="specialty-slots-title" aria-busy={Boolean(doctorIds) && !current}>
        <h2 id="specialty-slots-title">Giờ trống sớm nhất</h2>
        {!doctorIds ? <p>Khoa chưa mở giờ khám trực tuyến.</p>
            : !current ? <div className={styles.pending} role="status" aria-label="Đang tải giờ trống"><Skeleton active title={false} paragraph={{ rows: 5 }} /></div>
                : current.error ? <InlineError message={current.error} onRetry={() => setAttempt(value => value + 1)} />
                    : slots.length === 0 ? <p>Khoa chưa có giờ trống trong 31 ngày tới.</p>
                        : <ul>{slots.map(slot => {
                            const doctor = doctors.find(item => item.id === slot.doctorId);
                            return <li key={slot.slotId}>
                                <Link to={`${bookingPath}&doctorId=${slot.doctorId}&date=${slot.slotDate}&slotId=${slot.slotId}`}>
                                    <time dateTime={`${slot.slotDate}T${slot.startTime}+07:00`}>{slotLabel(slot)}</time>
                                    {doctor && <span>{formatDoctorName(doctor.academicTitle, doctor.fullName)}</span>}
                                </Link>
                            </li>;
                        })}</ul>}
        {doctorIds && <Link to={bookingPath} className={styles.more}>Xem tất cả giờ trống</Link>}
    </section>;
}
