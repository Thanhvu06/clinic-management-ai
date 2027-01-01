import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react';
import axiosClient from '../../api/axiosClient';
import { closedDaysApi } from '../../api/closedDaysApi';
import { useChatContext } from '../../contexts/ChatContext';
import { isValidBookingReason, normalizeBookingReason } from '../../hooks/useAiBookingFlow';
import { vietnamDate } from '../../pages/public/landing/slotHelpers';
import type { ApiResponse } from '../../types';
import type { AiBookingDraft } from '../../types/ai';
import { formatDoctorName } from '../../utils/doctorNameHelper';
import { formatDateOnly } from '../../utils/formatters';
import { availableDays, loadBookingWindow, windowIndexFor, type BookingSlot } from './bookingAvailability';
import { doctorIn, namesDoctor, sameName, specialtyIn } from './bookingMention';
import { dayPartLabel, dayPartOf, hasBookingPrefill, type BookingDayPart, type BookingFormRequest } from './bookingRequest';
import { useBookingSubmission, type AppointmentResponsePayload } from './useBookingSubmission';

export interface BookingSpecialty {
    id: number;
    specialtyName: string;
    description?: string;
    consultationFee?: number;
}

export interface BookingDoctor {
    id: number;
    specialtyId?: number;
    fullName: string;
    academicTitle?: string;
    experienceYears?: number;
}

export interface BookedAppointment {
    appointmentId: number;
    appointmentCode: string;
    doctorName: string;
    specialtyName: string;
    slotDate: string;
    startTime: string;
    endTime: string;
    reason?: string;
    status: string;
    facilityName?: string;
    facilityAddress?: string;
    consultationFee?: number;
}

type LoadState = 'idle' | 'loading' | 'ready' | 'error';

const clock = (value?: string) => (value ?? '').slice(0, 5);

const addDaysIso = (iso: string, days: number): string => {
    const [year, month, day] = iso.slice(0, 10).split('-').map(Number);
    const d = new Date(Date.UTC(year, month - 1, day + days));
    return d.toISOString().slice(0, 10);
};

const closedDayMessage = (date: string, reason: string) =>
    `Phòng khám nghỉ ngày ${formatDateOnly(date)} (${reason}). Bạn vui lòng chọn ngày khác.`;

const isSundayIso = (iso: string) => new Date(`${iso}T00:00:00Z`).getUTCDay() === 0;

