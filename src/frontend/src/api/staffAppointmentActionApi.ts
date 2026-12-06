import axiosClient from './axiosClient';
import type { ApiResponse } from '../types';

export interface ReassignDoctorOption {
    doctorId: number;
    doctorName: string;
    academicTitle?: string | null;
    slotId: number;
}

export interface RescheduleSlotOption {
    slotId: number;
    doctorId: number;
    doctorName: string;
    slotDate: string;
    startTime: string;
    endTime: string;
}

const base = (appointmentId: number) => `/reception/appointments/${appointmentId}`;

export const staffAppointmentActionApi = {
    getReassignOptions: (appointmentId: number, signal?: AbortSignal) =>
        axiosClient.get<unknown, ApiResponse<ReassignDoctorOption[]>>(`${base(appointmentId)}/reassign-options`, { signal }),
    getRescheduleOptions: (appointmentId: number, date: string, signal?: AbortSignal) =>
        axiosClient.get<unknown, ApiResponse<RescheduleSlotOption[]>>(`${base(appointmentId)}/reschedule-options`, { params: { date }, signal }),
    reassign: (appointmentId: number, targetDoctorId: number, note?: string) =>
        axiosClient.post<unknown, ApiResponse<unknown>>(`${base(appointmentId)}/reassign`, { targetDoctorId, note }),
    reschedule: (appointmentId: number, slotId: number, note?: string) =>
        axiosClient.post<unknown, ApiResponse<unknown>>(`${base(appointmentId)}/reschedule`, { slotId, note }),
    cancel: (appointmentId: number, reason: string) =>
        axiosClient.post<unknown, ApiResponse<unknown>>(`${base(appointmentId)}/cancel`, { reason }),
};
