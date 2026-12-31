import { Stethoscope } from 'lucide-react';
import { useLocation, useNavigate } from 'react-router-dom';
import styles from '../MedicalChatWidget.module.css';

/** Shown to visitors in place of the conversation, which needs a patient account. */
export function AssistantInvite() {
    const navigate = useNavigate();
    const { pathname } = useLocation();
    return <div className={styles.noticeCard}>
        <span className={styles.avatar} aria-hidden="true"><Stethoscope size={24} /></span>
        <h3 className={styles.noticeTitle}>Đăng nhập để trò chuyện với trợ lý</h3>
        <p className={styles.noticeText}>Trợ lý gợi ý chuyên khoa, đặt lịch và tra cứu lịch hẹn, đơn thuốc, kết quả của chính bạn nên cần tài khoản người bệnh.</p>
        <button type="button" className={styles.noticeBtnPrimary} onClick={() => navigate(`/login?returnUrl=${encodeURIComponent(pathname)}`)}>Đăng nhập tài khoản Bệnh nhân</button>
        <button type="button" className={styles.noticeBtnSecondary} onClick={() => navigate('/register')}>Đăng ký tài khoản mới</button>
    </div>;
}
