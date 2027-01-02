import { useEffect, useState } from 'react';
import axiosClient from '../../api/axiosClient';
import type { BookingSpecialty } from '../../components/booking/useBookingForm';
import { InlineError } from '../../components/common/InlineError';
import type { ApiResponse } from '../../types';
import styles from './AssistantPage.module.css';

interface Props {
    disabled?: boolean;
    onSelect: (specialty: BookingSpecialty) => void;
}

export function SpecialtyPills({ disabled, onSelect }: Props) {
    const [items, setItems] = useState<BookingSpecialty[] | null>(null);
    const [failed, setFailed] = useState(false);
    const [attempt, setAttempt] = useState(0);

    useEffect(() => {
        let active = true;
        const load = async () => {
            try {
                const res = await axiosClient.get<unknown, ApiResponse<BookingSpecialty[]>>('/specialties');
                if (!res?.success || !Array.isArray(res.data)) throw new Error();
                if (active) {
                    setItems(res.data);
                    setFailed(false);
                }
            } catch {
                if (active) setFailed(true);
            }
        };
        void load();
        return () => { active = false; };
    }, [attempt]);

    if (failed) {
        return (
            <section className={styles.specialtiesSection} aria-label="Chuyên khoa khám">
                <InlineError
                    title="Không tải được danh sách chuyên khoa"
                    message="Kiểm tra kết nối rồi thử lại."
                    onRetry={() => setAttempt(value => value + 1)}
                />
            </section>
        );
    }

    if (!items) {
        return (
            <section className={styles.specialtiesSection} aria-label="Chuyên khoa khám">
                <p className={styles.specialtiesStatus} role="status">Đang tải chuyên khoa...</p>
            </section>
        );
    }

    if (items.length === 0) return null;

    return (
        <section className={styles.specialtiesSection} aria-labelledby="assistant-specialties-heading">
            <h2 id="assistant-specialties-heading" className={styles.specialtiesHeading}>Chọn nhanh chuyên khoa</h2>
            <ul className={styles.specialtyPills}>
                {items.map(specialty => (
                    <li key={specialty.id} className={styles.specialtyPillItem}>
                        <button
                            type="button"
                            className={styles.specialtyPill}
                            disabled={disabled}
                            onClick={() => onSelect(specialty)}
                        >
                            {specialty.specialtyName}
                        </button>
                    </li>
                ))}
            </ul>
        </section>
    );
}
