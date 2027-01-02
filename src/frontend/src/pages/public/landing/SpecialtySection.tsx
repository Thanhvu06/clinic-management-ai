import { useState } from 'react';
import { ArrowRight, GalleryHorizontal, LayoutGrid } from 'lucide-react';
import { Link } from 'react-router-dom';
import { ChatConsultationLink } from '../../../components/chat/ChatConsultationLink';
import { PublicCarousel, type CarouselItem } from '../../../components/public/motion/PublicCarousel';
import { Reveal } from '../../../components/public/motion/Reveal';
import type { LandingSpecialty } from './landingTypes';
import { specialtyImage } from './specialtyImages';
import shared from './LandingSections.module.css';
import styles from './SpecialtySection.module.css';

const VISIBLE_SPECIALTIES = 8;

export function SpecialtySection({ specialties }: { specialties: LandingSpecialty[] }) {
    const [viewMode, setViewMode] = useState<'carousel' | 'grid'>('carousel');
    if (!specialties.length) return null;

    const visible = specialties.slice(0, VISIBLE_SPECIALTIES);
    const others = specialties.slice(VISIBLE_SPECIALTIES);

    const renderCard = (spec: LandingSpecialty) => {
        const name = spec.specialtyName || spec.name || '';
        const image = specialtyImage(name);
        return (
            <Link key={spec.id} to={`/specialties/${spec.id}`} className={styles.item}>
                <span className={styles.photo}>
                    <img src={image.src} alt={image.alt} width={800} height={600} loading="lazy" />
                </span>
                <span className={styles.name}>{name}</span>
                {spec.description && <span className={styles.description}>{spec.description}</span>}
            </Link>
        );
    };

    const carouselItems: CarouselItem[] = visible.map(spec => ({
        key: spec.id,
        label: spec.specialtyName || spec.name || `Chuyên khoa ${spec.id}`,
        content: renderCard(spec),
    }));

    return (
        <section id="specialties" className={`${shared.section} ${shared.bandWhite}`} aria-labelledby="landing-specialties-title">
            <div className={shared.container}>
                <Reveal direction="down">
                    <div className={styles.headerRow}>
                        <h2 id="landing-specialties-title">Chuyên khoa</h2>
                        <div className={styles.headerControls}>
                            <button
                                type="button"
                                className={styles.viewToggle}
                                onClick={() => setViewMode(mode => (mode === 'carousel' ? 'grid' : 'carousel'))}
                            >
                                {viewMode === 'carousel' ? (
                                    <>
                                        <LayoutGrid size={16} aria-hidden="true" />
                                        <span>Xem dạng lưới</span>
                                    </>
                                ) : (
                                    <>
                                        <GalleryHorizontal size={16} aria-hidden="true" />
                                        <span>Xem dạng băng trượt</span>
                                    </>
                                )}
                            </button>
                            <Link to="/specialties" className={shared.arrowLink}>
                                <span>Xem tất cả chuyên khoa</span>
                                <ArrowRight size={16} className={shared.arrowIcon} aria-hidden="true" />
                            </Link>
                        </div>
                    </div>
                </Reveal>

                {viewMode === 'carousel' ? (
                    <PublicCarousel
                        ariaLabel="Danh sách chuyên khoa nổi bật"
                        items={carouselItems}
                        variant="coverflow"
                        autoPlayMs={5000}
                    />
                ) : (
                    <div className={styles.grid}>
                        {visible.map((spec, idx) => (
                            <Reveal key={spec.id} direction="up" staggerIndex={idx % 6}>
                                {renderCard(spec)}
                            </Reveal>
                        ))}
                    </div>
                )}

                <div className={styles.more}>
                    <p>
                        <strong>Chưa biết nên khám khoa nào?</strong>
                        <span><ChatConsultationLink to="/patient/ai-consultation">Hỏi trợ lý AI</ChatConsultationLink> để được gợi ý chuyên khoa theo triệu chứng.</span>
                    </p>
                    {others.length > 0 && (
                        <nav aria-label="Chuyên khoa khác">
                            {others.map(spec => (
                                <Link key={spec.id} to={`/specialties/${spec.id}`}>{spec.specialtyName || spec.name}</Link>
                            ))}
                        </nav>
                    )}
                </div>
            </div>
        </section>
    );
}
