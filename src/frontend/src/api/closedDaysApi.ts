import axiosClient from './axiosClient';
import type { ApiResponse } from '../types';

export interface ClinicClosedDay {
    id: number;
    closedDate: string;
    reason: string;
    createdByUserId: string;
    createdByName: string;
    createdAtUtc: string;
    affectedAppointmentsCount: number;
}

export interface PublicClinicClosedDay {
    closedDate: string;
    reason: string;
}

export interface ClosedDayAffectedAppointment {
    id: number;
    appointmentCode: string;
    date: string;
    startTime: string;
    endTime: string;
    patientName: string;
    doctorName: string;
    specialtyName: string;
    status: string;
    hasPendingChangeRequest: boolean;
}

export interface CreateClinicClosedDaysPayload {
    fromDate?: string;
    toDate?: string;
    reason?: string;
    items?: Array<{ closedDate: string; reason: string }>;
    confirmAffectedAppointments?: boolean;
}

export interface CreateClinicClosedDaysResult {
    saved: boolean;
    requiresConfirmation: boolean;
    affectedAppointmentsCount: number;
    affectedAppointments: ClosedDayAffectedAppointment[];
    createdDays: ClinicClosedDay[];
    message?: string;
}

export const closedDaysApi = {
    getAdminClosedDays: (includePast = false, signal?: AbortSignal) =>
        axiosClient.get<unknown, ApiResponse<ClinicClosedDay[]>>(
            includePast ? '/admin/closed-days?includePast=true' : '/admin/closed-days',
            signal ? { signal } : undefined
        ),
    getAffectedAppointments: (closedDayId: number, signal?: AbortSignal) =>
        axiosClient.get<unknown, ApiResponse<ClosedDayAffectedAppointment[]>>(
            `/admin/closed-days/${closedDayId}/affected-appointments`,
            signal ? { signal } : undefined
        ),
    createClosedDays: (payload: CreateClinicClosedDaysPayload) =>
        axiosClient.post<unknown, ApiResponse<CreateClinicClosedDaysResult>>('/admin/closed-days', payload),
    deleteClosedDay: (id: number) =>
        axiosClient.delete<unknown, ApiResponse<unknown>>(`/admin/closed-days/${id}`),
    getPublicClosedDays: async (params?: { fromDate?: string; toDate?: string }, signal?: AbortSignal): Promise<ApiResponse<PublicClinicClosedDay[]>> => {
        if (typeof axiosClient?.get !== 'function') {
            return { success: true, message: '', data: [] };
        }
        const res = await axiosClient.get<unknown, ApiResponse<PublicClinicClosedDay[]>>('/clinic-closed-days', {
            params,
            ...(signal ? { signal } : {}),
        });
        return res && typeof res === 'object' ? res : { success: true, message: '', data: [] };
    },
};
