import { getApiErrorMessage } from '../../utils/apiError';
import React, { useState, useEffect, useMemo } from 'react';
import { Select } from 'antd';
import axiosClient from '../../api/axiosClient';
import { PublicPageHeader } from '../../components/public/PublicPageHeader';
import { PublicToolbar } from '../../components/public/PublicToolbar';
import { PublicEmpty } from '../../components/public/PublicEmpty';
import { CardSkeletons, DoctorCard } from '../../components/public/PublicCards';
import { Reveal } from '../../components/public/motion/Reveal';
import cards from '../../components/public/PublicCards.module.css';
import band from '../../components/public/PublicPageBand.module.css';
import { InlineError } from '../../components/common/InlineError';

interface Doctor {
    id: number;
    fullName: string;
    academicTitle?: string;
    experienceYears: number;
    specialtyId?: number;
    specialtyName?: string;
    description?: string;
    specialties?: Specialty[];
}

interface Specialty {
    id: number;
    specialtyName: string;
}

const doctorSpecialties = (doctor: Doctor): Specialty[] => doctor.specialties ??
    (doctor.specialtyId && doctor.specialtyName ? [{ id: doctor.specialtyId, specialtyName: doctor.specialtyName }] : []);

export const DoctorsList: React.FC = () => {
    const [doctors, setDoctors] = useState<Doctor[]>([]);
    const [specialties, setSpecialties] = useState<Specialty[]>([]);
    const [loading, setLoading] = useState(true);
    const [searchTerm, setSearchTerm] = useState('');
    const [selectedSpecialty, setSelectedSpecialty] = useState<string>('all');
    const [sortBy, setSortBy] = useState<'name' | 'exp'>('exp');
    const [error, setError] = useState<string | null>(null);
    const [reloadKey, setReloadKey] = useState(0);

    useEffect(() => {
        const fetchData = async () => {
            try {
                setLoading(true);
                setError(null);
                const [docRes, specRes] = await Promise.all([
                    axiosClient.get<any, any>('/doctors'),
                    axiosClient.get<any, any>('/specialties')
                ]);

                if (docRes.success) {
                    setDoctors(docRes.data || []);
                } else {
                    setError('Không thể tải danh sách bác sĩ.');
                }

                if (specRes.success) {
                    setSpecialties(specRes.data || []);
                } else {
                    setError('Không thể tải danh sách chuyên khoa.');
                }
            } catch (err: any) {
                setError(getApiErrorMessage(err, 'Có lỗi xảy ra khi tải dữ liệu.'));
            } finally {
                setLoading(false);
            }
        };

        fetchData();
    }, [reloadKey]);

    const filteredDoctors = useMemo(() => {
        return doctors
            .filter(d => {
                const matchesSearch =
                    d.fullName.toLowerCase().includes(searchTerm.toLowerCase()) ||
                    (d.academicTitle && d.academicTitle.toLowerCase().includes(searchTerm.toLowerCase())) ||
                    doctorSpecialties(d).some(s => s.specialtyName.toLowerCase().includes(searchTerm.toLowerCase()));

                const matchesSpecialty =
                    selectedSpecialty === 'all' ||
                    d.specialtyId?.toString() === selectedSpecialty ||
                    d.specialtyName === selectedSpecialty ||
                    doctorSpecialties(d).some(s => s.id.toString() === selectedSpecialty);

                return matchesSearch && matchesSpecialty;
            })
            .sort((a, b) => {
                if (sortBy === 'exp') {
                    return (b.experienceYears || 0) - (a.experienceYears || 0);
                }
                return a.fullName.localeCompare(b.fullName, 'vi');
            });
    }, [doctors, searchTerm, selectedSpecialty, sortBy]);

    return (
        <div className={band.page}>
            <PublicPageHeader
                crumbs={[{ label: 'Trang chủ', path: '/' }, { label: 'Bác sĩ' }]}
                title="Đội ngũ bác sĩ"
                intro="Lọc theo chuyên khoa, xem hồ sơ và đặt lịch với bác sĩ bạn chọn."
                imageSrc="/images/quy-trinh/kham-benh.webp"
            />
            <div className={band.bandTint}>
                <div className={band.container}>
                    <PublicToolbar
                        search={{ label: 'Tìm bác sĩ', placeholder: 'Tìm bác sĩ theo tên hoặc học hàm...', value: searchTerm, onChange: setSearchTerm }}
                        count={`Hiển thị ${filteredDoctors.length} bác sĩ`}
                    >
                        <Select size="large" value={selectedSpecialty} onChange={setSelectedSpecialty} aria-label="Lọc theo chuyên khoa"
                            options={[{ value: 'all', label: 'Tất cả chuyên khoa' }, ...specialties.map(s => ({ value: s.id.toString(), label: s.specialtyName }))]} />
                        <Select size="large" value={sortBy} onChange={setSortBy} aria-label="Sắp xếp bác sĩ"
                            options={[{ value: 'exp', label: 'Kinh nghiệm nhiều nhất' }, { value: 'name', label: 'Tên A-Z' }]} />
                    </PublicToolbar>
                    {error ? <InlineError message={error} onRetry={() => setReloadKey(key => key + 1)} />
                        : loading ? <CardSkeletons count={6} className={cards.doctorsGrid} />
                            : filteredDoctors.length > 0 ? (
                                <div className={cards.doctorsGrid}>
                                    {filteredDoctors.map((doctor, idx) => (
                                        <Reveal key={doctor.id} direction="up" staggerIndex={idx % 6}>
                                            <DoctorCard doctor={doctor} bookingSpecialtyId={selectedSpecialty !== 'all' ? selectedSpecialty : doctor.specialtyId} />
                                        </Reveal>
                                    ))}
                                </div>
                            )
                                : <PublicEmpty title="Không tìm thấy bác sĩ phù hợp" description="Thử tìm với tên khác hoặc chọn chuyên khoa khác." />}
                </div>
            </div>
        </div>
    );
};
