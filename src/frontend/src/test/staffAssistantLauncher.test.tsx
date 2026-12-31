import { cleanup, fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, expect, it, vi } from 'vitest';
import { MainLayout } from '../layouts/MainLayout';

vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ user: { userId: 'd1', fullName: 'Lê Minh', role: 'Doctor' }, identityVersion: 1, logout: vi.fn() }) }));
vi.mock('../components/common/NotificationBell', () => ({ NotificationBell: () => null }));
vi.mock('../components/notifications/WorkRemindersProvider', () => ({ WorkRemindersProvider: ({ children }: { children: React.ReactNode }) => children }));
vi.mock('../api/aiCopilotApi', () => ({ getRoleCopilotCatalog: async () => ({ role: 'Doctor', tools: [], readTools: [], actionTools: [] }) }));
vi.mock('../api/aiSuggestionApi', () => ({ getCopilotSuggestions: async () => ({ role: 'Doctor', suggestions: [] }) }));
afterEach(cleanup);

it('opens the staff assistant from the top bar instead of a floating button', async () => {
    render(<MemoryRouter initialEntries={['/doctor']}><Routes><Route element={<MainLayout />}><Route path="/doctor" element={<p>Trang</p>} /></Route></Routes></MemoryRouter>);
    const launcher = await screen.findByRole('button', { name: 'Mở Copilot Bác sĩ' });
    expect(launcher.closest('header')).not.toBeNull();
    fireEvent.click(launcher);
    expect(screen.getByRole('dialog', { name: 'Copilot Bác sĩ' })).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Đóng Copilot' }));
    const again = screen.getByRole('button', { name: 'Mở Copilot Bác sĩ' });
    expect(again.closest('header')).not.toBeNull();
    expect(again).toHaveFocus();
});
