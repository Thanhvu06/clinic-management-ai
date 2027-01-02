import { Reveal } from '../../../components/public/motion/Reveal';
import { useInViewOnce } from '../../../components/public/motion/useInViewOnce';
import shared from './LandingSections.module.css';
import styles from './VisitSteps.module.css';

const steps = [
    { image: 'dat-lich', alt: 'Người bệnh đặt lịch khám trên điện thoại tại nhà', title: 'Đặt lịch trực tuyến', detail: 'Chọn chuyên khoa, bác sĩ và giờ khám phù hợp.' },
    { image: 'tiep-nhan', alt: 'Người bệnh làm thủ tục tại quầy tiếp nhận', title: 'Làm thủ tục tại quầy lễ tân', detail: 'Đọc mã lịch hẹn (ví dụ LH0001) khi đến phòng khám.' },
    { image: 'kham-benh', alt: 'Bác sĩ trao đổi với người bệnh', title: 'Khám cùng bác sĩ', detail: 'Bác sĩ khám, chỉ định cận lâm sàng nếu cần.' },
    { image: 'don-thuoc', alt: 'Bác sĩ ghi hồ sơ khám, người bệnh ngồi đối diện', title: 'Nhận đơn thuốc và thanh toán', detail: 'Xem đơn thuốc, kết quả đã công bố trên tài khoản.' },
];

const delayClasses = [styles.stepDelay0, styles.stepDelay1, styles.stepDelay2, styles.stepDelay3] as const;

export function VisitSteps() {
    const { ref, visible, armed } = useInViewOnce<HTMLDivElement>(0.2);
    const stepsState = armed ? (visible ? 'visible' : 'armed') : 'static';

    return (
        <section className={`${shared.section} ${shared.bandWhite}`} aria-labelledby="landing-steps-title">
            <div className={shared.container}>
                <Reveal direction="down">
                    <div className={shared.sectionHeader}>
                        <h2 id="landing-steps-title">Quy trình khám tại phòng khám</h2>
                    </div>
                </Reveal>
                <div ref={ref} className={styles.stepsWrap} data-steps-state={stepsState}>
                    <div className={styles.connector} aria-hidden="true">
                        <span className={styles.connectorFill} />
                    </div>
                    <ol className={styles.steps}>
                        {steps.map(({ image, alt, title, detail }, index) => (
                            <li key={title} className={`${styles.stepItem} ${delayClasses[index]}`}>
                                <div className={styles.badgeRow} aria-hidden="true">
                                    <span className={styles.stepCircle}>{index + 1}</span>
                                </div>
                                <div className={styles.card}>
                                    <img src={`/images/quy-trinh/${image}.webp`} alt={alt} width={800} height={600} loading="lazy" />
                                    <div className={styles.cardBody}>
                                        <span className={styles.marker}>Bước {index + 1}</span>
                                        <h3>{title}</h3>
                                        <p>{detail}</p>
                                    </div>
                                </div>
                            </li>
                        ))}
                    </ol>
                </div>
            </div>
        </section>
    );
}
