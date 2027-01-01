import axiosClient from './axiosClient';
import type { ApiResponse } from '../types';

export interface BookingReasonCheck {
    allowed: boolean;
    code?: string | null;
    message?: string | null;
}

export async function checkBookingReason(reason: string): Promise<BookingReasonCheck> {
    const response = await axiosClient.post<unknown, ApiResponse<BookingReasonCheck>>('/appointments/reason-check', { reason });
    if (!response.success || typeof response.data?.allowed !== 'boolean') throw new Error('Không nhận được kết quả kiểm tra lý do khám.');
    return response.data;
}

export interface AssistantDataUse {
    externalProviderEnabled: boolean;
    externalProviderName?: string | null;
}

export async function getAssistantDataUse(): Promise<AssistantDataUse> {
    const response = await axiosClient.get<unknown, ApiResponse<AssistantDataUse>>('/assistant/data-use');
    if (!response.success || typeof response.data?.externalProviderEnabled !== 'boolean') throw new Error('Không nhận được trạng thái trợ lý.');
    return response.data;
}
