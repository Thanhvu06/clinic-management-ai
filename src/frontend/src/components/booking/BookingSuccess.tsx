import { useEffect, useRef } from 'react';
import { Button } from 'antd';
import { CheckCircle2 } from 'lucide-react';
import { useNavigate } from 'react-router-dom';
import { AppointmentStatusBadge } from '../common/AppointmentStatusBadge';
import { reviewFacility, reviewFee } from '../../pages/patient/bookingReview';
import { formatDateOnly } from '../../utils/formatters';
import type { BookedAppointment } from './useBookingForm';
import styles from './BookingSuccess.module.css';

export function BookingSuccess({ appointment, onAnother, onLeave }: { appointment: BookedAppointment; onAnother: () => void; onLeave?: () => void }) {
    const navigate = useNavigate();
    const heading = useRef<HTMLHeadingElement>(null);
    useEffect(() => { heading.current?.focus({ preventScroll: true }); }, []);
    const day = formatDateOnly(appointment.slotDate);
    const rows = [
        ['Chuyên khoa', appointment.specialtyName], ['Bác sĩ khám', appointment.doctorName],
        ['Thời gian hẹn', `${appointment.startTime} - ${appointment.endTime} (${day})`],
        ['Cơ sở', reviewFacility(appointment.facilityName, appointment.facilityAddress)],
        ['Phí khám', reviewFee(appointment.consultationFee)], ['Lý do khám', appointment.reason]
    ];
    return <section className={styles.success} aria-label="Kết quả đặt lịch">
        <CheckCircle2 size={44} className={styles.icon} aria-hidden="true" />
        <h2 ref={heading} tabIndex={-1} className={styles.title}>Đặt lịch khám thành công!</h2>
        <p className={styles.code}><span>Mã lịch hẹn</span><strong>{appointment.appointmentCode}</strong><AppointmentStatusBadge status={appointment.status} /></p>
        <dl className={styles.rows}>{rows.filter(([, value]) => value).map(([label, value]) => <div key={label}><dt>{label}</dt><dd>{value}</dd></div>)}</dl>
        <div className={styles.next}>
            <h3>Bước tiếp theo</h3>
            <ol>
                {appointment.status === 'Pending' && <>
                    <li>Bạn sẽ nhận được thông báo khi lễ tân xác nhận lịch.</li>
                    <li>Lịch sẽ tự hủy lúc {appointment.startTime} {day.slice(0, 5)} nếu chưa được xác nhận.</li>
                </>}
                <li>Bạn đến quầy lễ tân trước giờ hẹn 10–15 phút và đọc mã lịch hẹn {appointment.appointmentCode} để làm thủ tục.</li>
            </ol>
        </div>
        <div className={styles.actions}>
            <Button type="primary" size="large" onClick={() => { onLeave?.(); navigate(`/patient/appointments?appointmentId=${appointment.appointmentId}`); }}>Xem lịch của tôi</Button>
            <Button size="large" onClick={onAnother}>Đặt thêm lịch khác</Button>
        </div>
    </section>;
}
