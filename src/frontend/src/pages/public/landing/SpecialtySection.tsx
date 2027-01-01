import { Link } from 'react-router-dom';
import { ChatConsultationLink } from '../../../components/chat/ChatConsultationLink';
import type { LandingSpecialty } from './landingTypes';
import { specialtyImage } from './specialtyImages';
import shared from './LandingSections.module.css';
import styles from './SpecialtySection.module.css';

const VISIBLE_SPECIALTIES = 8;

export function SpecialtySection({ specialties }: { specialties: LandingSpecialty[] }) {
    if (!specialties.length) return null;
    const others = specialties.slice(VISIBLE_SPECIALTIES);
    return <section id="specialties" className={shared.section} aria-labelledby="landing-specialties-title">
        <div className={shared.container}>
            <div className={shared.sectionHeader}><h2 id="landing-specialties-title">Chuyên khoa</h2><Link to="/specialties">Xem tất cả chuyên khoa</Link></div>
            <div className={styles.grid}>
                {specialties.slice(0, VISIBLE_SPECIALTIES).map(spec => {
                    const name = spec.specialtyName || spec.name || '';
                    const image = specialtyImage(name);
                    return <Link key={spec.id} to={`/specialties/${spec.id}`} className={styles.item}>
                        <span className={styles.photo}><img src={image.src} alt={image.alt} width={800} height={600} loading="lazy" /></span>
                        <span className={styles.name}>{name}</span>
                        {spec.description && <span className={styles.description}>{spec.description}</span>}
                    </Link>;
                })}
                <div className={styles.more}>
                    <p>
                        <strong>Chưa biết nên khám khoa nào?</strong>
                        <span><ChatConsultationLink to="/patient/ai-consultation">Hỏi trợ lý AI</ChatConsultationLink> để được gợi ý chuyên khoa theo triệu chứng.</span>
                    </p>
                    {others.length > 0 && <nav aria-label="Chuyên khoa khác">
                        {others.map(spec => <Link key={spec.id} to={`/specialties/${spec.id}`}>{spec.specialtyName || spec.name}</Link>)}
                    </nav>}
                </div>
            </div>
        </div>
    </section>;
}
