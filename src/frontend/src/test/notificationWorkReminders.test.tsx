import { beforeEach, describe, expect, it, vi } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { notificationApi } from '../api/notificationApi';
import { NotificationBell } from '../components/common/NotificationBell';
import { WorkReminders } from '../components/notifications/WorkReminders';
import { WorkRemindersProvider } from '../components/notifications/WorkRemindersProvider';

vi.mock('../auth/AuthContext', () => ({
    useAuth: () => ({ isAuthenticated: true, user: { userId: 'reception', role: 'Receptionist' } }),
}));

vi.mock('../api/notificationApi', () => ({
    notificationApi: { getWorkReminders: vi.fn(), getUnreadCount: vi.fn(), getMyNotifications: vi.fn(), markAllAsRead: vi.fn() },
}));

const renderDashboard = () => render(
    <MemoryRouter initialEntries={['/reception']}>
        <WorkRemindersProvider role="Receptionist">
            <header><NotificationBell /></header>
            <Routes>
                <Route path="/reception" element={<main><h1>Bàn làm việc lễ tân</h1><WorkReminders /></main>} />
                <Route path="/reception/appointments" element={<main>Lịch hẹn lễ tân</main>} />
            </Routes>
        </WorkRemindersProvider>
    </MemoryRouter>
);

describe('Thông báo và việc cần làm', () => {
    beforeEach(() => {
        vi.resetAllMocks();
        vi.mocked(notificationApi.getUnreadCount).mockResolvedValue({
            success: true, message: '', data: { unreadCount: 3, tasks: 1, appointments: 2, system: 0 },
        });
        vi.mocked(notificationApi.getMyNotifications).mockResolvedValue({
            success: true, message: '', data: { page: 1, pageSize: 5, totalItems: 0, totalPages: 0, items: [] },
        });
        vi.mocked(notificationApi.getWorkReminders).mockResolvedValue({
            success: true, message: '', data: [{
                key: 'pendingAppointments', count: 2, label: 'Lịch chờ xác nhận', route: '/reception/appointments?status=Pending',
                details: [{ label: 'Người bệnh A · 28/11 09:30', note: 'sẽ tự hủy lúc 09:30 nếu chưa xác nhận', route: '/reception/appointments?appointmentId=1' }],
            }],
        });
    });

    it('ghim thẻ trên các nhóm, hiển thị số chưa đọc và đọc tất cả', async () => {
        const user = userEvent.setup();
        vi.mocked(notificationApi.markAllAsRead).mockResolvedValue({ success: true, message: '' });
        renderDashboard();
        const bell = await screen.findByRole('button', { name: 'Thông báo (3 chưa đọc, 2 việc cần làm)' });
        expect(within(bell).getByText('5')).toBeVisible();
        await user.click(bell);
        const header = within(screen.getByRole('banner'));
        const card = header.getByRole('region', { name: 'Việc cần làm' });
        const tabs = header.getByRole('tablist');
        expect(card.compareDocumentPosition(tabs) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
        expect(within(card).getByText('sẽ tự hủy lúc 09:30 nếu chưa xác nhận')).toBeVisible();
        expect(header.getByRole('tab', { name: 'Lịch hẹn (2)' })).toHaveAttribute('aria-selected', 'true');
        await user.click(header.getByRole('tab', { name: 'Việc cần làm (1)' }));
        expect(notificationApi.getMyNotifications).toHaveBeenLastCalledWith(1, 5, undefined, undefined, 'Tasks');
        await user.click(header.getByRole('tab', { name: 'Hệ thống (0)' }));
        expect(notificationApi.getMyNotifications).toHaveBeenLastCalledWith(1, 5, undefined, undefined, 'System');
        await user.click(header.getByRole('button', { name: 'Đánh dấu đã đọc tất cả' }));
        expect(await header.findByRole('tab', { name: 'Việc cần làm (0)' })).toBeVisible();
        expect(within(bell).getByText('2')).toBeVisible();
    });

    it('hiển thị dải trên dashboard và mở danh sách từ mục cần làm', async () => {
        const user = userEvent.setup();
        renderDashboard();
        const dashboard = within(screen.getByRole('main'));
        await user.click(await dashboard.findByRole('button', { name: 'Mở Lịch chờ xác nhận' }));
        expect(await screen.findByText('Lịch hẹn lễ tân')).toBeVisible();
    });

    it('hiển thị rõ khi hết việc', async () => {
        vi.mocked(notificationApi.getWorkReminders).mockResolvedValue({ success: true, message: '', data: [] });
        renderDashboard();
        expect(await within(screen.getByRole('main')).findByText('Không có việc cần làm')).toBeVisible();
    });
});
