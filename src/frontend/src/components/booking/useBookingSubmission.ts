import { useCallback, useEffect, useRef, useState } from 'react';
import axiosClient from '../../api/axiosClient';
import { checkBookingReason, type BookingReasonCheck } from '../../api/bookingApi';
import { useAuth } from '../../auth/AuthContext';
import {
    buildStandardBookingPayloadFingerprint,
    readPersistedBookingAttempt,
    removePersistedBookingAttempt,
    useChatContext,
    writePersistedBookingAttempt,
    type PendingBookingAttemptRecord
} from '../../contexts/ChatContext';
import { isValidBookingReason, normalizeBookingReason } from '../../hooks/useAiBookingFlow';
import { isBookingRejected } from '../../pages/patient/bookingRejection';
import type { ApiResponse } from '../../types';
import { getApiErrorMessage } from '../../utils/apiError';

export interface AppointmentResponsePayload {
    id?: number;
    appointmentId?: number;
    appointmentCode: string;
    doctorName?: string;
    specialtyName?: string;
    startTime?: string;
    endTime?: string;
    reason?: string;
    appointmentDate?: string;
    status?: string;
}

interface SubmissionOptions {
    specialtyId: number | '';
    doctorId: number | '';
    slotDate: string;
    slotId: number | '';
    reason: string;
    revisitRequestId: number | null;
    onBooked: (appointment: AppointmentResponsePayload, reason: string) => void;
    onSlotRejected: () => void;
    onReset: () => void;
}

const slotRejections: Record<string, string> = {
    SLOT_ALREADY_BOOKED: 'Khung giờ này vừa được đặt bởi người khác. Vui lòng chọn giờ khác.',
    PATIENT_TIME_CONFLICT: 'Bạn đã có một lịch khám khác trùng vào khung giờ này.',
    DOCTOR_NOT_AVAILABLE: 'Bác sĩ không có ca trực hoặc nghỉ phép vào giờ này.'
};

const createKey = () => typeof crypto !== 'undefined' && crypto.randomUUID
    ? crypto.randomUUID() : `form_${Date.now()}_${Math.random().toString(36).substring(2, 9)}`;

