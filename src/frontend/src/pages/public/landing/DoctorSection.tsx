import { ArrowRight } from 'lucide-react';
import { Link } from 'react-router-dom';
import { Reveal } from '../../../components/public/motion/Reveal';
import { formatDoctorName } from '../../../utils/doctorNameHelper';
import { matchesKeyword } from './matchesKeyword';
import type { LandingDoctor } from './landingTypes';
import shared from './LandingSections.module.css';
import styles from './DoctorSection.module.css';

const doctorInitials = (fullName: string = '') => {
    const name = fullName.replace(/^(?:(?:PGS|GS|ThS|TS|BS|CKII|CKI)\.?\s*)+/i, '').trim();
    return name.split(/\s+/).filter(Boolean).slice(-2).map(word => word[0]).join('').toLocaleUpperCase('vi-VN');
};

function specialtyToneClass(specialtyName?: string): string {
    if (!specialtyName) return styles.toneBlue;
    if (matchesKeyword(specialtyName, ['nhi'])) return styles.toneAmber;
    if (matchesKeyword(specialtyName, ['sản', 'phụ khoa', 'tim mạch'])) return styles.toneRose;
    if (matchesKeyword(specialtyName, ['da liễu', 'thần kinh'])) return styles.tonePurple;
    if (matchesKeyword(specialtyName, ['tai', 'mũi', 'họng', 'mắt', 'nhãn'])) return styles.toneTeal;
    if (matchesKeyword(specialtyName, ['xương', 'khớp', 'tiêu hóa', 'nội tiết'])) return styles.toneGreen;
    return styles.toneBlue;
}

const VISIBLE_DOCTORS = 6;

export function DoctorSection({ doctors }: { doctors: LandingDoctor[] }) {
    if (!doctors.length) return null;

    return (
        <section id="doctors" className={`${shared.section} ${shared.bandTint}`} aria-labelledby="landing-doctors-title">
            <div className={shared.container}>
                <Reveal direction="down">
                    <div className={shared.sectionHeader}>
                        <h2 id="landing-doctors-title">Bác sĩ</h2>
                        <Link to="/doctors" className={shared.arrowLink}>
                            <span>Xem tất cả bác sĩ</span>
                            <ArrowRight size={16} className={shared.arrowIcon} aria-hidden="true" />
                        </Link>
                    </div>
                </Reveal>
                <div className={styles.grid}>
                    {doctors.slice(0, VISIBLE_DOCTORS).map((doc, idx) => (
                        <Reveal key={doc.id} direction="up" staggerIndex={idx}>
                            <article className={styles.doctor}>
                                <div className={styles.topRow}>
                                    <span className={`${styles.avatar} ${specialtyToneClass(doc.specialtyName)}`} aria-hidden="true">
                                        {doctorInitials(doc.fullName)}
                                    </span>
                                    <div className={styles.identity}>
                                        <h3>{formatDoctorName(doc.academicTitle, doc.fullName)}</h3>
                                        {doc.specialtyName && <p className={styles.specialty}>{doc.specialtyName}</p>}
                                        <p className={styles.experience}>
                                            {doc.experienceYears && doc.experienceYears > 0
                                                ? `${doc.experienceYears} năm kinh nghiệm`
                                                : 'Chưa cập nhật kinh nghiệm'}
                                        </p>
                                    </div>
                                </div>
                                <div className={styles.actions}>
                                    <Link to={`/patient/book?doctorId=${doc.id}`}>Đặt khám</Link>
                                    <Link to={`/doctors/${doc.id}`}>Hồ sơ</Link>
                                </div>
                            </article>
                        </Reveal>
                    ))}
                </div>
            </div>
        </section>
    );
}
