import { ClipboardList, Clock3, MapPin, MessageCircle, PackageCheck, Phone, Pill, Stethoscope } from 'lucide-react';
import { Link } from 'react-router-dom';
import { ChatConsultationLink } from '../../../components/chat/ChatConsultationLink';
import { LinkButton } from '../../../components/common/LinkButton';
import { UpcomingClosedDaysNote } from '../../../components/common/UpcomingClosedDaysNote';
import type { ClinicLocationDto } from '../../../types';
import { EarliestSlots } from './EarliestSlots';
import { LandingSearch } from './LandingSearch';
import type { LandingDoctor, LandingPackage, LandingSpecialty } from './landingTypes';
import shared from './LandingSections.module.css';
import styles from './LandingHero.module.css';

export function LandingHero({ location, specialties, doctors, healthPackages, loading, onLookup }: {
    location?: ClinicLocationDto; specialties: LandingSpecialty[]; doctors: LandingDoctor[];
    healthPackages: LandingPackage[]; loading: boolean; onLookup: () => void;
}) {
    const closedDays = location?.upcomingClosedDays ?? [];
    return <>
        {location && (location.phone || location.openingHours || location.address) && <div className={styles.infoStrip}>
            <div className={`${shared.container} ${styles.infoContent}`}>
                {location.phone && <a className={styles.phone} href={`tel:${location.phone.replace(/\s+/g, '')}`}><Phone size={14} aria-hidden="true" />{location.phone}</a>}
                {location.openingHours && <span className={styles.hours}><Clock3 size={14} aria-hidden="true" />{location.openingHours}</span>}
                {location.address && <span className={styles.address}><MapPin size={14} aria-hidden="true" /><span className={styles.addressText}>{location.address}</span></span>}
                {closedDays.length > 0 && <div className={styles.closedNotice}><UpcomingClosedDaysNote days={closedDays} variant="inline" /></div>}
            </div>
        </div>}
        <section className={styles.hero} aria-labelledby="landing-title">
            <div className={styles.heroTop}>
                <img className={styles.heroImage} src="/images/landing/hero-hanh-lang.webp" alt="Hành lang sáng thoáng tại cơ sở y tế" width={1600} height={900} fetchPriority="high" />
                <div className={shared.container}>
                    <div className={styles.heroCopy}>
                        <h1 id="landing-title">Đặt lịch khám tại <span>ClinicCare AI</span></h1>
                        <p>Khám theo lịch hẹn, xem đơn thuốc và kết quả xét nghiệm trực tuyến.</p>
                        <div className={styles.actions}>
                            <LinkButton type="primary" size="large" to="/patient/book">Đặt lịch khám</LinkButton>
                            <ChatConsultationLink to="/patient/ai-consultation" className={styles.secondary}><MessageCircle size={20} aria-hidden="true" />Hỏi trợ lý AI</ChatConsultationLink>
                        </div>
                        <LandingSearch specialties={specialties} doctors={doctors} healthPackages={healthPackages} />
                    </div>
                </div>
            </div>
            <div className={styles.booking}>
                <div className={shared.container}><EarliestSlots doctors={doctors} loading={loading} /></div>
            </div>
            <div className={shared.container}>
                <nav className={styles.quickLinks} aria-label="Lối tắt">
                    <button type="button" onClick={onLookup}><ClipboardList size={22} aria-hidden="true" /><span>Tra cứu lịch hẹn</span></button>
                    <Link to="/doctors"><Stethoscope size={22} aria-hidden="true" /><span>Tìm bác sĩ</span></Link>
                    <Link to="/health-packages"><PackageCheck size={22} aria-hidden="true" /><span>Gói khám</span></Link>
                    <Link to="/medicines"><Pill size={22} aria-hidden="true" /><span>Bảng giá thuốc</span></Link>
                </nav>
            </div>
        </section>
    </>;
}
