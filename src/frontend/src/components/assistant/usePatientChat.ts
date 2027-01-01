import { useCallback, useLayoutEffect, useRef } from 'react';
import { useAuth } from '../../auth/AuthContext';
import { useOptionalChatContext } from '../../contexts/ChatContext';
import { useAiBookingFlow, type ChatBookingHandoff } from '../../hooks/useAiBookingFlow';
import { vietnamDate } from '../../pages/public/landing/slotHelpers';
import type { ChatMessage, StartBookingAction } from '../../types/ai';
import type { BookingFormRequest } from '../booking/bookingRequest';
import { bookingPrefillFromText } from '../booking/bookingTextPrefill';

export const isSafetyReply = (message?: ChatMessage) =>
    message?.urgency === 'EMERGENCY' || message?.dialogueOutcome === 'SafetySelfHarm';

export const BOOKING_FORM_ACTION = 'act-open-booking-form';

export const isBookingFormMessage = (message?: ChatMessage): boolean => Boolean(message?.actions?.some(action => action.id === BOOKING_FORM_ACTION));

function handoffMessage(request: BookingFormRequest): ChatMessage {
    const params = new URLSearchParams();
    if (request.specialtyId) params.set('specialtyId', String(request.specialtyId));
    if (request.doctorId) params.set('doctorId', String(request.doctorId));
    if (request.slotDate) params.set('date', request.slotDate);
    const action: StartBookingAction = {
        id: BOOKING_FORM_ACTION, type: 'StartBooking', label: 'Mở form đặt lịch', style: 'primary', requiresAuthentication: true, requiresConfirmation: false,
        payload: { targetUrl: `/patient/book${params.size ? `?${params}` : ''}` }
    };
    return { role: 'model', content: 'Mình đã mở form đặt lịch. Bạn kiểm tra lại thông tin rồi bấm xác nhận nhé.', actions: [action] };
}

/** The chat flow with bookings sent to the one-panel form; the step-by-step answers stay available on request. */
export function usePatientChat(onNavigate: () => void) {
    const chat = useOptionalChatContext();
    const { user } = useAuth();
    const last = useRef<ChatBookingHandoff>({});
    const messages = chat?.messages;
    const openForm = (handoff: ChatBookingHandoff) => {
        if (!chat) return;
        const request: BookingFormRequest = { ...handoff.request, ...(handoff.text ? bookingPrefillFromText(handoff.text, vietnamDate()) : {}) };
        last.current = handoff;
        if (!isBookingFormMessage(messages?.at(-1)) || handoff.text) chat.addMessage(handoffMessage(request));
        chat.openBookingForm(request);
    };
    const flow = useAiBookingFlow(onNavigate, openForm);
    const latest = flow.messages.findLast(message => message.role === 'model');
    const closeForm = chat?.closeBookingForm;
    const { dismissWizard } = flow;
    useLayoutEffect(() => {
        if (!isSafetyReply(latest)) return;
        dismissWizard?.();
        closeForm?.();
    }, [latest, closeForm, dismissWizard]);
    const continueInSteps = useCallback(() => {
        chat?.closeBookingForm();
        chat?.setMessages(previous => isBookingFormMessage(previous.at(-1)) ? previous.slice(0, -1) : previous);
        flow.continueInSteps(last.current);
        last.current = {};
    }, [chat, flow]);
    return { flow, continueInSteps, user, safety: isSafetyReply(latest) };
}
