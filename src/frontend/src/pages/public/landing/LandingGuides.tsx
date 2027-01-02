import { ArrowRight } from 'lucide-react';
import { Link } from 'react-router-dom';
import { Reveal } from '../../../components/public/motion/Reveal';
import { HEALTH_GUIDES } from '../guides/healthGuidesData';
import shared from './LandingSections.module.css';
import styles from './LandingGuides.module.css';

const HOME_GUIDES = HEALTH_GUIDES.slice(0, 3);

export function LandingGuides() {
    return (
        <section className={`${shared.section} ${shared.bandWhite}`} aria-labelledby="landing-guides-title">
            <div className={shared.container}>
                <Reveal direction="down">
                    <div className={shared.sectionHeader}>
                        <h2 id="landing-guides-title">Cẩm nang sức khỏe</h2>
                        <Link to="/cam-nang" className={shared.arrowLink}>
                            <span>Xem tất cả cẩm nang</span>
                            <ArrowRight size={16} className={shared.arrowIcon} aria-hidden="true" />
                        </Link>
                    </div>
                </Reveal>
                <div className={styles.grid}>
                    {HOME_GUIDES.map((article, idx) => (
                        <Reveal key={article.slug} direction="up" staggerIndex={idx}>
                            <Link to={`/cam-nang/${article.slug}`} className={styles.card}>
                                <div className={styles.media}>
                                    <img src={article.image} alt={article.imageAlt} width={800} height={600} loading="lazy" />
                                    <span className={styles.photoTag}>Ảnh minh họa</span>
                                </div>
                                <div className={styles.body}>
                                    <span className={styles.category}>{article.category}</span>
                                    <h3>{article.title}</h3>
                                    <p>{article.summary}</p>
                                    <span className={styles.readMore}>
                                        <span>Đọc hướng dẫn</span>
                                        <ArrowRight size={16} className={shared.arrowIcon} aria-hidden="true" />
                                    </span>
                                </div>
                            </Link>
                        </Reveal>
                    ))}
                </div>
            </div>
        </section>
    );
}
