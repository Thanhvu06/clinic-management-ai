import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { expect, it, vi } from 'vitest';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { NotificationBell } from '../components/common/NotificationBell';
import { WorkRemindersProvider } from '../components/notifications/WorkRemindersProvider';

vi.mock('../auth/AuthContext', () => ({
    useAuth: () => ({ isAuthenticated: true, user: { userId: 'doctor', role: 'Doctor' } }),
}));

vi.mock('../api/notificationApi', () => ({
    notificationApi: {
        getUnreadCount: async () => ({ success: true, data: { unreadCount: 0, tasks: 0, appointments: 0, system: 0 } }),
        getMyNotifications: async () => ({ success: true, data: { items: [] } }),
        getWorkReminders: async () => ({
            success: true, data: [{
                key: 'overdueVisits', count: 2, label: 'Lượt khám quá giờ chưa hoàn tất', route: '/doctor/queue?filter=overdue',
                details: [
                    { label: 'Người bệnh Một · LK3101', note: '28/11 09:15', route: '/doctor/visits/51/examination' },
                    { label: 'Người bệnh Hai · LK3102', note: '28/11 10:15', route: '/doctor/visits/52/examination' },
                ],
            }],
        }),
    },
}));

it('counts and lists the same active work in the doctor task tab and pinned card', async () => {
    const user = userEvent.setup();
    render(<MemoryRouter initialEntries={['/doctor']}>
        <WorkRemindersProvider role="Doctor">
            <NotificationBell />
            <Routes><Route path="/doctor/visits/51/examination" element={<h1>Bàn khám lượt 51</h1>} /></Routes>
        </WorkRemindersProvider>
    </MemoryRouter>);
    await user.click(await screen.findByRole('button', { name: 'Thông báo (0 chưa đọc, 2 việc cần làm)' }));
    await user.click(screen.getByRole('tab', { name: 'Việc cần làm (2)' }));
    const panel = within(screen.getByRole('tabpanel', { name: 'Việc cần làm' }));
    expect(panel.getByRole('button', { name: /LK3102/ })).toBeVisible();
    await user.click(panel.getByRole('button', { name: /LK3101/ }));
    expect(screen.getByRole('heading', { name: 'Bàn khám lượt 51' })).toBeVisible();
});
