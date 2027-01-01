import { useLayoutEffect, useRef } from 'react';
import type { ChatMessage } from '../../types/ai';
import { isPatientSafetyReply } from './patientChatResponseTurn';

export function useBookingTurn(messages: ChatMessage[], onSafety: () => void, onBooked: () => void) {
    const latest = messages.findLast(message => message.role === 'model');
    const handled = useRef<ChatMessage | undefined>(undefined);
    useLayoutEffect(() => {
        if (handled.current === latest) return;
        handled.current = latest;
        if (isPatientSafetyReply(latest)) onSafety();
        else if (latest?.bookingResult) onBooked();
    }, [latest, onSafety, onBooked]);
}
