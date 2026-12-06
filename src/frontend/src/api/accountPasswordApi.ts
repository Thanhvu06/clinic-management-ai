import axiosClient from './axiosClient';
import type { ApiResponse, AuthResponse } from '../types';

export interface ChangePasswordPayload {
    currentPassword: string;
    newPassword: string;
    confirmPassword: string;
}

export interface AdminResetPasswordPayload {
    newPassword: string;
    confirmPassword: string;
}

export const accountPasswordApi = {
    changePassword: (payload: ChangePasswordPayload): Promise<ApiResponse<AuthResponse>> =>
        axiosClient.post('/auth/change-password', payload),
    adminResetPassword: (userId: string, payload: AdminResetPasswordPayload): Promise<ApiResponse<null>> =>
        axiosClient.post(`/admin/users/${userId}/reset-password`, payload),
};
