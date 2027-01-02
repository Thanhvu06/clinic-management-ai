import { getApiErrorMessage } from '../../utils/apiError';
import React, { useState, useEffect } from 'react';
import axiosClient from '../../api/axiosClient';
import { PublicPageHeader } from '../../components/public/PublicPageHeader';
import { PublicToolbar } from '../../components/public/PublicToolbar';
import { PublicEmpty } from '../../components/public/PublicEmpty';
import { CardSkeletons, SpecialtyCard } from '../../components/public/PublicCards';
import { Reveal } from '../../components/public/motion/Reveal';
import cards from '../../components/public/PublicCards.module.css';
import band from '../../components/public/PublicPageBand.module.css';
import { InlineError } from '../../components/common/InlineError';

interface Specialty {
    id: number;
    specialtyCode: string;
    specialtyName: string;
    description: string;
    aiEnabled: boolean;
}

export const SpecialtiesList: React.FC = () => {
    const [specialties, setSpecialties] = useState<Specialty[]>([]);
    const [loading, setLoading] = useState(true);
    const [searchTerm, setSearchTerm] = useState('');
    const [error, setError] = useState<string | null>(null);
    const [reloadKey, setReloadKey] = useState(0);

    useEffect(() => {
        const fetchSpecialties = async () => {
            try {
                setLoading(true);
                setError(null);
                const res = await axiosClient.get<any, any>('/specialties');
                if (res.success) {
                    setSpecialties(res.data || []);
                } else {
                    setError('Không thể tải danh sách chuyên khoa.');
                }
            } catch (err: any) {
                setError(getApiErrorMessage(err, 'Có lỗi xảy ra khi tải dữ liệu.'));
            } finally {
                setLoading(false);
            }
        };

        fetchSpecialties();
    }, [reloadKey]);

    const filteredSpecialties = specialties.filter(s =>
        s.specialtyName.toLowerCase().includes(searchTerm.toLowerCase()) ||
        (s.description && s.description.toLowerCase().includes(searchTerm.toLowerCase()))
    );

    return (
        <div className={band.page}>
            <PublicPageHeader
                crumbs={[{ label: 'Trang chủ', path: '/' }, { label: 'Chuyên khoa' }]}
                title="Chuyên khoa"
                intro="Chọn khoa để xem bác sĩ, phí khám và giờ còn trống."
                imageSrc="/images/chuyen-khoa/noi-tong-quat.webp"
            />
            <div className={band.bandTint}>
                <div className={band.container}>
                    <PublicToolbar
                        search={{ label: 'Tìm chuyên khoa', placeholder: 'Tìm chuyên khoa theo tên hoặc mô tả', value: searchTerm, onChange: setSearchTerm }}
                        count={`Hiển thị ${filteredSpecialties.length} chuyên khoa`}
                    />
                    {error ? <InlineError message={error} onRetry={() => setReloadKey(key => key + 1)} />
                        : loading ? <CardSkeletons />
                            : filteredSpecialties.length > 0 ? (
                                <div className={cards.grid}>
                                    {filteredSpecialties.map((specialty, idx) => (
                                        <Reveal key={specialty.id} direction="up" staggerIndex={idx % 6}>
                                            <SpecialtyCard specialty={specialty} />
                                        </Reveal>
                                    ))}
                                </div>
                            )
                                : <PublicEmpty title="Không tìm thấy chuyên khoa phù hợp" description="Thử tìm với từ khóa khác." />}
                </div>
            </div>
        </div>
    );
};
