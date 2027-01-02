import { Bot, CalendarCheck2, FileSearch } from 'lucide-react';
import { Reveal } from '../../../components/public/motion/Reveal';
import shared from './LandingSections.module.css';
import styles from './LandingHighlights.module.css';

const highlights = [
    {
        icon: CalendarCheck2,
        title: 'Đặt lịch trong vài phút',
        text: 'Chọn chuyên khoa, bác sĩ và khung giờ còn trống trực tuyến, nhận mã hẹn ngay mà không cần gọi điện.',
    },
    {
        icon: FileSearch,
        title: 'Kết quả xem trực tuyến',
        text: 'Đơn thuốc, sinh hiệu và kết quả cận lâm sàng đã công bố hiển thị rõ ràng trên tài khoản người bệnh.',
    },
    {
        icon: Bot,
        title: 'Trợ lý hỗ trợ đặt lịch và tra cứu',
        text: 'Gợi ý chuyên khoa theo triệu chứng bạn mô tả, kiểm tra giờ trống và nhắc lịch hẹn sắp tới.',
    },
] as const;

export function LandingHighlights() {
    return (
        <section className={styles.band} aria-label="Điểm nổi bật tại phòng khám">
            <div className={shared.container}>
                <div className={styles.grid}>
                    {highlights.map((item, idx) => {
                        const Icon = item.icon;
                        return (
                            <Reveal key={item.title} direction="up" staggerIndex={idx}>
                                <article className={styles.item}>
                                    <span className={styles.icon} aria-hidden="true">
                                        <Icon size={24} />
                                    </span>
                                    <div className={styles.body}>
                                        <h3>{item.title}</h3>
                                        <p>{item.text}</p>
                                    </div>
                                </article>
                            </Reveal>
                        );
                    })}
                </div>
            </div>
        </section>
    );
}
