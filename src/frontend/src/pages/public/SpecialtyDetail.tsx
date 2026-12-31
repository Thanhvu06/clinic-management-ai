import { Link } from 'react-router-dom';
import { ChatConsultationLink } from '../../components/chat/ChatConsultationLink';
import { InlineError } from '../../components/common/InlineError';
import { specialtyImage } from './landing/specialtyImages';
import { specialtyContent } from './specialty/specialtyContent';
import { useSpecialtyDetail } from './specialty/useSpecialtyDetail';
import { SpecialtyDoctors } from './specialty/SpecialtyDoctors';
import { SpecialtyClinicalContent } from './specialty/SpecialtyClinicalContent';
import { SpecialtyPackages } from './specialty/SpecialtyPackages';
import { PublicLocations } from './specialty/PublicLocations';
import { SpecialtySlots } from './specialty/SpecialtySlots';
import { Breadcrumb } from '../../components/Breadcrumb';
import { PublicEmpty } from '../../components/public/PublicEmpty';
import styles from './SpecialtyDetail.module.css';

export const SpecialtyDetail = () => {
    const data = useSpecialtyDetail();
    const { specialty, loading, error, fetchSpecialtyData } = data;
    if (loading) return <div className={styles.pageContainer} role="status" aria-label="Đang tải chuyên khoa"><div className={styles.pageSkeleton} /></div>;
    if (error) return <div className={styles.pageContainer}><InlineError message={error} onRetry={() => void fetchSpecialtyData()} /></div>;
    if (!specialty) return <div className={styles.pageContainer}><PublicEmpty title="Không tìm thấy chuyên khoa" description="Chuyên khoa có thể đã đổi tên hoặc ngừng nhận lịch."
        action={<Link to="/specialties" className={styles.profileLink}>Quay lại danh sách chuyên khoa</Link>} /></div>;
    const content = specialtyContent[specialty.specialtyCode];
    const image = specialtyImage(specialty.specialtyName);
    const fee = specialty.consultationFee == null ? 'Chưa cập nhật' : `${new Intl.NumberFormat('vi-VN').format(specialty.consultationFee)} đ / lượt`;
    const actions = <>
        <Link to={`/patient/book?specialtyId=${specialty.id}`} className={styles.bookingLink}>Đặt lịch khám</Link>
        {specialty.aiEnabled && <ChatConsultationLink to="/patient/ai-consultation" className={styles.aiLink}>Hỏi trợ lý AI</ChatConsultationLink>}
    </>;
    return <div className={styles.pageContainer}>
        <div className={styles.crumbs}><Breadcrumb items={[{ label: 'Trang chủ', path: '/' }, { label: 'Chuyên khoa', path: '/specialties' }, { label: specialty.specialtyName }]} /></div>
        <header className={styles.detailHeader}>
            <div className={styles.headerCopy}>
            <h1 className={styles.pageTitle}>{specialty.specialtyName}</h1>
            <p className={styles.specialtyDescription}>{content?.intro || specialty.description}</p>
            <p className={styles.fee}>Phí khám: <strong>{fee}</strong></p>
            <div className={styles.headerActions}>{actions}</div>
            </div>
            <img className={styles.headerPhoto} src={image.src} alt={image.alt} width={800} height={600} />
        </header>
        <div className={styles.detailLayout}>
            <aside className={styles.sidebar}>
                <SpecialtySlots specialtyId={specialty.id} doctors={data.doctors} />
                <section className={styles.sidebarCard} aria-labelledby="visit-information-title">
                    <h2 id="visit-information-title" className={styles.sidebarTitle}>Thông tin khám</h2>
                    <dl className={styles.visitFacts}><div><dt>Phí khám</dt><dd>{fee}</dd></div><div><dt>Thời lượng 1 lượt</dt><dd>30 phút</dd></div></dl>
                    <PublicLocations />
                </section>
            </aside>
            <div className={styles.mainColumn}>
                {content && <SpecialtyClinicalContent content={content} />}
                <SpecialtyPackages key={specialty.id} name={specialty.specialtyName} />
            </div>
        </div>
        <div className={styles.doctorSection}><SpecialtyDoctors data={data} /></div>
        <p className={styles.disclaimer}>Thông tin chỉ mang tính tham khảo, không thay thế chẩn đoán của bác sĩ.</p>
    </div>;
};