/** Sends one booking per confirmed selection: same Idempotency-Key for the same uncertain attempt, a new key otherwise. */
export function useBookingSubmission({ specialtyId, doctorId, slotDate, slotId, reason, revisitRequestId, onBooked, onSlotRejected, onReset }: SubmissionOptions) {
    const { activeDraft, setActiveDraft } = useChatContext();
    const { user } = useAuth();
    const accountKey = user ? (user.userId || (user.id !== undefined ? String(user.id) : null)) : null;

    const [submitting, setSubmitting] = useState(false);
    const [error, setError] = useState<string | null>(null);
    const [earlierBooking, setEarlierBooking] = useState<string | null>(null);
    const [blocked, setBlocked] = useState<BookingReasonCheck | null>(null);
    const [uncertainAttempt, setUncertainAttempt] = useState<PendingBookingAttemptRecord | null>(() => {
        const persisted = readPersistedBookingAttempt(accountKey);
        return persisted?.status === 'uncertain' ? persisted : null;
    });

    const submittingRef = useRef(false);
    const mountedRef = useRef(true);
    const submitIdRef = useRef(0);
    const turnRef = useRef(1);
    const lastAttemptRef = useRef<PendingBookingAttemptRecord | null>(null);
    const clearedReasonRef = useRef<string | null>(null);
    const accountKeyRef = useRef(accountKey);
    const previousAccountRef = useRef(accountKey);
    const draftRef = useRef(activeDraft);
    const previousDraftRef = useRef(activeDraft);

    const fingerprint = buildStandardBookingPayloadFingerprint(specialtyId, doctorId, slotDate, slotId, normalizeBookingReason(reason), revisitRequestId);
    const fingerprintRef = useRef(fingerprint);

    const release = useCallback(() => {
        submitIdRef.current += 1;
        submittingRef.current = false;
        setSubmitting(false);
    }, []);

    useEffect(() => {
        mountedRef.current = true;
        const persisted = readPersistedBookingAttempt(accountKeyRef.current);
        if (persisted) lastAttemptRef.current = persisted;
        return () => { mountedRef.current = false; };
    }, []);

    useEffect(() => {
        accountKeyRef.current = accountKey;
        draftRef.current = activeDraft;
        const changed = fingerprintRef.current !== fingerprint;
        fingerprintRef.current = fingerprint;
        // Editing while an older request is in flight frees the button for the new selection.
        if (changed && submittingRef.current) release();
    }, [accountKey, activeDraft, fingerprint, release]);

    useEffect(() => {
        const previous = previousDraftRef.current;
        previousDraftRef.current = activeDraft;
        const ended = previous !== null && activeDraft === null;
        const replaced = Boolean(previous?.draftId && activeDraft?.draftId && previous.draftId !== activeDraft.draftId);
        if (!ended && !replaced) return;
        turnRef.current += 1;
        release();
        lastAttemptRef.current = null;
        setUncertainAttempt(null);
        if (accountKeyRef.current) removePersistedBookingAttempt(accountKeyRef.current);
        if (ended) onReset();
    }, [activeDraft, onReset, release]);

    useEffect(() => {
        const previous = previousAccountRef.current;
        previousAccountRef.current = accountKey;
        if (previous === null || previous === accountKey) return;
        turnRef.current += 1;
        release();
        const persisted = readPersistedBookingAttempt(accountKey);
        lastAttemptRef.current = persisted;
        setUncertainAttempt(persisted?.status === 'uncertain' ? persisted : null);
        setError(null);
        setBlocked(null);
        onReset();
    }, [accountKey, onReset, release]);

    const discardUncertain = useCallback(() => {
        turnRef.current += 1;
        release();
        lastAttemptRef.current = null;
        setUncertainAttempt(null);
        setError(null);
        removePersistedBookingAttempt(accountKeyRef.current ?? 'anon');
        setActiveDraft(null);
        onReset();
    }, [onReset, release, setActiveDraft]);

    const clearFeedback = useCallback((reasonChanged = false) => { setError(null); if (reasonChanged) setBlocked(null); }, []);

    const submit = async () => {
        if (blocked || submitting || submittingRef.current || !specialtyId || !doctorId || !slotId) return;
        const normalizedReason = normalizeBookingReason(reason);
        if (!isValidBookingReason(normalizedReason)) {
            window.dispatchEvent(new CustomEvent('cliniccare:focus-booking-reason'));
            setError('Lý do khám phải từ 10 đến 500 ký tự và cần mô tả triệu chứng cụ thể.');
            return;
        }

        const submitId = ++submitIdRef.current;
        const requestAccount = accountKeyRef.current ?? 'anon';
        const draft = draftRef.current;
        const requestTurn = turnRef.current;
        const turnIdentity = `${requestAccount}_${draft?.draftId ?? `epoch_${requestTurn}`}`;
        const requestFingerprint = fingerprint;
        const isCurrent = () => mountedRef.current && submitId === submitIdRef.current &&
            (accountKeyRef.current ?? 'anon') === requestAccount && turnRef.current === requestTurn &&
            draftRef.current?.draftId === draft?.draftId && fingerprintRef.current === requestFingerprint;

        submittingRef.current = true;
        setSubmitting(true);
        clearFeedback();
        let key: string | undefined;

        try {
            if (clearedReasonRef.current !== normalizedReason) {
                let check: BookingReasonCheck;
                try {
                    check = await checkBookingReason(normalizedReason);
                } catch (checkError) {
                    if (isCurrent()) setError(getApiErrorMessage(checkError, 'Chưa kiểm tra được lý do khám nên lịch chưa được gửi. Bạn bấm xác nhận để thử lại.'));
                    return;
                }
                if (!isCurrent()) return;
                if (!check.allowed) {
                    if (check.code === 'EMERGENCY' || check.code === 'SELF_HARM_RISK') setBlocked(check);
                    else setError(check.message || 'Lý do khám chưa phù hợp. Vui lòng mô tả triệu chứng hoặc nhu cầu khám.');
                    return;
                }
                clearedReasonRef.current = normalizedReason;
            }

            const last = lastAttemptRef.current;
            if (last && last.accountKey === requestAccount && last.turnIdentity === turnIdentity &&
                last.payloadFingerprint === requestFingerprint && last.status !== 'succeeded') key = last.key;

            // Reconcile after a reload, or when an attempt started in the chat for the same draft is still uncertain.
            if (!key) {
                const persisted = readPersistedBookingAttempt(requestAccount);
                if (persisted && persisted.accountKey === requestAccount && persisted.status !== 'succeeded') {
                    if (persisted.payloadFingerprint !== requestFingerprint) {
                        removePersistedBookingAttempt(requestAccount, persisted.key);
                        setUncertainAttempt(null);
                    } else if (draft?.confirmationId || persisted.confirmationId) {
                        const matches =
                            (draft?.draftId ? persisted.draftId === draft.draftId : !persisted.draftId) &&
                            (draft?.version !== undefined && persisted.draftVersion !== undefined ? persisted.draftVersion === draft.version : true) &&
                            Boolean(draft?.confirmationId) && persisted.confirmationId === draft?.confirmationId &&
                            (draft?.sessionId ? persisted.sessionId === draft.sessionId : !persisted.sessionId) &&
                            (draft?.contextSnapshotId ? persisted.contextSnapshotId === draft.contextSnapshotId : !persisted.contextSnapshotId);
                        if (matches) key = persisted.key;
                    } else {
                        key = persisted.key;
                    }
                }
            }
            key ??= createKey();

            const attempt: PendingBookingAttemptRecord = {
                accountKey: requestAccount, turnIdentity, draftId: draft?.draftId, draftVersion: draft?.version,
                confirmationId: draft?.confirmationId, sessionId: draft?.sessionId, contextSnapshotId: draft?.contextSnapshotId,
                payloadFingerprint: requestFingerprint, key, status: 'in_flight', isManualFormAttempt: !draft?.confirmationId
            };
            lastAttemptRef.current = attempt;
            writePersistedBookingAttempt(attempt);

            const config = { headers: { 'Idempotency-Key': key } };
            const response = revisitRequestId
                ? await axiosClient.post<unknown, ApiResponse<AppointmentResponsePayload>>(
                    `/revisit-requests/${revisitRequestId}/accept`, { targetSlotId: slotId, reason: normalizedReason }, config)
                : await axiosClient.post<unknown, ApiResponse<AppointmentResponsePayload>>('/appointments', {
                    doctorId, specialtyId, appointmentSlotId: slotId, reason: normalizedReason,
                    ...(draft?.confirmationId ? {
                        confirmationId: draft.confirmationId, contextSnapshotId: draft.contextSnapshotId,
                        sessionId: draft.sessionId, draftId: draft.draftId, draftVersion: draft.version
                    } : {})
                }, config);
            if (!response.success || !response.data) throw new Error(response.message);

            if (lastAttemptRef.current?.key === key) {
                lastAttemptRef.current = null;
                setUncertainAttempt(null);
            }
            removePersistedBookingAttempt(requestAccount, key);
            if (!isCurrent()) {
                if (mountedRef.current && (accountKeyRef.current ?? 'anon') === requestAccount)
                    setEarlierBooking(`Lịch hẹn trước đó (${response.data.appointmentCode || response.data.id || ''}) đã được hệ thống ghi nhận. Bản nháp hiện tại của bạn được giữ nguyên.`);
                return;
            }
            onBooked(response.data, normalizedReason);
            setActiveDraft(null);
        } catch (failure: unknown) {
            if (!isCurrent()) return;
            const apiError = failure as { errorCode?: string; response?: { data?: { errorCode?: string } } };
            const code = apiError?.response?.data?.errorCode || apiError?.errorCode;
            if (isBookingRejected(failure)) {
                if (lastAttemptRef.current?.key === key) {
                    lastAttemptRef.current = null;
                    setUncertainAttempt(null);
                }
                removePersistedBookingAttempt(requestAccount, key);
            } else if (lastAttemptRef.current?.key === key && lastAttemptRef.current) {
                const uncertain: PendingBookingAttemptRecord = { ...lastAttemptRef.current, status: 'uncertain' };
                lastAttemptRef.current = uncertain;
                setUncertainAttempt(uncertain);
                writePersistedBookingAttempt(uncertain);
            }
            const slotMessage = code ? slotRejections[code] : undefined;
            if (slotMessage || code === 'CLINIC_CLOSED') onSlotRejected();
            setError(getApiErrorMessage(failure, slotMessage ?? 'Chưa gửi được lịch do lỗi kết nối. Bạn bấm xác nhận để thử lại.'));
        } finally {
            if (submitId === submitIdRef.current && mountedRef.current) {
                submittingRef.current = false;
                setSubmitting(false);
            }
        }
    };

    return { submitting, error, blocked, earlierBooking, uncertainAttempt, submit, discardUncertain, clearFeedback };
}
