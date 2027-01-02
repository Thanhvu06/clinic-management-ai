import { useEffect, useState } from 'react';
import { AlertTriangle, CalendarCheck2, Clock3, FileHeart, Lock, MapPin, Phone } from 'lucide-react';
import axiosClient from '../../api/axiosClient';
import { getPublicLocations } from '../../api/publicLocationsApi';
import { getPublicSpecialties } from '../../api/publicSpecialtiesApi';
import { InlineError } from '../../components/common/InlineError';
import { LinkButton } from '../../components/common/LinkButton';
import { LoadingState } from '../../components/common/LoadingState';
import { UpcomingClosedDaysNote } from '../../components/common/UpcomingClosedDaysNote';
import { PublicPageHeader } from '../../components/public/PublicPageHeader';
import { AnimatedCounter } from '../../components/public/motion/AnimatedCounter';
import { Reveal } from '../../components/public/motion/Reveal';
import type { ApiResponse, ClinicLocationDto } from '../../types';
import { getApiErrorMessage } from '../../utils/apiError';
import styles from './AboutPage.module.css';

const CLINIC_AREAS = [
    {
        title: 'Khu vực tiếp nhận',
        desc: 'Đối chiếu giấy tờ tùy thân, mã lịch hẹn và hướng dẫn người bệnh đến đúng phòng khám.',
        image: '/images/co-so/quay-tiep-nhan.webp',
        alt: 'Quầy tiếp nhận người bệnh tại phòng khám',
    },
    {
        title: 'Phòng khám chuyên khoa',
        desc: 'Bác sĩ thăm khám lâm sàng, khai thác bệnh sử, tư vấn và kê đơn điều trị ngoại trú.',
        image: '/images/quy-trinh/kham-benh.webp',
        alt: 'Bác sĩ trao đổi với người bệnh trong phòng khám',
    },
    {
        title: 'Khu vực cận lâm sàng',
        desc: 'Lấy mẫu xét nghiệm, siêu âm, chụp X-quang và đo điện tim theo chỉ định của bác sĩ.',
        image: '/images/chuyen-khoa/tieu-hoa.webp',
        alt: 'Thiết bị siêu âm phục vụ chẩn đoán cận lâm sàng',
    },
    {
        title: 'Nhà thuốc tại chỗ',
        desc: 'Cấp phát thuốc theo đơn bác sĩ ngay trong khuôn viên phòng khám với bảng giá niêm yết công khai.',
        image: '/images/quy-trinh/don-thuoc.webp',
        alt: 'Trao đổi đơn thuốc sau khi khám',
    },
] as const;

