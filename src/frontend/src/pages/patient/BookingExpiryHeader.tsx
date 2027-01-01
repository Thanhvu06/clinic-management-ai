import { Alert } from 'antd';
import { ChatConsultationLink } from '../../components/chat/ChatConsultationLink';
import styles from './BookAppointment.module.css';

export function BookingExpiryHeader({ revisitRequestId }: { revisitRequestId?: number | null }) {
    return <>
        <div className={styles.pageHeader}>
            <h1 className={styles.pageTitle}>Đặt lịch khám</h1>
            <span className={styles.consultationHint}>Chưa biết nên chọn khoa nào? <ChatConsultationLink to="/patient/ai-consultation" className={styles.consultationLink}>Hỏi trợ lý AI</ChatConsultationLink></span>
        </div>
        {revisitRequestId && <Alert className={styles.notice} role="status" type="info" showIcon title="Bạn đang chọn khung giờ cho một đề xuất tái khám. Lịch mới chỉ được tạo sau khi bạn bấm xác nhận." />}
    </>;
}
