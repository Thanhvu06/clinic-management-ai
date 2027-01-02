import { useEffect, useState } from 'react';
import { Pagination, Select } from 'antd';
import { medicineApi } from '../../api/medicineApi';
import type { MedicinePage, PublicMedicineCategoryDto, PublicMedicineDto } from '../../types';
import { MedicineCard } from '../../components/medicines/MedicineCard';
import { InlineError, LoadingState } from '../../components/common';
import { PublicPageHeader } from '../../components/public/PublicPageHeader';
import { PublicToolbar } from '../../components/public/PublicToolbar';
import { PublicEmpty } from '../../components/public/PublicEmpty';
import band from '../../components/public/PublicPageBand.module.css';
import styles from './MedicinePrices.module.css';

export function MedicinePrices() {
    const [search, setSearch] = useState('');
    const [debouncedSearch, setDebouncedSearch] = useState('');
    const [categoryId, setCategoryId] = useState<number>();
    const [type, setType] = useState<'all' | 'rx' | 'otc'>('all');
    const [page, setPage] = useState(1);
    const [retry, setRetry] = useState(0);
    const [categories, setCategories] = useState<PublicMedicineCategoryDto[]>([]);
    const [categoriesError, setCategoriesError] = useState('');
    const [result, setResult] = useState<{ key: string; data?: MedicinePage<PublicMedicineDto>; error?: string }>({ key: '' });
    const requestKey = JSON.stringify({ search: debouncedSearch, categoryId, type, page, retry });
    const loading = result.key !== requestKey;

    useEffect(() => {
        const timer = setTimeout(() => { setDebouncedSearch(search.trim()); setPage(1); }, 300);
        return () => clearTimeout(timer);
    }, [search]);

    useEffect(() => {
        let active = true;
        medicineApi.getPublicCategories().then(response => {
            if (!active) return;
            if (response.success && response.data) {
                setCategories(response.data);
                setCategoriesError('');
            } else setCategoriesError('Chưa thể tải danh mục thuốc. Bạn vui lòng thử lại.');
        }).catch(() => { if (active) setCategoriesError('Chưa thể tải danh mục thuốc. Bạn vui lòng thử lại.'); });
        return () => { active = false; };
    }, [retry]);

    useEffect(() => {
        let active = true;
        medicineApi.getPublicMedicines({
            search: debouncedSearch || undefined, categoryId,
            type: type === 'all' ? undefined : type, page, pageSize: 12,
        }).then(response => {
            if (!active) return;
            setResult(response.success && response.data ? { key: requestKey, data: response.data }
                : { key: requestKey, error: 'Chưa thể tải bảng giá thuốc. Bạn vui lòng thử lại.' });
        }).catch(() => {
            if (active) setResult({ key: requestKey, error: 'Chưa thể tải bảng giá thuốc. Bạn vui lòng thử lại.' });
        });
        return () => { active = false; };
    }, [debouncedSearch, categoryId, type, page, retry, requestKey]);

    const retryLoad = () => setRetry(value => value + 1);

    return (
        <section className={band.page} aria-labelledby="medicine-prices-title">
            <PublicPageHeader
                crumbs={[{ label: 'Trang chủ', path: '/' }, { label: 'Bảng giá thuốc' }]}
                titleId="medicine-prices-title"
                title="Tra cứu giá thuốc"
                intro="Tìm thuốc và tham khảo giá trước khi đến quầy dược."
                imageSrc="/images/quy-trinh/don-thuoc.webp"
            />
            <div className={band.bandTint}>
                <div className={band.container}>
                    <PublicToolbar
                        search={{ label: 'Tìm theo tên hoặc hoạt chất', placeholder: 'Tìm theo tên hoặc hoạt chất', value: search, onChange: setSearch }}
                        count={result.data && !loading ? `Hiển thị ${result.data.totalItems} thuốc` : undefined}
                    >
                        <Select size="large" aria-label="Danh mục thuốc" placeholder="Tất cả danh mục" allowClear
                            value={categoryId}
                            options={categories.map(category => ({ value: category.id, label: category.name }))}
                            onChange={value => { setCategoryId(value); setPage(1); }} />
                        <Select size="large" aria-label="Loại thuốc" value={type}
                            options={[{ value: 'all', label: 'Tất cả' }, { value: 'rx', label: 'Thuốc kê đơn' }, { value: 'otc', label: 'Không kê đơn' }]}
                            onChange={value => { setType(value); setPage(1); }} />
                    </PublicToolbar>
                    {categoriesError && <InlineError message={categoriesError} onRetry={retryLoad} />}
                    {loading ? <LoadingState message="Đang tải bảng giá thuốc..." /> : result.error ? (
                        <InlineError message={result.error} onRetry={retryLoad} />
                    ) : !result.data?.items.length ? (
                        <PublicEmpty title="Chưa tìm thấy thuốc phù hợp" description="Bạn thử đổi từ khóa hoặc bộ lọc nhé." />
                    ) : (
                        <>
                            <div className={styles.medicineGrid}>
                                {result.data.items.map(medicine => (
                                    <MedicineCard key={medicine.id} medicine={medicine} publicView to={`/medicines/${medicine.id}`} />
                                ))}
                            </div>
                            <div className={styles.pagination}>
                                <Pagination current={page} pageSize={12} total={result.data.totalItems}
                                    showSizeChanger={false} onChange={setPage} />
                            </div>
                        </>
                    )}
                </div>
            </div>
        </section>
    );
}
