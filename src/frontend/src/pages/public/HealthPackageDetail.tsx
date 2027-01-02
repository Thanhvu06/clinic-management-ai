import { getApiErrorMessage } from '../../utils/apiError';
import React, { useState, useEffect } from 'react';
import { useParams, Link } from 'react-router-dom';
import axiosClient from '../../api/axiosClient';
import type { HealthPackageDto } from '../../types';
import { parseIncludedServices, formatVndCurrency } from '../../utils/formatters';
import { InlineError } from '../../components/common/InlineError';
import { LoadingState } from '../../components/common/LoadingState';
import { LinkButton } from '../../components/common/LinkButton';
import { packageImage } from './landing/landingImages';
import { PublicEmpty } from '../../components/public/PublicEmpty';
import { PublicPageHeader } from '../../components/public/PublicPageHeader';
import band from '../../components/public/PublicPageBand.module.css';
import shared from './PublicPages.module.css';
import styles from './HealthPackageDetail.module.css';

type HealthPackage = HealthPackageDto;

export const HealthPackageDetail: React.FC = () => {
    const { id } = useParams<{ id: string }>();
    const [pkg, setPkg] = useState<HealthPackage | null>(null);
    const [loading, setLoading] = useState(true);
    const [notFound, setNotFound] = useState(false);
    const [error, setError] = useState<string | null>(null);

    const [reloadKey, setReloadKey] = useState(0);

    useEffect(() => {
        const fetchPackage = async () => {
            if (!id) return;
            try {
                const res = await axiosClient.get<any, any>(`/health-packages/${id}`);
                setError(null);
                setNotFound(!(res.success && res.data));
                if (res.success && res.data) setPkg(res.data);
            } catch (err: any) {
                if (err?.status === 404) setNotFound(true);
                else setError(getApiErrorMessage(err, 'Không thể tải thông tin gói khám.'));
            } finally {
                setLoading(false);
            }
        };
        void fetchPackage();
    }, [id, reloadKey]);

    const retry = () => {
        setLoading(true);
        setError(null);
        setReloadKey(key => key + 1);
    };

    if (loading) {
        return <div className={shared.pageContainer}><LoadingState message="Đang tải gói khám..." /></div>;
    }

    if (error) {
        return <div className={shared.pageContainer}><InlineError message={error} onRetry={retry} /></div>;
    }

    if (notFound || !pkg) {
        return (
            <div className={shared.pageContainer}>
                <PublicEmpty title="Không tìm thấy gói khám" description="Gói khám có thể đã ngừng áp dụng." action={<Link to="/health-packages" className={shared.cardActionLink}>Quay lại danh sách gói khám</Link>} />
            </div>
        );
    }

    const services = (pkg.includedServices && pkg.includedServices.length > 0)
        ? pkg.includedServices
        : parseIncludedServices(pkg.includedServicesJson);
    const heroPhoto = packageImage(pkg.name) ?? '/images/landing/goi-tong-quat.webp';

    return (
        <div className={band.page}>
            <PublicPageHeader
                crumbs={[
                    { label: 'Trang chủ', path: '/' },
                    { label: 'Gói khám', path: '/health-packages' },
                    { label: pkg.name },
                ]}
                title={pkg.name}
                intro={pkg.description}
                imageSrc={heroPhoto}
                meta={
                    <div className={band.bannerMeta}>
                        <span>Mã gói {pkg.code}</span>
                        {pkg.targetAudience && <span>Dành cho: {pkg.targetAudience}</span>}
                    </div>
                }
            />

            <div className={band.bandTint}>
                <div className={band.container}>
                    <div className={styles.layout}>
                        <div className={styles.main}>
                            <img className={styles.photo} src={heroPhoto} alt={`Minh họa ${pkg.name}`} width={800} height={600} />

                            {services.length > 0 && (
                                <section className={styles.panel} aria-labelledby="package-services-title">
                                    <h2 id="package-services-title" className={styles.sectionTitle}>Dịch vụ trong gói ({services.length})</h2>
                                    <ol className={styles.services}>
                                        {services.map((service: string, idx: number) => <li key={idx}>{service}</li>)}
                                    </ol>
                                </section>
                            )}

                            <section className={styles.panel} aria-labelledby="package-prepare-title">
                                <h2 id="package-prepare-title" className={styles.sectionTitle}>Chuẩn bị trước khi khám</h2>
                                <ul className={styles.notes}>
                                    <li><strong>Nhịn ăn:</strong> Nếu gói có xét nghiệm đường huyết lúc đói, nhịn ăn ít nhất 8 giờ; có xét nghiệm mỡ máu, nhịn ăn 10–12 giờ trước khi lấy máu. Được uống nước lọc. Làm theo hướng dẫn cụ thể của phòng khám.</li>
                                    <li><strong>Thuốc đang dùng:</strong> mang theo đơn thuốc hoặc báo bác sĩ, lễ tân các thuốc bạn đang dùng.</li>
                                    <li><strong>Trang phục:</strong> mặc quần áo rộng để thuận tiện khám, đo điện tim và chụp X-quang.</li>
                                    <li><strong>Giấy tờ:</strong> mang căn cước công dân hoặc giấy tờ tùy thân có ảnh khi làm thủ tục.</li>
                                </ul>
                            </section>
                        </div>

                        <aside className={styles.aside} aria-labelledby="package-price-title">
                            <span id="package-price-title" className={styles.priceLabel}>Giá gói</span>
                            <div className={styles.price}>{formatVndCurrency(pkg.price)}</div>
                            <p className={styles.muted}>Sau khi đăng ký, lễ tân sẽ gọi xác nhận ngày khám.</p>
                            <LinkButton type="primary" size="large" block to={`/patient/health-packages/${pkg.id}/register`}>
                                Đăng ký gói khám
                            </LinkButton>
                            <Link to="/health-packages" className={styles.secondaryLink}>Xem các gói khám khác</Link>
                        </aside>
                    </div>
                </div>
            </div>
        </div>
    );
};
