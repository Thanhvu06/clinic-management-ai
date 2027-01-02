import React, { useState, useEffect } from 'react';
import axiosClient from '../../api/axiosClient';
import type { ClinicLocationDto } from '../../types';
import styles from './PublicPages.module.css';
import band from '../../components/public/PublicPageBand.module.css';
import { LocationPhoto } from './landing/LocationPhoto';
import { InlineError } from '../../components/common/InlineError';
import { LinkButton } from '../../components/common/LinkButton';
import { getApiErrorMessage } from '../../utils/apiError';
import { PublicPageHeader } from '../../components/public/PublicPageHeader';
import { PublicToolbar } from '../../components/public/PublicToolbar';
import { PublicEmpty } from '../../components/public/PublicEmpty';
import { CardSkeletons } from '../../components/public/PublicCards';
import { UpcomingClosedDaysNote } from '../../components/common/UpcomingClosedDaysNote';

export const LocationsList: React.FC = () => {
    const [locations, setLocations] = useState<ClinicLocationDto[]>([]);
    const [loading, setLoading] = useState<boolean>(true);
    const [error, setError] = useState<string | null>(null);
    const [selectedCity, setSelectedCity] = useState<string>('all');

    const [reloadKey, setReloadKey] = useState(0);

    useEffect(() => {
        const fetchLocations = async () => {
            try {
                const res = await axiosClient.get<any, any>('/locations');
                if (res.success && res.data) {
                    setError(null);
                    setLocations(res.data);
                } else {
                    setError('Không thể tải danh sách cơ sở khám.');
                }
            } catch (err) {
                setError(getApiErrorMessage(err, 'Không thể tải danh sách cơ sở khám.'));
            } finally {
                setLoading(false);
            }
        };
        void fetchLocations();
    }, [reloadKey]);

    const uniqueCities = Array.from(new Set(locations.map(loc => loc.city))).filter(Boolean);
    const cities = [
        { id: 'all', name: 'Tất cả cơ sở' },
        ...uniqueCities.map(c => ({ id: c, name: c }))
    ];

    const filteredLocations = locations.filter(loc => {
        if (selectedCity === 'all') return true;
        return loc.city === selectedCity;
    });

    return (
        <div className={band.page}>
            <PublicPageHeader
                crumbs={[{ label: 'Trang chủ', path: '/' }, { label: 'Cơ sở khám' }]}
                title="Cơ sở khám"
                intro="Địa chỉ, giờ làm việc và đường đi tới phòng khám."
                imageSrc="/images/co-so/phong-cho.webp"
            />
            <div className={band.bandTint}>
                <div className={band.container}>
                    {uniqueCities.length > 1 && <PublicToolbar count={`Hiển thị ${filteredLocations.length} cơ sở`}>
                        <div className={styles.choices} role="group" aria-label="Lọc theo khu vực">
                            {cities.map(city => <button key={city.id} type="button" className={styles.choice} aria-pressed={selectedCity === city.id} onClick={() => setSelectedCity(city.id)}>{city.name}</button>)}
                        </div>
                    </PublicToolbar>}

                    {loading ? (
                        <CardSkeletons count={1} className={styles.locations} />
                    ) : error ? (
                        <InlineError message={error} onRetry={() => { setLoading(true); setError(null); setReloadKey(key => key + 1); }} />
                    ) : filteredLocations.length === 0 ? (
                        <PublicEmpty title="Chưa có cơ sở nào" description="Chưa có cơ sở nào trong khu vực đã chọn." />
                    ) : (
                        <div className={styles.locations}>
                            {filteredLocations.map(loc => (
                                <div key={loc.id} className={styles.location}>
                                    <LocationPhoto locationId={loc.id} className={styles.locationPhoto} />
                                    <div className={styles.locationBody}>
                                        <div>
                                            <span className={styles.locationCity}>{loc.city}</span>
                                            <h2>{loc.name}</h2>
                                        </div>
                                        <p>{loc.address}</p>
                                        {loc.openingHours && <p>Giờ làm việc: {loc.openingHours}</p>}
                                        <UpcomingClosedDaysNote days={loc.upcomingClosedDays ?? []} />
                                        {loc.phone && <p>Điện thoại: <a href={`tel:${loc.phone.replace(/\s+/g, '')}`}>{loc.phone}</a></p>}
                                        {loc.features && loc.features.length > 0 && <ul className={styles.features}>{loc.features.map(feature => <li key={feature}>{feature}</li>)}</ul>}
                                        <div className={styles.locationActions}>
                                            <LinkButton type="primary" size="large" to="/patient/book">Đặt lịch khám</LinkButton>
                                            <a href={`https://www.google.com/maps/search/?api=1&query=${encodeURIComponent(loc.name + ' ' + loc.address)}`}
                                                target="_blank" rel="noopener noreferrer" className={styles.cardActionLink}>Chỉ đường</a>
                                        </div>
                                    </div>
                                </div>
                            ))}
                        </div>
                    )}
                </div>
            </div>
        </div>
    );
};
