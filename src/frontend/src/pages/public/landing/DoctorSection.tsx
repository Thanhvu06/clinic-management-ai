import { Link } from 'react-router-dom';
import { formatDoctorName } from '../../../utils/doctorNameHelper';
import type { LandingDoctor } from './landingTypes';
import shared from './LandingSections.module.css';
import styles from './DoctorSection.module.css';

const doctorInitials = (fullName: string = '') => {
    const name = fullName.replace(/^(?:(?:PGS|GS|ThS|TS|BS|CKII|CKI)\.?\s*)+/i, '').trim();
    return name.split(/\s+/).filter(Boolean).slice(-2).map(word => word[0]).join('').toLocaleUpperCase('vi-VN');
};

const VISIBLE_DOCTORS = 6;

export function DoctorSection({ doctors }: { doctors: LandingDoctor[] }) {
    if (!doctors.length) return null;
    return <section id="doctors" className={shared.section} aria-labelledby="landing-doctors-title">
        <div className={shared.container}>
            <div className={shared.sectionHeader}><h2 id="landing-doctors-title">Bác sĩ</h2><Link to="/doctors">Xem tất cả bác sĩ</Link></div>
            <div className={styles.grid}>{doctors.slice(0, VISIBLE_DOCTORS).map(doc => <article key={doc.id} className={styles.doctor}>
                <span className={styles.avatar} aria-hidden="true">{doctorInitials(doc.fullName)}</span>
                <div className={styles.identity}>
                    <h3>{formatDoctorName(doc.academicTitle, doc.fullName)}</h3>
                    {doc.specialtyName && <p>{doc.specialtyName}</p>}
                    <p className={shared.muted}>{doc.experienceYears && doc.experienceYears > 0 ? `${doc.experienceYears} năm kinh nghiệm` : 'Chưa cập nhật kinh nghiệm'}</p>
                </div>
                <div className={styles.actions}><Link to={`/patient/book?doctorId=${doc.id}`}>Đặt khám</Link><Link to={`/doctors/${doc.id}`}>Hồ sơ</Link></div>
            </article>)}</div>
        </div>
    </section>;
}