export function useBookingForm({ request, revisitRequestId = null, onBooked }: {
    request: BookingFormRequest | null; revisitRequestId?: number | null; onBooked?: (appointment: BookedAppointment) => void;
}) {
    const { activeDraft, setActiveDraft } = useChatContext();
    const today = useMemo(() => vietnamDate(), []);

    const [pageSpecialtyId, setPageSpecialtyId] = useState<number | ''>('');
    const [pageDoctorId, setPageDoctorId] = useState<number | ''>('');
    const [pageSlotDate, setPageSlotDate] = useState('');
    const [pageSlotId, setPageSlotId] = useState<number | ''>('');
    const [pageReason, setPageReason] = useState('');
    // Doctor picked by the system through a time button while the patient keeps "any doctor".
    const [assignedDoctorId, setAssignedDoctorId] = useState<number | null>(null);
    const specialtyId = activeDraft?.specialtyId ?? pageSpecialtyId;
    const doctorId = activeDraft?.doctorId ?? pageDoctorId;
    const slotDate = activeDraft?.slotDate ?? pageSlotDate;
    const slotId = activeDraft?.slotId ?? pageSlotId;
    const reason = activeDraft?.reason ?? pageReason;
    const anyDoctor = !doctorId || doctorId === assignedDoctorId;

    const [specialties, setSpecialties] = useState<BookingSpecialty[]>([]);
    const [specialtiesState, setSpecialtiesState] = useState<LoadState>('loading');
    const [doctors, setDoctors] = useState<{ specialtyId: number; items: BookingDoctor[] } | null>(null);
    const [doctorsFailed, setDoctorsFailed] = useState(false);
    const [slots, setSlots] = useState<{ key: string; items: BookingSlot[] } | null>(null);
    const [failedSlotsKey, setFailedSlotsKey] = useState<string | null>(null);
    const [reloads, setReloads] = useState({ specialties: 0, doctors: 0, slots: 0 });
    const [windowIndex, setWindowIndex] = useState(() => windowIndexFor(today, activeDraft?.slotDate));
    const [dayPart, setDayPart] = useState<BookingDayPart | null>(null);
    const [notice, setNotice] = useState<string | null>(null);
    const [closedDayNotice, setClosedDayNotice] = useState<string | null>(null);
    const [pickedDate, setPickedDate] = useState('');
    const [booked, setBooked] = useState<BookedAppointment | null>(null);

    const closedDaysPromiseRef = useRef<Promise<Map<string, string>> | null>(null);
    const ensureClosedDays = useCallback((): Promise<Map<string, string>> => {
        if (!closedDaysPromiseRef.current) {
            closedDaysPromiseRef.current = closedDaysApi
                .getPublicClosedDays({ fromDate: today, toDate: addDaysIso(today, 180) })
                .then(res => {
                    const map = new Map<string, string>();
                    if (res?.success && Array.isArray(res.data)) {
                        for (const item of res.data) {
                            if (item?.closedDate) map.set(item.closedDate.slice(0, 10), item.reason);
                        }
                    }
                    return map;
                })
                .catch(() => new Map<string, string>());
        }
        return closedDaysPromiseRef.current;
    }, [today]);

    // Read by the availability loader after its request returns, when the selection may have moved on.
    const latest = useRef({ specialtyId, slotDate, slotId, slots: [] as BookingSlot[], chatDraft: false });
    useLayoutEffect(() => { latest.current = { specialtyId, slotDate, slotId, slots: slots?.items ?? [], chatDraft: Boolean(activeDraft?.sessionId) }; });
    const wanted = useRef<{ slotId?: number; date?: string; part?: BookingDayPart; doctorName?: string; mention?: string }>({});
    const appliedRequest = useRef<BookingFormRequest | null>(null);

    const patch = useCallback((change: Partial<Pick<AiBookingDraft, 'specialtyId' | 'specialtyName' | 'doctorId' | 'doctorName' | 'slotId' | 'slotDate' | 'startTime' | 'endTime' | 'reason'>>, createDraft = false) => {
        if ('specialtyId' in change) setPageSpecialtyId(change.specialtyId ?? '');
        if ('doctorId' in change) setPageDoctorId(change.doctorId ?? '');
        if ('slotDate' in change) setPageSlotDate(change.slotDate ?? '');
        if ('slotId' in change) setPageSlotId(change.slotId ?? '');
        if ('reason' in change) setPageReason(change.reason ?? '');
        setActiveDraft(previous => {
            if (!previous && !createDraft) return previous;
            const next: AiBookingDraft = { ...previous, ...change, isComplete: false };
            const changed = (Object.keys(change) as Array<keyof typeof change>).some(key => key === 'reason'
                ? normalizeBookingReason(previous?.reason) !== normalizeBookingReason(change.reason) : previous?.[key] !== change[key]);
            return {
                ...next,
                isComplete: Boolean(next.specialtyId && next.doctorId && next.slotId && isValidBookingReason(next.reason)),
                version: previous?.version !== undefined ? previous.version + (changed ? 1 : 0) : undefined,
                confirmationId: changed ? undefined : previous?.confirmationId
            };
        });
    }, [setActiveDraft]);

    const clearSlot = useCallback(() => {
        setAssignedDoctorId(null);
        patch({ slotId: undefined, startTime: undefined, endTime: undefined, ...(assignedDoctorId !== null ? { doctorId: undefined, doctorName: undefined } : {}) });
    }, [assignedDoctorId, patch]);

    const resetSelection = useCallback(() => {
        setPageSpecialtyId(''); setPageDoctorId(''); setPageSlotDate(''); setPageSlotId(''); setPageReason('');
        setAssignedDoctorId(null); setDayPart(null); setNotice(null); setClosedDayNotice(null); setPickedDate(''); setWindowIndex(0);
        wanted.current = {};
    }, []);

    const doctorItems = useMemo(() => doctors && doctors.specialtyId === specialtyId ? doctors.items : [], [doctors, specialtyId]);
    const doctorsState: LoadState = !specialtyId ? 'idle' : doctorsFailed ? 'error' : doctors?.specialtyId === specialtyId ? 'ready' : 'loading';
    const doctorKey = anyDoctor ? doctorItems.map(doctor => doctor.id).join(',') : doctorItems.some(doctor => doctor.id === doctorId) ? String(doctorId) : '';
    const slotsKey = specialtyId && doctorKey ? `${specialtyId}|${doctorKey}|${windowIndex}|${reloads.slots}` : '';
    const slotItems = useMemo(() => slots && slots.key === slotsKey ? slots.items : [], [slots, slotsKey]);
    const slotsState: LoadState = !slotsKey ? (doctorsState === 'loading' ? 'loading' : 'idle')
        : failedSlotsKey === slotsKey ? 'error' : slots?.key === slotsKey ? 'ready' : 'loading';

    const selectedSpecialty = specialties.find(item => item.id === specialtyId);
    const selectedSlot = slotItems.find(slot => slot.slotId === slotId);
    const selectedDoctor = doctorItems.find(item => item.id === doctorId);
    const specialtyName = selectedSpecialty?.specialtyName ?? activeDraft?.specialtyName;
    const doctorName = selectedDoctor ? formatDoctorName(selectedDoctor.academicTitle, selectedDoctor.fullName) : activeDraft?.doctorName;

    const submission = useBookingSubmission({
        specialtyId, doctorId, slotDate, slotId, reason, revisitRequestId,
        onReset: resetSelection,
        onSlotRejected: () => { clearSlot(); setReloads(value => ({ ...value, slots: value.slots + 1 })); },
        onBooked: (appointment: AppointmentResponsePayload, submittedReason: string) => {
            const result: BookedAppointment = {
                appointmentId: appointment.id || appointment.appointmentId || 0,
                appointmentCode: appointment.appointmentCode || String(appointment.id ?? ''),
                doctorName: appointment.doctorName || doctorName || '',
                specialtyName: appointment.specialtyName || specialtyName || '',
                slotDate: appointment.appointmentDate || slotDate,
                status: appointment.status || 'Pending',
                facilityName: selectedSlot?.facilityName,
                facilityAddress: selectedSlot?.facilityAddress,
                consultationFee: selectedSpecialty?.consultationFee,
                startTime: clock(appointment.startTime || selectedSlot?.startTime),
                endTime: clock(appointment.endTime || selectedSlot?.endTime),
                reason: appointment.reason || submittedReason
            };
            setBooked(result);
            onBooked?.(result);
        }
    });
    const { clearFeedback } = submission;
    const hasUnresolvedAttempt = useRef(false);
    useLayoutEffect(() => { hasUnresolvedAttempt.current = Boolean(submission.uncertainAttempt && slotId); });

    useEffect(() => {
        let active = true;
        setSpecialtiesState('loading');
        const load = async () => {
            try {
                const response = await axiosClient.get<unknown, ApiResponse<BookingSpecialty[]>>('/specialties');
                if (!response.success || !Array.isArray(response.data)) throw new Error(response.message);
                if (!active) return;
                setSpecialties(response.data);
                setSpecialtiesState('ready');
            } catch { if (active) setSpecialtiesState('error'); }
        };
        void load();
        return () => { active = false; };
    }, [reloads.specialties]);

    // A caller's prefill replaces the older selection, except while an attempt still has to be reconciled.
    useEffect(() => {
        if (!hasBookingPrefill(request) || appliedRequest.current === request || specialties.length === 0) return;
        appliedRequest.current = request;
        if (hasUnresolvedAttempt.current) return;
        const specialty = specialties.find(item => item.id === request.specialtyId)
            ?? specialties.find(item => sameName(item.specialtyName, request.specialtyName)) ?? specialtyIn(request.mention, specialties);
        const mentionsDoctor = !request.doctorId && !request.doctorName && namesDoctor(request.mention);
        const apply = (target: BookingSpecialty | undefined) => {
            const sameSpecialty = !target || target.id === latest.current.specialtyId;
            wanted.current = { slotId: request.slotId, date: request.pastDate ?? request.slotDate, part: request.dayPart, doctorName: request.doctorName, mention: mentionsDoctor ? request.mention : undefined };
            setNotice(null);
            setClosedDayNotice(null);
            setPickedDate(request.slotDate ?? '');
            setDayPart(request.dayPart ?? null);
            setAssignedDoctorId(null);
            if (request.slotDate) setWindowIndex(windowIndexFor(today, request.slotDate));
            const asksDoctor = Boolean(request.doctorId || request.doctorName || mentionsDoctor);
            const keepsSlot = sameSpecialty && !asksDoctor && !request.slotDate && !request.pastDate && !request.slotId && !request.dayPart;
            if (!target && !request.doctorId && !request.slotDate) return;
            patch({
                ...(target ? { specialtyId: target.id, specialtyName: target.specialtyName } : {}),
                ...(request.doctorId ? { doctorId: request.doctorId, doctorName: request.doctorName }
                    : sameSpecialty && !asksDoctor ? {} : { doctorId: undefined, doctorName: undefined }),
                ...(request.slotDate ? { slotDate: request.slotDate } : {}),
                // A reason the chat drafted from the conversation is not something the patient typed here.
                ...(request.mention && latest.current.chatDraft ? { reason: undefined } : {}),
                ...(keepsSlot ? {} : { slotId: undefined, startTime: undefined, endTime: undefined })
            }, true);
            setReloads(value => ({ ...value, slots: value.slots + 1 }));
        };
        if (specialty || !request.doctorId && !mentionsDoctor) { apply(specialty); return; }
        let active = true;
        const resolve = async () => {
            let found: BookingSpecialty | undefined;
            try {
                if (request.doctorId) {
                    const response = await axiosClient.get<unknown, ApiResponse<Array<{ id: number }>>>(`/doctors/${request.doctorId}/specialties`);
                    found = Array.isArray(response.data) ? specialties.find(item => response.data!.some(entry => entry.id === item.id)) : undefined;
                } else {
                    const response = await axiosClient.get<unknown, ApiResponse<BookingDoctor[]>>('/doctors');
                    const doctor = Array.isArray(response.data) ? doctorIn(request.mention, response.data) : undefined;
                    found = specialties.find(item => item.id === doctor?.specialtyId);
                }
            } catch { found = undefined; }
            if (active) apply(found);
        };
        void resolve();
        return () => { active = false; };
    }, [patch, request, specialties, today]);
    useEffect(() => {
        if (!specialtyId) return;
        let active = true;
        setDoctorsFailed(false);
        const load = async () => {
            try {
                const response = await axiosClient.get<unknown, ApiResponse<BookingDoctor[] | { items?: BookingDoctor[] }>>(
                    `/specialties/${specialtyId}/doctors`, { params: { pageSize: 50 } });
                if (!response.success || !response.data) throw new Error(response.message);
                if (active) setDoctors({ specialtyId, items: Array.isArray(response.data) ? response.data : response.data.items ?? [] });
            } catch { if (active) setDoctorsFailed(true); }
        };
        void load();
        return () => { active = false; };
    }, [specialtyId, reloads.doctors]);

    // Only a doctor who does not see patients in the chosen specialty is dropped.
    useEffect(() => {
        if (doctorsState !== 'ready') return;
        const { doctorName: wantedName, mention } = wanted.current;
        if (wantedName || mention) {
            wanted.current = { ...wanted.current, doctorName: undefined, mention: undefined };
            const match = doctorItems.find(item => sameName(item.fullName, wantedName) || sameName(formatDoctorName(item.academicTitle, item.fullName), wantedName)) ?? doctorIn(mention, doctorItems);
            if (match) { patch({ doctorId: match.id, doctorName: formatDoctorName(match.academicTitle, match.fullName) }, true); return; }
        }
        if (doctorId && !doctorItems.some(item => item.id === doctorId)) {
            setNotice(doctorItems.length ? `${doctorName || 'Bác sĩ đã chọn'} không khám chuyên khoa này. Bạn đang xem giờ trống của mọi bác sĩ trong khoa.` : null);
            setAssignedDoctorId(null);
            patch({ doctorId: undefined, doctorName: undefined, slotId: undefined, startTime: undefined, endTime: undefined });
        }
    }, [doctorId, doctorItems, doctorName, doctorsState, patch]);

    const applySlot = useCallback((slot: BookingSlot, any: boolean, doctor?: BookingDoctor) => {
        if (any) setAssignedDoctorId(slot.doctorId);
        patch({
            doctorId: slot.doctorId, ...(doctor ? { doctorName: formatDoctorName(doctor.academicTitle, doctor.fullName) } : {}),
            slotId: slot.slotId, slotDate: slot.slotDate, startTime: clock(slot.startTime), endTime: clock(slot.endTime)
        }, true);
    }, [patch]);

    const settle = useRef<(items: BookingSlot[], previous: BookingSlot[], closedMap: Map<string, string>) => void>(() => {});
    useLayoutEffect(() => {
        settle.current = (items, previous, closedMap) => {
            const { slotDate: date, slotId: current } = latest.current;
            const request = wanted.current;
            wanted.current = { doctorName: request.doctorName, mention: request.mention };
            const days = availableDays(items);
            const doctorOf = (slot: BookingSlot) => doctorItems.find(item => item.id === slot.doctorId);
            if (request.slotId) {
                const slot = items.find(item => item.slotId === request.slotId);
                if (slot) { applySlot(slot, anyDoctor, doctorOf(slot)); return; }
                const closedForSlot = request.date ? closedMap.get(request.date) : undefined;
                if (closedForSlot && request.date) {
                    setClosedDayNotice(closedDayMessage(request.date, closedForSlot));
                    setNotice(null);
                    patch({ slotDate: undefined });
                    return;
                }
                setNotice('Giờ bạn chọn vừa có người đặt. Bạn chọn giờ khác bên dưới.');
            }
            if (current) {
                if (items.some(item => item.slotId === current)) return;
                const before = previous.find(item => item.slotId === current);
                const same = before && items.find(item => item.slotDate === before.slotDate && item.startTime === before.startTime);
                if (same) { applySlot(same, anyDoctor, doctorOf(same)); return; }
                clearSlot();
            }
            const fits = (day: string) => !dayPart || items.some(item => item.slotDate === day && dayPartOf(item.startTime) === dayPart);
            const chosen = request.date ?? date;
            if (chosen && days.includes(chosen)) {
                if (request.part && !fits(chosen)) {
                    setDayPart(null);
                    setNotice(`Buổi ${dayPartLabel(request.part).toLowerCase()} ngày ${formatDateOnly(chosen)} đã hết chỗ. Đây là các giờ còn lại trong ngày.`);
                }
                if (chosen !== date) patch({ slotDate: chosen });
                return;
            }
            if (request.date) {
                const closedReason = closedMap.get(request.date);
                if (closedReason) {
                    setClosedDayNotice(closedDayMessage(request.date, closedReason));
                    setNotice(null);
                } else {
                    setClosedDayNotice(null);
                    setNotice(`Ngày ${formatDateOnly(request.date)} ${request.date < today ? 'đã qua' : 'không còn chỗ'}. Bạn chọn một ngày còn trống bên dưới.`);
                }
                patch({ slotDate: undefined });
                return;
            }
            patch({ slotDate: days.find(fits) ?? days[0] });
        };
    });

    useEffect(() => {
        if (!slotsKey || !specialtyId) return;
        let active = true;
        const previous = latest.current.slots;
        Promise.all([
            loadBookingWindow(doctorKey.split(',').map(Number), Number(specialtyId), today, windowIndex),
            ensureClosedDays(),
        ]).then(([items, closedMap]) => {
            if (!active) return;
            setSlots({ key: slotsKey, items });
            setFailedSlotsKey(null);
            settle.current(items, previous, closedMap);
        }).catch(() => { if (active) setFailedSlotsKey(slotsKey); });
        return () => { active = false; };
    }, [doctorKey, ensureClosedDays, slotsKey, specialtyId, today, windowIndex]);

    const selectSpecialty = (id: number) => {
        if (id === specialtyId) return;
        const specialty = specialties.find(item => item.id === id);
        clearFeedback(); setNotice(null); setClosedDayNotice(null); setWindowIndex(windowIndexFor(today, slotDate));
        wanted.current = { date: wanted.current.date, part: wanted.current.part };
        const wasAny = anyDoctor;
        setAssignedDoctorId(null);
        patch({ specialtyId: id, specialtyName: specialty?.specialtyName, reason, ...(wasAny ? { doctorId: undefined, doctorName: undefined } : {}) }, true);
    };

    const selectDoctor = (id: number | null) => {
        clearFeedback(); setNotice(null); setClosedDayNotice(null);
        if (id === null) {
            if (slotId && doctorId) setAssignedDoctorId(Number(doctorId));
            else patch({ doctorId: undefined, doctorName: undefined });
            return;
        }
        setAssignedDoctorId(null);
        const doctor = doctorItems.find(item => item.id === id);
        patch({ doctorId: id, doctorName: doctor ? formatDoctorName(doctor.academicTitle, doctor.fullName) : undefined }, true);
    };

    const selectDay = (day: string) => {
        if (day === slotDate) return;
        clearFeedback(); setNotice(null); setClosedDayNotice(null); setPickedDate(day);
        clearSlot();
        patch({ slotDate: day });
    };

    const selectSpecificDate = async (date: string) => {
        setPickedDate(date);
        if (!date) {
            setClosedDayNotice(null);
            setNotice(null);
            return;
        }
        clearFeedback();
        clearSlot();
        const closedMap = await ensureClosedDays();
        const closedReason = closedMap.get(date);
        if (closedReason) {
            setClosedDayNotice(closedDayMessage(date, closedReason));
            setNotice(null);
            patch({ slotDate: undefined });
            return;
        }
        setClosedDayNotice(null);
        if (date < today) {
            setNotice(`Ngày ${formatDateOnly(date)} đã qua. Bạn chọn một ngày còn trống bên dưới.`);
            patch({ slotDate: undefined });
            return;
        }
        const days = availableDays(slotItems);
        if (days.includes(date)) {
            setNotice(null);
            patch({ slotDate: date });
            return;
        }
        const targetWindow = windowIndexFor(today, date);
        if (targetWindow !== windowIndex) {
            wanted.current = { ...wanted.current, date };
            setNotice(null);
            setWindowIndex(targetWindow);
            return;
        }
        setNotice(isSundayIso(date)
            ? `Phòng khám nghỉ vào Chủ nhật (${formatDateOnly(date)}). Bạn vui lòng chọn ngày khác.`
            : `Ngày ${formatDateOnly(date)} không còn chỗ. Bạn chọn một ngày còn trống bên dưới.`);
        patch({ slotDate: undefined });
    };

    const selectSlot = (slot: BookingSlot) => {
        clearFeedback(); setNotice(null); setClosedDayNotice(null);
        applySlot(slot, anyDoctor, doctorItems.find(item => item.id === slot.doctorId));
    };

    // When availability cannot be loaded a complete saved selection may still be sent; the server checks the slot again.
    const availabilityFailed = doctorsState === 'error' || slotsState === 'error';
    const hasTime = Boolean(slotId && doctorId && (selectedSlot || availabilityFailed));
    const missing = [
        !specialtyId && 'khoa', !slotDate && 'ngày khám', !hasTime && 'giờ khám', !isValidBookingReason(reason) && 'lý do khám'
    ].filter((item): item is string => Boolean(item));

    return {
        ...submission,
        booked, notice, closedDayNotice, pickedDate, selectSpecificDate, today,
        specialties, specialtiesState, specialtyId, specialtyName, selectSpecialty,
        doctors: doctorItems, doctorsState, doctorId, doctorName: slotId || !anyDoctor ? doctorName : undefined, anyDoctor, selectDoctor,
        days: availableDays(slotItems), slots: slotItems, slotsState, slotDate, slotId, selectedSlot, selectDay, selectSlot,
        dayPart, showAllTimes: () => setDayPart(null),
        windowIndex, showLaterDays: () => { setNotice(null); setWindowIndex(value => value + 1); }, showEarlierDays: () => { setNotice(null); setWindowIndex(value => Math.max(0, value - 1)); },
        reason, changeReason: (value: string) => { clearFeedback(true); patch({ reason: value }); },
        consultationFee: selectedSpecialty?.consultationFee,
        missing, canSubmit: !submission.blocked && missing.length === 0 && (slotsState === 'ready' || availabilityFailed) && !submission.submitting,
        retrySpecialties: () => setReloads(value => ({ ...value, specialties: value.specialties + 1 })),
        retryDoctors: () => { setDoctorsFailed(false); setReloads(value => ({ ...value, doctors: value.doctors + 1 })); },
        retrySlots: () => setReloads(value => ({ ...value, slots: value.slots + 1 })),
        startAnother: () => { setBooked(null); clearFeedback(); resetSelection(); setActiveDraft(null); }
    };
}

export type BookingFormState = ReturnType<typeof useBookingForm>;
