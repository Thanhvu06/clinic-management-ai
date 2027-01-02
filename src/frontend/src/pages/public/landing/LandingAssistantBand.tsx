import { ArrowRight } from 'lucide-react';
import { AssistantAvatar } from '../../../components/assistant/AssistantAvatar';
import { ChatConsultationLink } from '../../../components/chat/ChatConsultationLink';
import { useInViewOnce } from '../../../components/public/motion/useInViewOnce';
import shared from './LandingSections.module.css';
import styles from './LandingAssistantBand.module.css';

export function LandingAssistantBand() {
    const { ref, visible } = useInViewOnce<HTMLElement>(0.2);

    return (
        <section ref={ref} className={styles.band} aria-labelledby="landing-assistant-title">
            <img
                src="/images/co-so/quay-tiep-nhan.webp"
                alt=""
                aria-hidden="true"
                width={1200}
                height={800}
                loading="lazy"
                className={styles.bgImg}
            />
            <div className={styles.overlay} aria-hidden="true" />

            <div className={`${shared.container} ${styles.inner}`}>
                <div className={styles.copyCol}>
                    <div className={styles.avatarWrap}>
                        <AssistantAvatar size={96} wave={visible} />
                    </div>
                    <h2 id="landing-assistant-title">Chưa biết nên khám khoa nào?</h2>
                    <p>
                        Kể triệu chứng bạn đang gặp hoặc hỏi quy trình trước khi đi khám. Trợ lý gợi ý chuyên khoa phù hợp trong danh mục của phòng khám và hỗ trợ đặt lịch ngay.
                    </p>
                    <ChatConsultationLink to="/patient/ai-consultation" className={styles.openBtn}>
                        <span>Mở trợ lý AI</span>
                        <ArrowRight size={18} className={shared.arrowIcon} aria-hidden="true" />
                    </ChatConsultationLink>
                </div>

                <div className={styles.previewCard} aria-label="Ví dụ cuộc trò chuyện với trợ lý">
                    <div className={styles.previewHeader}>
                        <span className={styles.previewBrand}>
                            <AssistantAvatar size={32} />
                            <span>Trợ lý ClinicCare AI</span>
                        </span>
                        <span className={styles.exampleBadge}>Ví dụ</span>
                    </div>
                    <div className={styles.previewBody}>
                        <div className={styles.userBubble}>
                            Tôi bị ngứa và nổi mẩn đỏ ở tay từ hôm qua, nên khám khoa nào?
                        </div>
                        <div className={styles.botReply}>
                            Với triệu chứng ngứa và nổi mẩn ngoài da, bạn có thể tham khảo khám tại chuyên khoa <strong>Da liễu</strong>. Bạn muốn xem lịch trống gần nhất của khoa Da liễu không?
                        </div>
                        <p className={styles.previewNote}>
                            Ví dụ minh họa — trợ lý chỉ gợi ý chuyên khoa để tham khảo, không thay thế chẩn đoán của bác sĩ.
                        </p>
                    </div>
                </div>
            </div>
        </section>
    );
}
