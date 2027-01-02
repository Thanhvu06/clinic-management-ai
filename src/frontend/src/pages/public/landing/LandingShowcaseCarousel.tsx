import { ArrowRight } from 'lucide-react';
import { Link } from 'react-router-dom';
import { AssistantAvatar } from '../../../components/assistant/AssistantAvatar';
import { ChatConsultationLink } from '../../../components/chat/ChatConsultationLink';
import { PublicCarousel, type CarouselItem } from '../../../components/public/motion/PublicCarousel';
import { Reveal } from '../../../components/public/motion/Reveal';
import { formatVndCurrency } from '../../../utils/formatters';
import type { LandingPackage, LandingSpecialty } from './landingTypes';
import { matchesKeyword } from './matchesKeyword';
import shared from './LandingSections.module.css';
import styles from './LandingShowcaseCarousel.module.css';

interface LandingShowcaseCarouselProps {
    specialties: LandingSpecialty[];
    packages: LandingPackage[];
}

export function LandingShowcaseCarousel({ specialties, packages }: LandingShowcaseCarouselProps) {
    const generalPkg = packages.find(pkg => matchesKeyword(pkg.name, ['tổng quát']));
    const pediatricSpec = specialties.find(spec => matchesKeyword(spec.specialtyName || spec.name || '', ['nhi']));
    const obgynSpec = specialties.find(spec => matchesKeyword(spec.specialtyName || spec.name || '', ['sản', 'phụ khoa']));

    const slides: CarouselItem[] = [
        {
            key: 'general-package',
            label: 'Gói khám tổng quát',
            content: (
                <article className={styles.bannerCard}>
                    <div className={styles.mediaPane}>
                        <img
                            src="/images/landing/goi-tong-quat.webp"
                            alt="Minh họa gói khám sức khỏe tổng quát"
                            width={1000}
                            height={750}
                            loading="lazy"
                        />
                        <span className={styles.mediaCaption}>Ảnh minh họa</span>
                    </div>
                    <div className={styles.copyPane}>
                        <h3>Gói khám tổng quát</h3>
                        <p>
                            {generalPkg
                                ? `${generalPkg.name} với mức phí ${formatVndCurrency(generalPkg.price)}, giúp kiểm tra sức khỏe định kỳ và tầm soát sớm ngay trong một buổi khám.`
                                : 'Kiểm tra sức khỏe định kỳ theo danh mục dịch vụ và biểu phí công khai, phù hợp cho người trưởng thành theo dõi sức khỏe hằng năm.'}
                        </p>
                        <Link to={generalPkg ? `/health-packages/${generalPkg.id}` : '/health-packages'} className={styles.ctaBtn}>
                            <span>Xem gói khám tổng quát</span>
                            <ArrowRight size={17} className={styles.ctaArrow} aria-hidden="true" />
                        </Link>
                    </div>
                </article>
            ),
        },
        {
            key: 'pediatrics',
            label: 'Khám nhi',
            content: (
                <article className={styles.bannerCard}>
                    <div className={styles.mediaPane}>
                        <img
                            src="/images/chuyen-khoa/nhi-khoa.webp"
                            alt="Bác sĩ nghe phổi cho một bé gái"
                            width={800}
                            height={600}
                            loading="lazy"
                        />
                        <span className={styles.mediaCaption}>Ảnh minh họa</span>
                    </div>
                    <div className={styles.copyPane}>
                        <h3>Khám nhi</h3>
                        <p>
                            {pediatricSpec?.description
                                ? `${pediatricSpec.description}. Đặt lịch trước để giảm thời gian chờ cho bé.`
                                : 'Thăm khám, chẩn đoán và theo dõi các bệnh lý thường gặp ở trẻ em theo khung giờ hẹn chủ động.'}
                        </p>
                        <Link to={pediatricSpec ? `/specialties/${pediatricSpec.id}` : '/specialties'} className={styles.ctaBtn}>
                            <span>Xem chuyên khoa Nhi</span>
                            <ArrowRight size={17} className={styles.ctaArrow} aria-hidden="true" />
                        </Link>
                    </div>
                </article>
            ),
        },
        {
            key: 'obgyn',
            label: 'Khám sản phụ khoa',
            content: (
                <article className={styles.bannerCard}>
                    <div className={styles.mediaPane}>
                        <img
                            src="/images/chuyen-khoa/san-phu-khoa.webp"
                            alt="Đầu dò siêu âm trên bụng thai phụ"
                            width={800}
                            height={600}
                            loading="lazy"
                        />
                        <span className={styles.mediaCaption}>Ảnh minh họa</span>
                    </div>
                    <div className={styles.copyPane}>
                        <h3>Khám sản phụ khoa</h3>
                        <p>
                            {obgynSpec?.description
                                ? `${obgynSpec.description}. Xem lịch trống của bác sĩ và chủ động chọn giờ phù hợp.`
                                : 'Khám thai định kỳ, siêu âm và tư vấn sức khỏe phụ khoa cùng bác sĩ chuyên khoa theo lịch hẹn.'}
                        </p>
                        <Link to={obgynSpec ? `/specialties/${obgynSpec.id}` : '/specialties'} className={styles.ctaBtn}>
                            <span>Xem khoa Sản phụ khoa</span>
                            <ArrowRight size={17} className={styles.ctaArrow} aria-hidden="true" />
                        </Link>
                    </div>
                </article>
            ),
        },
        {
            key: 'assistant-booking',
            label: 'Trợ lý đặt lịch',
            content: (
                <article className={styles.bannerCard}>
                    <div className={styles.mediaPane}>
                        <img
                            src="/images/co-so/quay-tiep-nhan.webp"
                            alt="Khu vực quầy tiếp nhận người bệnh tại phòng khám"
                            width={1200}
                            height={800}
                            loading="lazy"
                        />
                        <span className={styles.mediaCaption}>Ảnh minh họa</span>
                    </div>
                    <div className={styles.copyPane}>
                        <div className={styles.bannerTop}>
                            <AssistantAvatar size={48} />
                            <h3>Trợ lý đặt lịch</h3>
                        </div>
                        <p>
                            Mô tả triệu chứng bạn đang gặp để được gợi ý chuyên khoa phù hợp, kiểm tra giờ trống và mở biểu mẫu đặt lịch ngay.
                        </p>
                        <ChatConsultationLink to="/patient/ai-consultation" className={styles.ctaBtn}>
                            <span>Mở trợ lý đặt lịch</span>
                            <ArrowRight size={17} className={styles.ctaArrow} aria-hidden="true" />
                        </ChatConsultationLink>
                    </div>
                </article>
            ),
        },
    ];

    return (
        <section className={`${shared.section} ${shared.bandTint}`} aria-label="Băng giới thiệu dịch vụ nổi bật">
            <div className={shared.container}>
                <Reveal direction="up">
                    <PublicCarousel ariaLabel="Dịch vụ và chuyên khoa nổi bật" items={slides} variant="slide" autoPlayMs={5000} />
                </Reveal>
            </div>
        </section>
    );
}
