import { useEffect, useState } from 'react';
import { Clock3, MapPin, Phone } from 'lucide-react';
import { getPublicLocations } from '../../api/publicLocationsApi';
import { InlineError } from '../../components/common/InlineError';
import { UpcomingClosedDaysNote } from '../../components/common/UpcomingClosedDaysNote';
import type { ClinicLocationDto } from '../../types';
import styles from './AssistantPage.module.css';

export function ClinicContact() {
    const [locations, setLocations] = useState<ClinicLocationDto[] | null>(null);
    const [failed, setFailed] = useState(false);
    const [attempt, setAttempt] = useState(0);
    useEffect(() => {
        let active = true;
        const load = async () => {
            try {
                const response = await getPublicLocations();
                if (!response.success) throw new Error();
                if (active) { setLocations(response.data ?? []); setFailed(false); }
            } catch { if (active) setFailed(true); }
        };
        void load();
        return () => { active = false; };
    }, [attempt]);
    if (failed) return <InlineError title="Không tải được thông tin liên hệ" message="Kiểm tra kết nối rồi thử lại." onRetry={() => setAttempt(value => value + 1)} />;
    if (!locations) return <p className={styles.contact} role="status">Đang tải giờ làm việc...</p>;
    return <section className={styles.contact} aria-label="Giờ làm việc và liên hệ">{locations.map(location => <div key={location.id}>
        <h2>{location.name}</h2>
        {location.openingHours && <p><Clock3 size={16} aria-hidden="true" /><span>{location.openingHours}</span></p>}
        <UpcomingClosedDaysNote days={location.upcomingClosedDays ?? []} />
        {location.phone && <p><Phone size={16} aria-hidden="true" /><a href={`tel:${location.phone.replace(/\s+/g, '')}`}>{location.phone}</a></p>}
        {location.address && <p><MapPin size={16} aria-hidden="true" /><span>{location.address}</span></p>}
    </div>)}</section>;
}
