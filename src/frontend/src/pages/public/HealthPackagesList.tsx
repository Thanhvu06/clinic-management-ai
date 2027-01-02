import { getApiErrorMessage } from '../../utils/apiError';
import React, { useState, useEffect } from 'react';
import axiosClient from '../../api/axiosClient';
import { PublicPageHeader } from '../../components/public/PublicPageHeader';
import { PublicToolbar } from '../../components/public/PublicToolbar';
import { PublicEmpty } from '../../components/public/PublicEmpty';
import { CardSkeletons, PackageCard } from '../../components/public/PublicCards';
import { Reveal } from '../../components/public/motion/Reveal';
import cards from '../../components/public/PublicCards.module.css';
import band from '../../components/public/PublicPageBand.module.css';
import { InlineError } from '../../components/common/InlineError';

interface HealthPackage {
    id: number;
    code: string;
    name: string;
    targetAudience: string;
    description: string;
    price: number;
    includedServices?: string[];
    includedServicesJson?: string;
    isActive: boolean;
}

export const HealthPackagesList: React.FC = () => {
    const [packages, setPackages] = useState<HealthPackage[]>([]);
    const [loading, setLoading] = useState(true);
    const [searchTerm, setSearchTerm] = useState('');
    const [error, setError] = useState<string | null>(null);
    const [reloadKey, setReloadKey] = useState(0);

    useEffect(() => {
        const fetchPackages = async () => {
            try {
                setLoading(true);
                setError(null);
                const res = await axiosClient.get<any, any>('/health-packages');
                if (res.success) {
                    setPackages(res.data || []);
                } else {
                    setError('Không thể tải danh sách gói khám.');
                }
            } catch (err: any) {
                setError(getApiErrorMessage(err, 'Có lỗi xảy ra khi tải gói khám.'));
            } finally {
                setLoading(false);
            }
        };

        fetchPackages();
    }, [reloadKey]);

    const filteredPackages = packages.filter(p =>
        p.name.toLowerCase().includes(searchTerm.toLowerCase()) ||
        p.targetAudience.toLowerCase().includes(searchTerm.toLowerCase()) ||
        p.code.toLowerCase().includes(searchTerm.toLowerCase()) ||
        (p.description && p.description.toLowerCase().includes(searchTerm.toLowerCase()))
    );

    return (
        <div className={band.page}>
            <PublicPageHeader
                crumbs={[{ label: 'Trang chủ', path: '/' }, { label: 'Gói khám' }]}
                title="Gói khám sức khỏe"
                intro="So sánh dịch vụ và giá, rồi đăng ký ngày khám mong muốn."
                imageSrc="/images/landing/goi-tong-quat.webp"
            />
            <div className={band.bandTint}>
                <div className={band.container}>
                    <PublicToolbar
                        search={{ label: 'Tìm gói khám', placeholder: 'Tìm theo tên gói hoặc đối tượng', value: searchTerm, onChange: setSearchTerm }}
                        count={`Hiển thị ${filteredPackages.length} gói khám`}
                    />
                    {error ? <InlineError message={error} onRetry={() => setReloadKey(key => key + 1)} />
                        : loading ? <CardSkeletons />
                            : filteredPackages.length > 0 ? (
                                <div className={cards.grid}>
                                    {filteredPackages.map((pkg, idx) => (
                                        <Reveal key={pkg.id} direction="up" staggerIndex={idx % 6}>
                                            <PackageCard pkg={pkg} />
                                        </Reveal>
                                    ))}
                                </div>
                            )
                                : <PublicEmpty title="Không tìm thấy gói khám phù hợp" description="Thử tìm với từ khóa khác." />}
                </div>
            </div>
        </div>
    );
};
