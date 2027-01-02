import { useEffect, useState } from 'react';
import { ClipboardList, PackageCheck, Pause, Pill, Play, Stethoscope } from 'lucide-react';
import { Link } from 'react-router-dom';
import { AssistantAvatar } from '../../../components/assistant/AssistantAvatar';
import { ChatConsultationLink } from '../../../components/chat/ChatConsultationLink';
import { LinkButton } from '../../../components/common/LinkButton';
import { usePrefersReducedMotion } from '../../../components/public/motion/usePrefersReducedMotion';
import type { ClinicLocationDto } from '../../../types';
import { EarliestSlots } from './EarliestSlots';
import { LandingSearch } from './LandingSearch';
import type { LandingDoctor, LandingPackage, LandingSpecialty } from './landingTypes';
import shared from './LandingSections.module.css';
import styles from './LandingHero.module.css';

const HERO_SLIDES = [
    { src: '/images/landing/hero-hanh-lang.webp', alt: 'Hành lang sáng thoáng tại cơ sở y tế', width: 1600, height: 900 },
    { src: '/images/co-so/quay-tiep-nhan.webp', alt: '', width: 1200, height: 800 },
    { src: '/images/co-so/phong-cho.webp', alt: '', width: 1200, height: 800 },
    { src: '/images/landing/goi-tong-quat.webp', alt: '', width: 1000, height: 750 },
] as const;

const HERO_INTERVAL_MS = 6000;

export function LandingHero({ specialties, doctors, healthPackages, loading, onLookup }: {
    location?: ClinicLocationDto; specialties: LandingSpecialty[]; doctors: LandingDoctor[];
    healthPackages: LandingPackage[]; loading: boolean; onLookup: () => void;
}) {
    const reducedMotion = usePrefersReducedMotion();
    const [activeSlide, setActiveSlide] = useState(0);
    const [paused, setPaused] = useState(false);
    const [tabHidden, setTabHidden] = useState(
        () => typeof document !== 'undefined' && document.visibilityState === 'hidden',
    );

    useEffect(() => {
        if (typeof document === 'undefined') return;
        const onVisibility = () => setTabHidden(document.visibilityState === 'hidden');
        document.addEventListener('visibilitychange', onVisibility);
        return () => document.removeEventListener('visibilitychange', onVisibility);
    }, []);

    const running = !reducedMotion && !paused && !tabHidden;

    useEffect(() => {
        if (!running) return;
        const timer = window.setInterval(() => {
            setActiveSlide(prev => (prev + 1) % HERO_SLIDES.length);
        }, HERO_INTERVAL_MS);
        return () => window.clearInterval(timer);
    }, [running]);

    return (
        <section className={styles.hero} aria-labelledby="landing-title">
            <div className={styles.heroStage}>
                <div className={styles.heroSlides}>
                    {HERO_SLIDES.map((slide, index) => {
                        const isActive = index === activeSlide;
                        return (
                            <div
                                key={slide.src}
                                className={`${styles.heroSlide} ${isActive ? styles.heroSlideActive : ''} ${isActive && running ? styles.heroSlideZoom : ''}`.trim()}
                                aria-hidden={index > 0 || undefined}
                            >
                                <img
                                    className={styles.heroSlideImg}
                                    src={slide.src}
                                    alt={slide.alt}
                                    width={slide.width}
                                    height={slide.height}
                                    fetchPriority={index === 0 ? 'high' : undefined}
                                    loading={index === 0 ? undefined : 'lazy'}
                                />
                            </div>
                        );
                    })}
                </div>
                <div className={styles.heroOverlay} aria-hidden="true" />

                <div className={`${shared.container} ${styles.heroContentWrap}`}>
                    <div className={styles.heroCopy}>
                        <p className={`${styles.eyebrow} ${styles.heroEnter0}`}>Phòng khám đa khoa tại Thủ Dầu Một</p>
                        <h1 id="landing-title" className={styles.heroEnter1}>Đặt lịch khám tại <span>ClinicCare AI</span></h1>
                        <p className={`${styles.lead} ${styles.heroEnter2}`}>
                            Chọn bác sĩ, chọn giờ, đến đúng hẹn. Kết quả và đơn thuốc xem lại ngay trên tài khoản của bạn.
                        </p>
                        <div className={`${styles.actions} ${styles.heroEnter3}`}>
                            <LinkButton type="primary" size="large" to="/patient/book" className={styles.primaryCta}>Đặt lịch khám</LinkButton>
                            <ChatConsultationLink to="/patient/ai-consultation" className={styles.secondary}>
                                <AssistantAvatar size={32} />
                                <span>Hỏi trợ lý AI</span>
                            </ChatConsultationLink>
                        </div>
                        <div className={`${styles.searchWrap} ${styles.heroEnter4}`}>
                            <LandingSearch specialties={specialties} doctors={doctors} healthPackages={healthPackages} />
                        </div>
                    </div>
                </div>

                {!reducedMotion && (
                    <button
                        type="button"
                        className={styles.slideToggle}
                        onClick={() => setPaused(prev => !prev)}
                        aria-label={paused ? 'Tiếp tục chuyển ảnh nền' : 'Tạm dừng chuyển ảnh nền'}
                    >
                        {paused ? <Play size={14} aria-hidden="true" /> : <Pause size={14} aria-hidden="true" />}
                        <span>{paused ? 'Tiếp tục' : 'Tạm dừng'}</span>
                    </button>
                )}
            </div>

            <div className={styles.booking}>
                <div className={shared.container}>
                    <EarliestSlots doctors={doctors} loading={loading} />
                </div>
            </div>

            <div className={`${shared.container} ${styles.quickWrap}`}>
                <nav className={styles.quickLinks} aria-label="Lối tắt">
                    <button type="button" onClick={onLookup}>
                        <span className={`${styles.quickIcon} ${styles.iconLookup}`} aria-hidden="true">
                            <ClipboardList size={22} />
                        </span>
                        <span>Tra cứu lịch hẹn</span>
                    </button>
                    <Link to="/doctors">
                        <span className={`${styles.quickIcon} ${styles.iconDoctor}`} aria-hidden="true">
                            <Stethoscope size={22} />
                        </span>
                        <span>Tìm bác sĩ</span>
                    </Link>
                    <Link to="/health-packages">
                        <span className={`${styles.quickIcon} ${styles.iconPackage}`} aria-hidden="true">
                            <PackageCheck size={22} />
                        </span>
                        <span>Gói khám</span>
                    </Link>
                    <Link to="/medicines">
                        <span className={`${styles.quickIcon} ${styles.iconMedicine}`} aria-hidden="true">
                            <Pill size={22} />
                        </span>
                        <span>Bảng giá thuốc</span>
                    </Link>
                </nav>
            </div>
        </section>
    );
}
