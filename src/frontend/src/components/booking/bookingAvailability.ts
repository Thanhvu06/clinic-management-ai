import axiosClient from '../../api/axiosClient';
import type { ApiResponse } from '../../types';
import { addDays } from './bookingTextPrefill';
import { dayPartOf, type BookingDayPart } from './bookingRequest';

export interface BookingSlot {
    slotId: number;
    doctorId: number;
    facilityId?: number;
    facilityName?: string;
    facilityAddress?: string;
    slotDate: string;
    startTime: string;
    endTime: string;
}

// The server accepts at most 31 days between the two ends of a range.
const WINDOW_SPAN = 31;
const WINDOW_STEP = WINDOW_SPAN + 1;

const daysBetween = (from: string, to: string) => Math.round((Date.parse(`${to}T00:00:00Z`) - Date.parse(`${from}T00:00:00Z`)) / 86_400_000);

export const windowIndexFor = (today: string, date?: string): number =>
    date && date > today ? Math.floor(daysBetween(today, date) / WINDOW_STEP) : 0;

export async function loadBookingWindow(doctorIds: number[], specialtyId: number, today: string, index: number): Promise<BookingSlot[]> {
    const fromDate = addDays(today, index * WINDOW_STEP);
    const toDate = addDays(fromDate, WINDOW_SPAN);
    const results = await Promise.allSettled(doctorIds.map(async doctorId => {
        const response = await axiosClient.get<unknown, ApiResponse<BookingSlot[]>>(
            `/doctors/${doctorId}/available-slots?fromDate=${fromDate}&toDate=${toDate}&specialtyId=${specialtyId}`);
        if (!response.success || !Array.isArray(response.data)) throw new Error(response.message);
        return response.data.map(slot => ({ ...slot, doctorId: slot.doctorId ?? doctorId, slotDate: slot.slotDate.slice(0, 10) }));
    }));
    const loaded = results.flatMap(result => result.status === 'fulfilled' ? [result.value] : []);
    if (doctorIds.length > 0 && loaded.length === 0) throw (results[0] as PromiseRejectedResult).reason;
    return loaded.flat().sort((a, b) => a.slotDate.localeCompare(b.slotDate) || a.startTime.localeCompare(b.startTime) || a.doctorId - b.doctorId);
}

export const availableDays = (slots: BookingSlot[]): string[] => [...new Set(slots.map(slot => slot.slotDate))].sort();

/** One button per start time and clinic: with several doctors free at 08:00 the patient still sees a single 08:00. */
export function distinctTimes(slots: BookingSlot[], selectedSlotId?: number | ''): BookingSlot[] {
    const byTime = new Map<string, BookingSlot>();
    for (const slot of slots) {
        const key = `${slot.facilityId ?? ''}_${slot.startTime}`;
        if (!byTime.has(key) || slot.slotId === selectedSlotId) byTime.set(key, slot);
    }
    return [...byTime.values()];
}

export interface SlotGroup { key: string; part: BookingDayPart; facilityName?: string; slots: BookingSlot[] }

export function groupSlots(slots: BookingSlot[]): SlotGroup[] {
    const groups = new Map<string, SlotGroup>();
    for (const slot of slots) {
        const part = dayPartOf(slot.startTime);
        const key = `${slot.facilityId ?? ''}_${part}`;
        const group = groups.get(key) ?? { key, part, facilityName: slot.facilityName, slots: [] };
        group.slots.push(slot);
        groups.set(key, group);
    }
    return [...groups.values()];
}
