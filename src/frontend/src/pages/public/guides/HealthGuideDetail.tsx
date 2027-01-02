import { ArrowRight, Phone } from 'lucide-react';
import { Link, useParams } from 'react-router-dom';
import { LinkButton } from '../../../components/common/LinkButton';
import { PublicEmpty } from '../../../components/public/PublicEmpty';
import { PublicPageHeader } from '../../../components/public/PublicPageHeader';
import { Reveal } from '../../../components/public/motion/Reveal';
import { getHealthGuideBySlug, HEALTH_GUIDE_DISCLAIMER, HEALTH_GUIDES } from './healthGuidesData';
import styles from './HealthGuides.module.css';

export function HealthGuideDetail() {
    const { slug } = useParams<{ slug: string }>();
    const article = getHealthGuideBySlug(slug);

    if (!article) {
        return (
            <div>
                <PublicPageHeader
                    crumbs={[{ label: 'Trang chủ', path: '/' }, { label: 'Cẩm nang', path: '/cam-nang' }, { label: 'Không tìm thấy' }]}
                    title="Không tìm thấy bài viết"
                    intro="Bài viết bạn tìm không tồn tại hoặc đường dẫn không chính xác."
                />
                <section className={`${styles.band} ${styles.bandWhite}`}>
                    <div className={styles.container}>
                        <PublicEmpty
                            title="Không tìm thấy bài viết cẩm nang"
                            description="Bạn có thể quay lại danh sách cẩm nang để xem các hướng dẫn hiện có của phòng khám."
                            action={<LinkButton type="primary" to="/cam-nang">Xem danh sách cẩm nang</LinkButton>}
                        />
                    </div>
                </section>
            </div>
        );
    }

    const related = HEALTH_GUIDES.filter(item => item.slug !== article.slug).slice(0, 3);

    return (
        <div>
            <PublicPageHeader
                crumbs={[
                    { label: 'Trang chủ', path: '/' },
                    { label: 'Cẩm nang', path: '/cam-nang' },
                    { label: article.title },
                ]}
                title={article.title}
                intro={article.summary}
                imageSrc={article.image}
            />

            <section className={`${styles.band} ${styles.bandWhite}`}>
                <div className={`${styles.container} ${styles.detailLayout}`}>
                    <aside className={styles.tocAside} aria-label="Mục lục và đặt lịch">
                        <nav className={styles.tocCard} aria-label="Mục lục bài viết">
                            <p className={styles.tocTitle}>Mục lục</p>
                            <ol className={styles.tocList}>
                                {article.sections.map(sec => (
                                    <li key={sec.id}>
                                        <a href={`#${sec.id}`}>{sec.heading}</a>
                                    </li>
                                ))}
                            </ol>
                        </nav>

                        <div className={styles.bookingCard}>
                            {article.isEmergency ? (
                                <>
                                    <p>Khi có dấu hiệu nguy hiểm đe dọa tính mạng, gọi cấp cứu ngay thay vì chờ đặt lịch.</p>
                                    <a href="tel:115" className={styles.emergencyLink}>
                                        <Phone size={17} aria-hidden="true" />
                                        <span>Gọi cấp cứu 115</span>
                                    </a>
                                </>
                            ) : (
                                <p>Cần khám chuyên khoa hoặc làm xét nghiệm theo lịch hẹn?</p>
                            )}
                            <LinkButton type="primary" block size="large" to="/patient/book">
                                Đặt lịch khám
                            </LinkButton>
                        </div>
                    </aside>

                    <article className={styles.articleMain}>
                        <figure className={styles.articleFigure}>
                            <img src={article.image} alt={article.imageAlt} width={800} height={600} />
                            <figcaption className={styles.photoTag}>Ảnh minh họa</figcaption>
                        </figure>

                        {article.sections.map(sec => (
                            <section key={sec.id} id={sec.id} className={styles.articleSection}>
                                <h2>{sec.heading}</h2>
                                {sec.paragraphs.map(text => (
                                    <p key={text}>{text}</p>
                                ))}
                                {sec.bullets && sec.bullets.length > 0 && (
                                    <ul>
                                        {sec.bullets.map(bullet => (
                                            <li key={bullet}>{bullet}</li>
                                        ))}
                                    </ul>
                                )}
                            </section>
                        ))}

                        <footer className={styles.sourceBox}>
                            <p>
                                <strong>Tài liệu nguồn:</strong> {article.sourceDocs.join(' · ')}
                            </p>
                            <p className={styles.disclaimer}>{HEALTH_GUIDE_DISCLAIMER}</p>
                        </footer>
                    </article>
                </div>
            </section>

            <section className={`${styles.band} ${styles.bandTint}`} aria-labelledby="related-guides-title">
                <div className={styles.container}>
                    <Reveal direction="down">
                        <h2 id="related-guides-title" className={styles.sectionHeading}>Bài liên quan</h2>
                    </Reveal>
                    <div className={styles.grid}>
                        {related.map((item, idx) => (
                            <Reveal key={item.slug} direction="up" staggerIndex={idx}>
                                <Link to={`/cam-nang/${item.slug}`} className={styles.card}>
                                    <div className={styles.cardMedia}>
                                        <img src={item.image} alt={item.imageAlt} width={800} height={600} loading="lazy" />
                                        <span className={styles.photoTag}>Ảnh minh họa</span>
                                    </div>
                                    <div className={styles.cardBody}>
                                        <span className={`${styles.category} ${item.isEmergency ? styles.categoryEmergency : ''}`.trim()}>
                                            {item.category}
                                        </span>
                                        <h3>{item.title}</h3>
                                        <p>{item.summary}</p>
                                        <span className={styles.readMore}>
                                            <span>Đọc tiếp</span>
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
