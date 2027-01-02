import { CalendarClock, FileCheck2 } from 'lucide-react';
import { AnimatedCounter } from '../../../components/public/motion/AnimatedCounter';
import { Reveal } from '../../../components/public/motion/Reveal';
import shared from './LandingSections.module.css';
import styles from './LandingAbout.module.css';

interface LandingAboutProps {
    specialtyCount: number;
    doctorCount: number;
}

export function LandingAbout({ specialtyCount, doctorCount }: LandingAboutProps) {
    const hasStats = specialtyCount > 0 || doctorCount > 0;

    return (
        <section className={`${shared.section} ${shared.bandWhite}`} aria-labelledby="landing-about-title">
            <div className={shared.container}>
                <div className={styles.grid}>
                    <div className={styles.mediaCol}>
                        <Reveal direction="left">
                            <figure className={styles.figure}>
                                <img
                                    src="/images/co-so/phong-cho.webp"
                                    alt="Không gian phòng chờ sáng thoáng tại phòng khám đa khoa"
                                    width={1200}
                                    height={800}
                                    loading="lazy"
                                    className={styles.photo}
                                />
                                <figcaption className={styles.caption}>Ảnh minh họa</figcaption>
                            </figure>
                        </Reveal>

                        {hasStats && (
                            <Reveal direction="fade" badgeDelay>
                                <div className={styles.statBadge} aria-label="Số liệu chuyên khoa và bác sĩ">
                                    {specialtyCount > 0 && (
                                        <div className={styles.statItem}>
                                            <AnimatedCounter value={specialtyCount} className={styles.statValue} />
                                            <span className={styles.statLabel}>Chuyên khoa</span>
                                        </div>
                                    )}
                                    {specialtyCount > 0 && doctorCount > 0 && (
                                        <span className={styles.statDivider} aria-hidden="true" />
                                    )}
                                    {doctorCount > 0 && (
                                        <div className={styles.statItem}>
                                            <AnimatedCounter value={doctorCount} className={styles.statValue} />
                                            <span className={styles.statLabel}>Bác sĩ</span>
                                        </div>
                                    )}
                                </div>
                            </Reveal>
                        )}
                    </div>

                    <Reveal direction="right" className={styles.copyCol}>
                        <h2 id="landing-about-title">Khám theo hẹn, không phải chờ đoán</h2>
                        <p className={styles.copyText}>
                            ClinicCare là phòng khám đa khoa ngoại trú. Bạn biết trước bác sĩ, giờ khám và phí khám trước khi đến.
                            Sau khi khám, mọi kết quả nằm chung một chỗ để lần sau bác sĩ xem lại được.
                        </p>
                        <div className={styles.pillars}>
                            <article className={styles.pillarCard}>
                                <span className={styles.pillarIcon} aria-hidden="true">
                                    <CalendarClock size={20} />
                                </span>
                                <h3>Rõ giờ, rõ phí</h3>
                                <p>Chọn khung giờ khám 30 phút và xem trước phí khám từng chuyên khoa ngay trên lịch hẹn.</p>
                            </article>
                            <article className={styles.pillarCard}>
                                <span className={styles.pillarIcon} aria-hidden="true">
                                    <FileCheck2 size={20} />
                                </span>
                                <h3>Hồ sơ liền mạch</h3>
                                <p>Đơn thuốc, sinh hiệu và kết quả cận lâm sàng được lưu cùng một tài khoản cho các lần tái khám.</p>
                            </article>
                        </div>
                    </Reveal>
                </div>
            </div>
        </section>
    );
}