export function AboutPage() {
    const [locations, setLocations] = useState<ClinicLocationDto[]>([]);
    const [locationsLoading, setLocationsLoading] = useState(true);
    const [locationsError, setLocationsError] = useState<string | null>(null);
    const [attempt, setAttempt] = useState(0);
    const [counts, setCounts] = useState({ specialties: 0, doctors: 0, packages: 0 });

    useEffect(() => {
        let active = true;
        setLocationsLoading(true);
        setLocationsError(null);

        void getPublicLocations()
            .then(response => {
                if (!active) return;
                if (!response?.success) throw new Error('Không thể tải thông tin cơ sở khám.');
                setLocations(response.data ?? []);
            })
            .catch(err => {
                if (active) setLocationsError(getApiErrorMessage(err, 'Không thể tải thông tin cơ sở khám.'));
            })
            .finally(() => {
                if (active) setLocationsLoading(false);
            });

        return () => { active = false; };
    }, [attempt]);

    useEffect(() => {
        let active = true;
        void Promise.allSettled([
            getPublicSpecialties(),
            axiosClient.get<unknown, ApiResponse<unknown[]>>('/doctors'),
            axiosClient.get<unknown, ApiResponse<unknown[]>>('/health-packages'),
        ]).then(([spec, doc, pkg]) => {
            if (!active) return;
            setCounts({
                specialties: spec.status === 'fulfilled' && spec.value?.success && Array.isArray(spec.value.data) ? spec.value.data.length : 0,
                doctors: doc.status === 'fulfilled' && doc.value?.success && Array.isArray(doc.value.data) ? doc.value.data.length : 0,
                packages: pkg.status === 'fulfilled' && pkg.value?.success && Array.isArray(pkg.value.data) ? pkg.value.data.length : 0,
            });
        });
        return () => { active = false; };
    }, []);

    return (
        <div>
            <PublicPageHeader
                crumbs={[{ label: 'Trang chủ', path: '/' }, { label: 'Giới thiệu' }]}
                title="Giới thiệu phòng khám"
                intro="Phòng khám đa khoa ngoại trú với quy trình đặt lịch rõ ràng, hồ sơ điện tử liền mạch và bảng giá công khai."
                imageSrc="/images/landing/hero-hanh-lang.webp"
            />

            <section className={`${styles.band} ${styles.bandWhite}`} aria-labelledby="about-overview-title">
                <div className={`${styles.container} ${styles.overviewGrid}`}>
                    <Reveal direction="left" className={styles.copyCol}>
                        <h2 id="about-overview-title" className={styles.sectionHeading}>ClinicCare AI là gì?</h2>
                        <p>
                            ClinicCare AI là phòng khám đa khoa ngoại trú. Người bệnh có thể xem trước danh sách chuyên khoa, đội ngũ bác sĩ,
                            lịch trống theo từng khung giờ 30 phút và mức phí khám trước khi xác nhận đặt lịch.
                        </p>
                        <p>
                            Sau buổi khám, thông tin đơn thuốc, sinh hiệu, hóa đơn và kết quả cận lâm sàng đã được bác sĩ duyệt công bố
                            đều hiển thị trực tiếp trên tài khoản cá nhân để bạn theo dõi và dùng lại cho các lần tái khám.
                        </p>
                        {(counts.specialties > 0 || counts.doctors > 0 || counts.packages > 0) && (
                            <div className={styles.statsRow} aria-label="Quy mô hiện tại từ hệ thống">
                                {counts.specialties > 0 && (
                                    <div className={styles.statTile}>
                                        <AnimatedCounter value={counts.specialties} className={styles.statNum} />
                                        <span className={styles.statLabel}>Chuyên khoa</span>
                                    </div>
                                )}
                                {counts.doctors > 0 && (
                                    <div className={styles.statTile}>
                                        <AnimatedCounter value={counts.doctors} className={styles.statNum} />
                                        <span className={styles.statLabel}>Bác sĩ</span>
                                    </div>
                                )}
                                {counts.packages > 0 && (
                                    <div className={styles.statTile}>
                                        <AnimatedCounter value={counts.packages} className={styles.statNum} />
                                        <span className={styles.statLabel}>Gói khám</span>
                                    </div>
                                )}
                            </div>
                        )}
                    </Reveal>

                    <Reveal direction="right">
                        <figure className={styles.figure}>
                            <img
                                src="/images/co-so/phong-cho.webp"
                                alt="Không gian phòng chờ tại phòng khám đa khoa"
                                width={1200}
                                height={800}
                                loading="lazy"
                            />
                            <figcaption className={styles.caption}>Ảnh minh họa</figcaption>
                        </figure>
                    </Reveal>
                </div>
            </section>

            <section className={`${styles.band} ${styles.bandTint}`} aria-labelledby="about-workflow-title">
                <div className={styles.container}>
                    <Reveal direction="down">
                        <h2 id="about-workflow-title" className={styles.sectionHeading}>Cách làm việc tại phòng khám</h2>
                    </Reveal>
                    <div className={styles.threeCol}>
                        <Reveal direction="up" staggerIndex={0}>
                            <article className={styles.workCard}>
                                <span className={styles.workIcon} aria-hidden="true"><CalendarCheck2 size={24} /></span>
                                <h3>Khám theo hẹn</h3>
                                <p>
                                    Chọn bác sĩ, ngày và khung giờ 30 phút còn trống trực tuyến. Khi đến sớm khoảng 15 phút, bạn chỉ cần đọc mã lịch hẹn tại quầy lễ tân để tiếp nhận.
                                </p>
                            </article>
                        </Reveal>
                        <Reveal direction="up" staggerIndex={1}>
                            <article className={styles.workCard}>
                                <span className={styles.workIcon} aria-hidden="true"><FileHeart size={24} /></span>
                                <h3>Hồ sơ điện tử liền mạch</h3>
                                <p>
                                    Lịch sử khám, sinh hiệu, đơn thuốc và kết quả cận lâm sàng đã công bố được lưu chung trên tài khoản bệnh nhân để bác sĩ đối chiếu cho lần khám sau.
                                </p>
                            </article>
                        </Reveal>
                        <Reveal direction="up" staggerIndex={2}>
                            <article className={styles.workCard}>
                                <span className={styles.workIcon} aria-hidden="true"><Lock size={24} /></span>
                                <h3>Bảo vệ dữ liệu người bệnh</h3>
                                <p>
                                    Hệ thống phân quyền chặt chẽ để mỗi người bệnh chỉ xem dữ liệu của chính mình. Thông tin định danh được che lọc trước khi xử lý câu hỏi quy trình.
                                </p>
                            </article>
                        </Reveal>
                    </div>
                </div>
            </section>

            <section className={`${styles.band} ${styles.bandWhite}`} aria-labelledby="about-areas-title">
                <div className={styles.container}>
                    <Reveal direction="down">
                        <h2 id="about-areas-title" className={styles.sectionHeading}>Các khu vực phục vụ</h2>
                    </Reveal>
                    <div className={styles.areaGrid}>
                        {CLINIC_AREAS.map((area, idx) => (
                            <Reveal key={area.title} direction="up" staggerIndex={idx}>
                                <article className={styles.areaCard}>
                                    <div className={styles.areaMedia}>
                                        <img src={area.image} alt={area.alt} width={800} height={600} loading="lazy" />
                                        <span className={styles.caption}>Ảnh minh họa</span>
                                    </div>
                                    <div className={styles.areaBody}>
                                        <h3>{area.title}</h3>
                                        <p>{area.desc}</p>
                                    </div>
                                </article>
                            </Reveal>
                        ))}
                    </div>
                </div>
            </section>

            <section className={`${styles.band} ${styles.bandTint}`} aria-labelledby="about-locations-title">
                <div className={styles.container}>
                    <Reveal direction="down">
                        <h2 id="about-locations-title" className={styles.sectionHeading}>Địa chỉ và giờ làm việc</h2>
                    </Reveal>

                    {locationsLoading ? (
                        <LoadingState message="Đang tải thông tin cơ sở khám..." />
                    ) : locationsError ? (
                        <InlineError message={locationsError} onRetry={() => setAttempt(v => v + 1)} />
                    ) : locations.length > 0 ? (
                        <div className={styles.contactList}>
                            {locations.map(loc => (
                                <article key={loc.id} className={styles.contactCard}>
                                    <div className={styles.contactBody}>
                                        <h3>{loc.name}</h3>
                                        {loc.address && <p><MapPin size={17} aria-hidden="true" /><span>{loc.address}</span></p>}
                                        {loc.openingHours && <p><Clock3 size={17} aria-hidden="true" /><span>{loc.openingHours}</span></p>}
                                        <UpcomingClosedDaysNote days={loc.upcomingClosedDays ?? []} />
                                        {loc.phone && (
                                            <p>
                                                <Phone size={17} aria-hidden="true" />
                                                <a href={`tel:${loc.phone.replace(/\s+/g, '')}`}>{loc.phone}</a>
                                            </p>
                                        )}
                                    </div>
                                    <div className={styles.contactActions}>
                                        <LinkButton type="primary" size="large" to="/patient/book">Đặt lịch khám</LinkButton>
                                        {loc.address && (
                                            <a
                                                href={`https://www.google.com/maps/search/?api=1&query=${encodeURIComponent(loc.address)}`}
                                                target="_blank"
                                                rel="noopener noreferrer"
                                                className={styles.directionsLink}
                                            >
                                                Chỉ đường
                                            </a>
                                        )}
                                    </div>
                                </article>
                            ))}
                        </div>
                    ) : null}
                </div>
            </section>

            <section className={`${styles.band} ${styles.bandWhite}`} aria-labelledby="about-emergency-title">
                <div className={styles.container}>
                    <div className={styles.emergencyPanel} role="note">
                        <div className={styles.emergencyCopy}>
                            <span className={styles.emergencyIcon} aria-hidden="true">
                                <AlertTriangle size={22} />
                            </span>
                            <div>
                                <h2 id="about-emergency-title">Lưu ý về tình huống khẩn cấp</h2>
                                <p>
                                    ClinicCare AI là phòng khám ngoại trú, không thay thế cho dịch vụ cấp cứu và không có điều trị nội trú.
                                    Trường hợp khẩn cấp như đau ngực, khó thở, yếu liệt nửa người, méo miệng, nói khó, co giật, bất tỉnh hoặc chảy máu không cầm, hãy gọi 115 hoặc đến cơ sở cấp cứu gần nhất ngay lập tức.
                                </p>
                            </div>
                        </div>
                        <a href="tel:115" className={styles.emergencyBtn}>
                            <Phone size={18} aria-hidden="true" />
                            <span>Gọi 115 ngay</span>
                        </a>
                    </div>
                </div>
            </section>
        </div>
    );
}
