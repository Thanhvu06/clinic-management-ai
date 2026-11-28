import axiosClient from './axiosClient';
import type { ApiResponse } from '../types';
import type { NotificationDto, NotificationGroup, NotificationType, UnreadNotificationCountDto, PagedResult, WorkReminder } from '../types/notification';

export const notificationApi = {
    getMyNotifications: async (page = 1, pageSize = 20, isRead?: boolean, type?: NotificationType, group?: NotificationGroup): Promise<ApiResponse<PagedResult<NotificationDto>>> => {
        const params = new URLSearchParams();
        params.append('page', page.toString());
        params.append('pageSize', pageSize.toString());
        if (isRead !== undefined) {
            params.append('isRead', isRead.toString());
        }
        if (type !== undefined) {
            params.append('type', type.toString());
        }
        if (group) params.append('group', group);
        return axiosClient.get<any, ApiResponse<PagedResult<NotificationDto>>>(`/notifications?${params.toString()}`);
    },

    getUnreadCount: async (): Promise<ApiResponse<UnreadNotificationCountDto>> => {
        return axiosClient.get<any, ApiResponse<UnreadNotificationCountDto>>('/notifications/unread-count');
    },

    getWorkReminders: (): Promise<ApiResponse<WorkReminder[]>> => axiosClient.get<unknown, ApiResponse<WorkReminder[]>>('/notifications/tasks'),

    markAsRead: async (id: number): Promise<ApiResponse<void>> => {
        return axiosClient.patch<any, ApiResponse<void>>(`/notifications/${id}/read`);
    },

    markAllAsRead: async (): Promise<ApiResponse<number>> => {
        return axiosClient.patch<any, ApiResponse<number>>('/notifications/read-all');
    },
};
