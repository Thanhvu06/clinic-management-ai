import { Link } from 'react-router-dom';
import { LinkButton } from '../common/LinkButton';
import { packageImage } from '../../pages/public/landing/landingImages';
import { specialtyImage } from '../../pages/public/landing/specialtyImages';
import { formatDoctorName } from '../../utils/doctorNameHelper';
import { formatVndCurrency, parseIncludedServices } from '../../utils/formatters';
import styles from './PublicCards.module.css';

type HeadingLevel = 'h2' | 'h3';
const VISIBLE_SERVICES = 3;

export interface SpecialtyCardData { id: number; specialtyName?: string; name?: string; description?: string; aiEnabled?: boolean }

export function SpecialtyCard({ specialty, heading: Heading = 'h2' }: { specialty: SpecialtyCardData; heading?: HeadingLevel }) {
    const name = specialty.specialtyName || specialty.name || '';
    const image = specialtyImage(name);
    return <article className={styles.card}>
        <img className={styles.photo} src={image.src} alt={image.alt} width={800} height={600} loading="lazy" />
        <div className={styles.body}>
            <Heading>{name}</Heading>
            {specialty.description && <p>{specialty.description}</p>}
            {specialty.aiEnabled && <span className={styles.note}>Trợ lý AI có thể gợi ý khoa này</span>}
            <div className={styles.actions}>
                <LinkButton type="primary" to={`/patient/book?specialtyId=${specialty.id}`}>Đặt lịch</LinkButton>
                <Link to={`/specialties/${specialty.id}`}>Xem chi tiết</Link>
            </div>
        </div>
    </article>;
}

export interface DoctorCardData {
    id: number; fullName: string; academicTitle?: string; experienceYears?: number; description?: string;
    specialtyId?: number; specialtyName?: string; specialties?: Array<{ id: number; specialtyName: string }>;
}

const initials = (name = '') => {
    const parts = name.trim().split(/\s+/).filter(Boolean);
    return parts.length < 2 ? (parts[0] ?? 'BS').slice(0, 2).toUpperCase() : (parts.at(-2)![0] + parts.at(-1)![0]).toUpperCase();
};

const isRedundantExperienceBio = (description?: string, experienceYears?: number) => {
    if (!description || !experienceYears || experienceYears <= 0) return false;
    return /^bác sĩ chuyên khoa tại cliniccare ai với \d+ năm kinh nghiệm/i.test(description.trim());
};

export function DoctorCard({ doctor, bookingSpecialtyId = doctor.specialtyId, heading: Heading = 'h2' }: {
    doctor: DoctorCardData; bookingSpecialtyId?: number | string; heading?: HeadingLevel;
}) {
    const specialtyNames = doctor.specialties?.map(item => item.specialtyName).join(' · ') || doctor.specialtyName;
    const showDescription = Boolean(doctor.description && !isRedundantExperienceBio(doctor.description, doctor.experienceYears));
    return <article className={`${styles.card} ${styles.doctorCard}`}>
        <div className={styles.body}>
            <div className={styles.identity}>
                <span className={styles.avatar} aria-hidden="true">{initials(doctor.fullName)}</span>
                <div>
                    <Heading>{formatDoctorName(doctor.academicTitle, doctor.fullName)}</Heading>
                    {specialtyNames && <span className={styles.note}>{specialtyNames}</span>}
                </div>
            </div>
            {doctor.experienceYears !== undefined && <span className={styles.note}>{doctor.experienceYears > 0 ? `${doctor.experienceYears} năm kinh nghiệm` : 'Chưa cập nhật kinh nghiệm'}</span>}
            {showDescription && <p>{doctor.description}</p>}
            <div className={styles.actions}>
                <LinkButton type="primary" to={`/patient/book?doctorId=${doctor.id}${bookingSpecialtyId ? `&specialtyId=${bookingSpecialtyId}` : ''}`}>Đặt lịch khám</LinkButton>
                <Link to={`/doctors/${doctor.id}`}>Xem hồ sơ</Link>
            </div>
        </div>
    </article>;
}

export interface PackageCardData {
    id: number; code: string; name: string; targetAudience?: string; description?: string; price: number;
    includedServices?: string[]; includedServicesJson?: string;
}

export function PackageCard({ pkg, heading: Heading = 'h2' }: { pkg: PackageCardData; heading?: HeadingLevel }) {
    const services = pkg.includedServices?.length ? pkg.includedServices : parseIncludedServices(pkg.includedServicesJson);
    return <article className={styles.card}>
        <img className={styles.photo} src={packageImage(pkg.name) ?? '/images/landing/goi-tong-quat.webp'} alt={`Minh họa ${pkg.name}`} width={800} height={600} loading="lazy" />
        <div className={styles.body}>
            <span className={styles.note}>{pkg.code}</span>
            <Heading>{pkg.name}</Heading>
            {pkg.targetAudience && <span className={styles.note}>Dành cho: {pkg.targetAudience}</span>}
            {pkg.description && <p>{pkg.description}</p>}
            {services.length > 0 && <ul className={styles.services}>
                {services.slice(0, VISIBLE_SERVICES).map(service => <li key={service}>{service}</li>)}
                {services.length > VISIBLE_SERVICES && <li className={styles.moreServices}>và {services.length - VISIBLE_SERVICES} dịch vụ khác</li>}
            </ul>}
            <strong className={styles.price}>{formatVndCurrency(pkg.price)}</strong>
            <div className={styles.actions}>
                <LinkButton type="primary" to={`/patient/health-packages/${pkg.id}/register`}>Đăng ký</LinkButton>
                <Link to={`/health-packages/${pkg.id}`}>Chi tiết</Link>
            </div>
        </div>
    </article>;
}

export const CardSkeletons = ({ count = 6, className = styles.grid }: { count?: number; className?: string }) =>
    <div className={className} role="status" aria-label="Đang tải danh sách">{Array.from({ length: count }, (_, index) => <div key={index} className={styles.skeleton} />)}</div>;
