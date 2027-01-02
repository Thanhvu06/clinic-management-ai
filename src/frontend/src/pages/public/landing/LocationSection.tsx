import { ArrowRight } from 'lucide-react';
import { Link } from 'react-router-dom';
import { UpcomingClosedDaysNote } from '../../../components/common/UpcomingClosedDaysNote';
import { Reveal } from '../../../components/public/motion/Reveal';
import type { ClinicLocationDto } from '../../../types';
import { LocationPhoto } from './LocationPhoto';
import shared from './LandingSections.module.css';
import styles from './LocationSection.module.css';

export function LocationSection({ locations }: { locations: ClinicLocationDto[] }) {
    if (!locations.length) return null;

    return (
        <section id="locations" className={`${shared.section} ${shared.bandWhite}`} aria-labelledby="landing-locations-title">
            <div className={shared.container}>
                <Reveal direction="down">
                    <div className={shared.sectionHeader}>
                        <h2 id="landing-locations-title">{locations.length === 1 ? 'Liên hệ' : 'Cơ sở khám'}</h2>
                        {locations.length > 1 && (
                            <Link to="/locations" className={shared.arrowLink}>
                                <span>Tất cả cơ sở</span>
                                <ArrowRight size={16} className={shared.arrowIcon} aria-hidden="true" />
                            </Link>
                        )}
                    </div>
                </Reveal>
                <div className={locations.length === 1 ? styles.single : styles.grid}>
                    {locations.length === 1 && (
                        <Reveal direction="left">
                            <LocationPhoto locationId={locations[0].id} className={styles.photo} lazy />
                        </Reveal>
                    )}
                    {locations.slice(0, 4).map(loc => (
                        <Reveal key={loc.id} direction="right">
                            <article className={styles.location}>
                                <div>
                                    <h3>{loc.name}</h3>
                                    <p>{loc.address}</p>
                                </div>
                                <div>
                                    {loc.openingHours && <p className={shared.muted}>Giờ làm việc: {loc.openingHours}</p>}
                                    <UpcomingClosedDaysNote days={loc.upcomingClosedDays ?? []} />
                                    {loc.phone && (
                                        <p className={shared.muted}>
                                            Điện thoại: <a href={`tel:${loc.phone.replace(/\s+/g, '')}`}>{loc.phone}</a>
                                        </p>
                                    )}
                                </div>
                                {loc.address && (
                                    <a
                                        href={`https://www.google.com/maps/search/?api=1&query=${encodeURIComponent(loc.address)}`}
                                        target="_blank"
                                        rel="noopener noreferrer"
                                        className={styles.directions}
                                    >
                                        Chỉ đường
                                    </a>
                                )}
                            </article>
                        </Reveal>
                    ))}
                </div>
            </div>
        </section>
    );
}
