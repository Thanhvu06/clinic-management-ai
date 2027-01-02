import { ArrowRight } from 'lucide-react';
import { Link } from 'react-router-dom';
import { PublicPageHeader } from '../../../components/public/PublicPageHeader';
import { Reveal } from '../../../components/public/motion/Reveal';
import { HEALTH_GUIDES } from './healthGuidesData';
import styles from './HealthGuides.module.css';

export function HealthGuidesList() {
    const [featured, ...rest] = HEALTH_GUIDES;

    return (
        <div>
            <PublicPageHeader
                crumbs={[{ label: 'Trang chủ', path: '/' }, { label: 'Cẩm nang' }]}
                title="Cẩm nang sức khỏe"
                intro="Hướng dẫn chuẩn bị đi khám, làm xét nghiệm, siêu âm và bảo vệ thông tin dựa trên tài liệu quy trình của phòng khám."
                imageSrc="/images/quy-trinh/kham-benh.webp"
            />

            <section className={`${styles.band} ${styles.bandWhite}`} aria-label="Bài viết nổi bật">
                <div className={styles.container}>
                    <Reveal direction="up">
                        <Link to={`/cam-nang/${featured.slug}`} className={styles.featuredCard}>
                            <div className={styles.featuredMedia}>
                                <img src={featured.image} alt={featured.imageAlt} width={800} height={600} />
                                <span className={styles.photoTag}>Ảnh minh họa</span>
                            </div>
                            <div className={styles.featuredBody}>
                                <span className={styles.category}>{featured.category}</span>
                                <h2>{featured.title}</h2>
                                <p>{featured.summary}</p>
                                <span className={styles.readMore}>
                                    <span>Đọc hướng dẫn</span>
                                    <ArrowRight size={16} aria-hidden="true" />
                                </span>
                            </div>
                        </Link>
                    </Reveal>
                </div>
            </section>

            <section className={`${styles.band} ${styles.bandTint}`} aria-labelledby="guides-list-heading">
                <div className={styles.container}>
                    <Reveal direction="down">
                        <h2 id="guides-list-heading" className={styles.sectionHeading}>Tất cả bài hướng dẫn</h2>
                    </Reveal>
                    <div className={styles.grid}>
                        {rest.map((article, idx) => (
                            <Reveal key={article.slug} direction="up" staggerIndex={idx % 6}>
                                <Link to={`/cam-nang/${article.slug}`} className={styles.card}>
                                    <div className={styles.cardMedia}>
                                        <img src={article.image} alt={article.imageAlt} width={800} height={600} loading="lazy" />
                                        <span className={styles.photoTag}>Ảnh minh họa</span>
                                    </div>
                                    <div className={styles.cardBody}>
                                        <span className={`${styles.category} ${article.isEmergency ? styles.categoryEmergency : ''}`.trim()}>
                                            {article.category}
                                        </span>
                                        <h3>{article.title}</h3>
                                        <p>{article.summary}</p>
                                        <span className={styles.readMore}>
                                            <span>Xem chi tiết</span>
                                            <ArrowRight size={16} aria-hidden="true" />
                                        </span>
                                    </div>
                                </Link>
                            </Reveal>
                        ))}
                    </div>
                </div>
            </section>
        </div>
    );
}
