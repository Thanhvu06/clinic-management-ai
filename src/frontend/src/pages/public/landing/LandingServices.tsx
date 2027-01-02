import { Activity, ClipboardCheck, FlaskConical, Pill, ScanLine, Stethoscope } from 'lucide-react';
import { Reveal } from '../../../components/public/motion/Reveal';
import shared from './LandingSections.module.css';
import styles from './LandingServices.module.css';

interface LandingServicesProps {
    specialtyCount: number;
}

export function LandingServices({ specialtyCount }: LandingServicesProps) {
    const services = [
        {
            icon: Stethoscope,
            tone: styles.toneBlue,
            title: 'Khám chuyên khoa',
            desc: specialtyCount > 0
                ? `${specialtyCount} chuyên khoa ngoại trú phục vụ khám, tư vấn và theo dõi điều trị theo lịch hẹn.`
                : 'Các chuyên khoa ngoại trú phục vụ khám, tư vấn và theo dõi điều trị theo lịch hẹn.',
        },
        {
            icon: ClipboardCheck,
            tone: styles.toneGreen,
            title: 'Khám sức khỏe tổng quát',
            desc: 'Các gói kiểm tra định kỳ và tầm soát theo độ tuổi với danh mục dịch vụ và chi phí niêm yết sẵn.',
        },
        {
            icon: FlaskConical,
            tone: styles.tonePurple,
            title: 'Xét nghiệm',
            desc: 'Lấy mẫu và thực hiện xét nghiệm cận lâm sàng theo chỉ định bác sĩ, trả kết quả trực tuyến trên hồ sơ.',
        },
        {
            icon: ScanLine,
            tone: styles.toneTeal,
            title: 'Siêu âm và X-quang',
            desc: 'Chẩn đoán hình ảnh hỗ trợ đánh giá nhanh các cơ quan ngay trong lượt khám ngoại trú.',
        },
        {
            icon: Activity,
            tone: styles.toneRose,
            title: 'Điện tim',
            desc: 'Đo điện tâm đồ tại khoa Tim mạch phục vụ kiểm tra nhịp tim và theo dõi bệnh lý tim mạch.',
        },
        {
            icon: Pill,
            tone: styles.toneAmber,
            title: 'Nhà thuốc',
            desc: 'Cấp phát thuốc theo đơn bác sĩ ngay tại phòng khám, bảng giá công khai và hướng dẫn sử dụng rõ ràng.',
        },
    ];

    return (
        <section className={`${shared.section} ${shared.bandTint}`} aria-labelledby="landing-services-title">
            <div className={shared.container}>
                <Reveal direction="down">
                    <div className={shared.sectionHeader}>
                        <h2 id="landing-services-title">Dịch vụ tại phòng khám</h2>
                    </div>
                </Reveal>
                <div className={styles.grid}>
                    {services.map((service, idx) => {
                        const Icon = service.icon;
                        return (
                            <Reveal key={service.title} direction="up" staggerIndex={idx}>
                                <article className={styles.card}>
                                    <span className={`${styles.icon} ${service.tone}`} aria-hidden="true">
                                        <Icon size={24} />
                                    </span>
                                    <h3>{service.title}</h3>
                                    <p>{service.desc}</p>
                                </article>
                            </Reveal>
                        );
                    })}
                </div>
            </div>
        </section>
    );
}
