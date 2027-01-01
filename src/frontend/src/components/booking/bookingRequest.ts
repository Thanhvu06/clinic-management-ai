export type BookingDayPart = 'morning' | 'afternoon' | 'evening';

/** What the caller already knows. Names come from the chat, which never sees raw IDs. */
export interface BookingFormRequest {
    specialtyId?: number;
    specialtyName?: string;
    doctorId?: number;
    doctorName?: string;
    slotId?: number;
    slotDate?: string;
    pastDate?: string;
    dayPart?: BookingDayPart;
    /** The booking sentence, used only to recognise a specialty or doctor name in it. */
    mention?: string;
}

const dayPartLabels: Record<BookingDayPart, string> = { morning: 'Sáng', afternoon: 'Chiều', evening: 'Tối' };

export const dayPartLabel = (part: BookingDayPart): string => dayPartLabels[part];

// Same boundaries as the server's booking wizard.
export const dayPartOf = (startTime: string): BookingDayPart =>
    startTime < '12:00' ? 'morning' : startTime < '18:00' ? 'afternoon' : 'evening';

const positiveId = (value: string | null): number | undefined => {
    const id = Number(value);
    return value && Number.isSafeInteger(id) && id > 0 ? id : undefined;
};

export function bookingRequestFromSearch(search: string): BookingFormRequest {
    const params = new URLSearchParams(search);
    const date = params.get('date');
    return {
        specialtyId: positiveId(params.get('specialtyId')),
        doctorId: positiveId(params.get('doctorId')),
        slotId: positiveId(params.get('slotId')),
        slotDate: date && /^\d{4}-\d{2}-\d{2}$/.test(date) ? date : undefined
    };
}

export const hasBookingPrefill = (request: BookingFormRequest | null | undefined): request is BookingFormRequest =>
    Boolean(request && Object.values(request).some(value => value !== undefined));
