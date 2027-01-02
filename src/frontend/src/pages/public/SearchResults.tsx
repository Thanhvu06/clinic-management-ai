import { ChatConsultationLink } from '../../components/chat/ChatConsultationLink';
import React, { useState, useEffect, useMemo, type ReactNode } from 'react';
import { useSearchParams, Link } from 'react-router-dom';
import axiosClient from '../../api/axiosClient';
import styles from './PublicPages.module.css';
import band from '../../components/public/PublicPageBand.module.css';
import { InlineError } from '../../components/common';
import { PublicPageHeader } from '../../components/public/PublicPageHeader';
import { PublicToolbar } from '../../components/public/PublicToolbar';
import { PublicEmpty } from '../../components/public/PublicEmpty';
import { CardSkeletons, DoctorCard, PackageCard, SpecialtyCard, type DoctorCardData, type PackageCardData, type SpecialtyCardData } from '../../components/public/PublicCards';
import cards from '../../components/public/PublicCards.module.css';

type SearchTab = 'all' | 'specialties' | 'doctors' | 'packages';
const FEW_RESULTS = 4;

export const SearchResults: React.FC = () => {
    const [searchParams, setSearchParams] = useSearchParams();
    const query = searchParams.get('q') || '';
    const [inputValue, setInputValue] = useState(query);
    const [activeTab, setActiveTab] = useState<SearchTab>('all');

    const [specialties, setSpecialties] = useState<SpecialtyCardData[]>([]);
    const [doctors, setDoctors] = useState<DoctorCardData[]>([]);
    const [packages, setPackages] = useState<PackageCardData[]>([]);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState<string | null>(null);
    const [reload, setReload] = useState(0);

    useEffect(() => {
        setInputValue(query);
    }, [query]);

    useEffect(() => {
        let active = true;
        const fetchAllData = async () => {
            try {
                setLoading(true);
                setError(null);
                const [specRes, docRes, pkgRes] = await Promise.all([
                    axiosClient.get<any, any>('/specialties'),
                    axiosClient.get<any, any>('/doctors'),
                    axiosClient.get<any, any>('/health-packages')
                ]);

                if (!active) return;
                if ([specRes, docRes, pkgRes].some(res => !res.success || !res.data)) throw new Error('Search index load failed');
                if (specRes.success) setSpecialties(specRes.data || []);
                if (docRes.success) setDoctors(docRes.data || []);
                if (pkgRes.success) setPackages(pkgRes.data || []);
            } catch (err) {
                if (!active) return;
                console.error("Failed to load search index data", err);
                setError('Không thể tải dữ liệu tìm kiếm. Vui lòng thử lại.');
            } finally {
                if (active) setLoading(false);
            }
        };

        fetchAllData();
        return () => { active = false; };
    }, [reload]);

    const normalizedQuery = query.toLowerCase().trim();

    const matchedSpecialties = useMemo(() => {
        if (!normalizedQuery) return specialties;
        return specialties.filter(s =>
            (s.specialtyName || s.name)?.toLowerCase().includes(normalizedQuery) ||
            s.description?.toLowerCase().includes(normalizedQuery)
        );
    }, [specialties, normalizedQuery]);

    const matchedDoctors = useMemo(() => {
        if (!normalizedQuery) return doctors;
        return doctors.filter(d =>
            d.fullName?.toLowerCase().includes(normalizedQuery) ||
            d.academicTitle?.toLowerCase().includes(normalizedQuery) ||
            d.specialtyName?.toLowerCase().includes(normalizedQuery)
        );
    }, [doctors, normalizedQuery]);

    const matchedPackages = useMemo(() => {
        if (!normalizedQuery) return packages;
        return packages.filter(p =>
            p.name?.toLowerCase().includes(normalizedQuery) ||
            p.code?.toLowerCase().includes(normalizedQuery) ||
            p.targetAudience?.toLowerCase().includes(normalizedQuery) ||
            p.description?.toLowerCase().includes(normalizedQuery)
        );
    }, [packages, normalizedQuery]);

    const totalMatches = matchedSpecialties.length + matchedDoctors.length + matchedPackages.length;
    const activeCount = { all: totalMatches, specialties: matchedSpecialties.length, doctors: matchedDoctors.length, packages: matchedPackages.length }[activeTab];

    const few = !loading && !error && totalMatches < FEW_RESULTS;
    const otherSpecialties = few ? specialties.filter(item => !matchedSpecialties.includes(item)) : [];
    const layout = (count: number) => count < 3 ? cards.wide : cards.grid;
    const section = (id: SearchTab, title: string, count: number, allPath: string, allLabel: string, children: ReactNode) =>
        (activeTab === 'all' || activeTab === id) && count > 0 && <section>
            <div className={styles.sectionHeader}><h2>{title} ({count})</h2><Link to={allPath}>{allLabel}</Link></div>
            <div className={layout(count)}>{children}</div>
        </section>;

    return (
        <div className={band.page}>
            <PublicPageHeader
                crumbs={[{ label: 'Trang chủ', path: '/' }, { label: 'Tìm kiếm' }]}
                title={query ? `Kết quả tìm kiếm cho "${query}"` : 'Tìm kiếm'}
                intro="Tìm nhanh chuyên khoa, bác sĩ hoặc gói khám phù hợp với nhu cầu của bạn."
                imageSrc="/images/co-so/quay-tiep-nhan.webp"
            />
            <div className={band.bandTint}>
                <div className={band.container}>
                    <PublicToolbar search={{ label: 'Từ khóa tìm kiếm', placeholder: 'Tên bác sĩ, chuyên khoa hoặc gói khám', value: inputValue, onChange: setInputValue, onSubmit: () => setSearchParams({ q: inputValue.trim() }) }} />
                    <div className={`${styles.choices} ${styles.searchChoices}`} role="group" aria-label="Lọc kết quả">
                        {([['all', 'Tất cả', totalMatches], ['specialties', 'Chuyên khoa', matchedSpecialties.length], ['doctors', 'Bác sĩ', matchedDoctors.length], ['packages', 'Gói khám', matchedPackages.length]] as const)
                            .map(([id, label, count]) => <button key={id} type="button" className={styles.choice} aria-pressed={activeTab === id} onClick={() => setActiveTab(id)}>{label} ({count})</button>)}
                    </div>

                    {loading ? <CardSkeletons /> : error ? <InlineError message={error} onRetry={() => setReload(value => value + 1)} /> : <div className={styles.results}>
                        {activeCount === 0 && <PublicEmpty title="Không tìm thấy kết quả phù hợp" description="Thử từ khóa ngắn hơn hoặc tên chuyên khoa, ví dụ Nội khoa, Tim mạch." />}
                        {section('specialties', 'Chuyên khoa', matchedSpecialties.length, '/specialties', 'Tất cả chuyên khoa',
                            matchedSpecialties.map(item => <SpecialtyCard key={item.id} specialty={item} heading="h3" />))}
                        {section('doctors', 'Bác sĩ', matchedDoctors.length, '/doctors', 'Tất cả bác sĩ',
                            matchedDoctors.map(item => <DoctorCard key={item.id} doctor={item} heading="h3" />))}
                        {section('packages', 'Gói khám', matchedPackages.length, '/health-packages', 'Tất cả gói khám',
                            matchedPackages.map(item => <PackageCard key={item.id} pkg={item} heading="h3" />))}
                        {few && <section className={styles.related} aria-labelledby="search-related-title">
                            <h2 id="search-related-title">Chưa thấy điều bạn cần?</h2>
                            <p><ChatConsultationLink to="/patient/ai-consultation">Hỏi trợ lý AI nên khám chuyên khoa nào</ChatConsultationLink> hoặc chọn một khoa bên dưới.</p>
                            {otherSpecialties.length > 0 && <nav aria-label="Chuyên khoa khác">
                                {otherSpecialties.map(item => <Link key={item.id} to={`/specialties/${item.id}`}>{item.specialtyName || item.name}</Link>)}
                            </nav>}
                        </section>}
                    </div>}
                </div>
            </div>
        </div>
    );
};
