import { useEffect, useState } from 'react';
import { ArrowRight, Clock } from 'lucide-react';
import axiosClient from '../../api/axiosClient';
import { useOptionalChatContext } from '../../contexts/ChatContext';
import { slotTimestamp, vietnamDate } from '../../pages/public/landing/slotHelpers';
import type { ApiResponse } from '../../types';
import type { AiSpecialtySuggestion } from '../../types/ai';
import { formatDoctorName } from '../../utils/doctorNameHelper';
import { formatDateOnly } from '../../utils/formatters';
import { loadBookingWindow, type BookingSlot } from '../booking/bookingAvailability';
import { presentableReason } from './replyText';
import chatStyles from '../MedicalChatWidget.module.css';
import styles from './SpecialtyQuickSlots.module.css';

interface SpecialtyDoctor {
    id: number;
    fullName: string;
    academicTitle?: string;
}

interface DoctorQuickSlots {
    doctor: SpecialtyDoctor;
    slots: BookingSlot[];
}

const MAX_DOCTORS = 2;
const MAX_SLOTS_PER_DOCTOR = 3;
const MAX_FETCH_DOCTORS = 8;

interface Props {
    suggestion: AiSpecialtySuggestion;
    enabled: boolean;
    disabled: boolean;
    onInspectSpecialty: () => void;
}

export function SpecialtyQuickSlots({ suggestion, enabled, disabled, onInspectSpecialty }: Props) {
    const chat = useOptionalChatContext();
    const [result, setResult] = useState<{ specialtyId: number; doctors: DoctorQuickSlots[] } | null>(null);

    useEffect(() => {
        if (!enabled || !suggestion.specialtyId) return;
        let active = true;
        const load = async () => {
            try {
                const res = await axiosClient.get<unknown, ApiResponse<SpecialtyDoctor[] | { items?: SpecialtyDoctor[] }>>(
                    `/specialties/${suggestion.specialtyId}/doctors`,
                    { params: { pageSize: 50 } }
                );
                if (!res?.success || !res.data) return;
                const list = (Array.isArray(res.data) ? res.data : res.data.items ?? []).slice(0, MAX_FETCH_DOCTORS);
                if (list.length === 0) {
                    if (active) setResult({ specialtyId: suggestion.specialtyId, doctors: [] });
                    return;
                }
                const allSlots = await loadBookingWindow(list.map(item => item.id), suggestion.specialtyId, vietnamDate(), 0);
                const nowMs = Date.now();
                const byDoctor = new Map<number, BookingSlot[]>();
                for (const slot of allSlots) {
                    if (slotTimestamp(slot) <= nowMs) continue;
                    const existing = byDoctor.get(slot.doctorId) ?? [];
                    if (existing.length < MAX_SLOTS_PER_DOCTOR) {
                        existing.push(slot);
                        byDoctor.set(slot.doctorId, existing);
                    }
                }
                const doctorMap = new Map(list.map(doc => [doc.id, doc]));
                const ranked: DoctorQuickSlots[] = [...byDoctor.entries()]
                    .map(([doctorId, slots]) => {
                        const doctor = doctorMap.get(doctorId);
                        return doctor && slots.length > 0 ? { doctor, slots } : null;
                    })
                    .filter((item): item is DoctorQuickSlots => item !== null)
                    .sort((a, b) => slotTimestamp(a.slots[0]) - slotTimestamp(b.slots[0]))
                    .slice(0, MAX_DOCTORS);
                if (active) setResult({ specialtyId: suggestion.specialtyId, doctors: ranked });
            } catch {
                // Keep the existing specialty card intact when doctor/slot loading fails.
            }
        };
        void load();
        return () => { active = false; };
    }, [enabled, suggestion.specialtyId]);

    const doctors = enabled && result?.specialtyId === suggestion.specialtyId ? result.doctors : [];

    return (
        <div className={styles.wrap}>
            <button
                type="button"
                className={chatStyles.specialtyChoice}
                aria-label={`Xem lịch khám khoa ${suggestion.specialtyName}`}
                disabled={disabled}
                onClick={onInspectSpecialty}
            >
                <span>
                    <strong>{suggestion.specialtyName}</strong>
                    <small>{presentableReason(suggestion.reason)}</small>
                </span>
                <ArrowRight size={18} aria-hidden="true" />
            </button>

            {doctors.length > 0 && (
                <div className={styles.doctors} aria-label={`Bác sĩ có giờ trống sớm nhất khoa ${suggestion.specialtyName}`}>
                    {doctors.map(({ doctor, slots }) => {
                        const doctorLabel = formatDoctorName(doctor.academicTitle, doctor.fullName);
                        return (
                            <div key={doctor.id} className={styles.doctorRow} role="group" aria-label={doctorLabel}>
                                <div className={styles.doctorName}>{doctorLabel}</div>
                                <div className={styles.slotList}>
                                    {slots.map(slot => {
                                        const timeText = slot.startTime.slice(0, 5);
                                        const dateText = formatDateOnly(slot.slotDate).slice(0, 5);
                                        return (
                                            <button
                                                key={slot.slotId}
                                                type="button"
                                                className={styles.slotBtn}
                                                disabled={disabled}
                                                aria-label={`${timeText} · ${dateText} — Đặt lịch với ${doctorLabel}`}
                                                onClick={() => chat?.openBookingForm({
                                                    specialtyId: suggestion.specialtyId,
                                                    specialtyName: suggestion.specialtyName,
                                                    doctorId: doctor.id,
                                                    doctorName: doctorLabel,
                                                    slotDate: slot.slotDate,
                                                    slotId: slot.slotId,
                                                })}
                                            >
                                                <Clock size={14} aria-hidden="true" />
                                                <span>{timeText} · {dateText}</span>
                                            </button>
                                        );
                                    })}
                                </div>
                            </div>
                        );
                    })}
                </div>
            )}
        </div>
    );
}
