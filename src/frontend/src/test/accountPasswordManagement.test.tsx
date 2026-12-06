import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { ConfigProvider } from 'antd';
import type { ReactNode } from 'react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import axiosClient from '../api/axiosClient';
import { ChangePasswordModal } from '../components/account/ChangePasswordModal';
import { MainLayout } from '../layouts/MainLayout';
import { PublicLayout } from '../layouts/PublicLayout';
import { ChatProvider } from '../contexts/ChatContext';
import { AdminUsers } from '../pages/admin/AdminUsers';

const mocks = vi.hoisted(() => ({
    login: vi.fn(),
    logout: vi.fn(),
    dialog: { showAlert: vi.fn(), showConfirm: vi.fn(), showToast: vi.fn() },
    user: { userId: 'admin-1', fullName: 'Nguyễn Quản Trị', role: 'Admin' },
}));

vi.mock('../api/axiosClient', () => ({ default: { get: vi.fn(), post: vi.fn(), put: vi.fn(), patch: vi.fn(), delete: vi.fn() } }));
vi.mock('../auth/AuthContext', () => ({
    useAuth: () => ({ user: mocks.user, login: mocks.login, logout: mocks.logout, isAuthenticated: true }),
    useCurrentUserId: () => mocks.user.userId,
}));
vi.mock('../contexts/DialogContext', () => ({ useDialog: () => mocks.dialog }));
vi.mock('../components/RoleCopilotPanel', () => ({ RoleCopilotPanel: () => null }));
vi.mock('../components/common/NotificationBell', () => ({ NotificationBell: () => null }));

const wrap = (node: ReactNode) => <ConfigProvider theme={{ token: { motion: false } }}>{node}</ConfigProvider>;

const renderModal = (onClose = vi.fn()) => {
    render(wrap(<MemoryRouter initialEntries={['/patient/profile']}><Routes>
        <Route path="/patient/profile" element={<ChangePasswordModal open onClose={onClose} />} />
        <Route path="/login" element={<div>Trang đăng nhập</div>} />
    </Routes></MemoryRouter>));
    return onClose;
};

const fill = (current: string, next: string, confirm: string) => {
    fireEvent.change(screen.getByLabelText('Mật khẩu hiện tại'), { target: { value: current } });
    fireEvent.change(screen.getByLabelText('Mật khẩu mới'), { target: { value: next } });
    fireEvent.change(screen.getByLabelText('Xác nhận mật khẩu mới'), { target: { value: confirm } });
};

beforeEach(() => vi.resetAllMocks());
afterEach(cleanup);

describe('Change password form', () => {
    it('lets the user show and hide each password', () => {
        renderModal();
        const input = screen.getByLabelText('Mật khẩu mới');
        expect(input).toHaveAttribute('type', 'password');
        const toggle = input.closest('.ant-input-affix-wrapper')!.querySelector('.ant-input-password-icon')!;
        fireEvent.click(toggle);
        expect(input).toHaveAttribute('type', 'text');
    });

    it.each([
        ['', 'NewPass@456', 'NewPass@456', 'Vui lòng nhập mật khẩu hiện tại.'],
        ['Pass@123', 'short', 'short', 'Mật khẩu mới phải có ít nhất 8 ký tự.'],
        ['Pass@123', 'newpass@456', 'newpass@456', 'Mật khẩu mới phải chứa ít nhất một chữ cái hoa.'],
        ['Pass@123', 'Pass@123', 'Pass@123', 'Mật khẩu mới phải khác mật khẩu hiện tại.'],
        ['Pass@123', 'NewPass@456', 'NewPass@457', 'Mật khẩu xác nhận không khớp với mật khẩu mới.'],
    ])('blocks invalid input (%s → %s) before calling the API', async (current, next, confirm, message) => {
        renderModal();
        fill(current, next, confirm);
        fireEvent.click(screen.getByRole('button', { name: 'Đổi mật khẩu' }));

        expect(await screen.findByText(message)).toBeInTheDocument();
        expect(axiosClient.post).not.toHaveBeenCalled();
    });

    it('shows the server error when the current password is wrong', async () => {
        vi.mocked(axiosClient.post).mockRejectedValue({ status: 422, errorCode: 'INVALID_CURRENT_PASSWORD', message: 'Mật khẩu hiện tại không đúng.' });
        const onClose = renderModal();
        fill('Wrong@999', 'NewPass@456', 'NewPass@456');
        fireEvent.click(screen.getByRole('button', { name: 'Đổi mật khẩu' }));

        expect(await screen.findByText('Mật khẩu hiện tại không đúng.')).toBeInTheDocument();
        expect(onClose).not.toHaveBeenCalled();
        expect(mocks.login).not.toHaveBeenCalled();
    });

    it('disables the form and changes the button text while saving, then keeps the session with the new token', async () => {
        let resolve!: (value: unknown) => void;
        vi.mocked(axiosClient.post).mockReturnValue(new Promise(r => { resolve = r; }) as never);
        const onClose = renderModal();
        fill('Pass@123', 'NewPass@456', 'NewPass@456');
        fireEvent.click(screen.getByRole('button', { name: 'Đổi mật khẩu' }));

        const busy = await screen.findByRole('button', { name: 'Đang đổi mật khẩu...' });
        expect(busy).toBeDisabled();
        expect(screen.getByLabelText('Mật khẩu hiện tại')).toBeDisabled();
        expect(axiosClient.post).toHaveBeenCalledWith('/auth/change-password',
            { currentPassword: 'Pass@123', newPassword: 'NewPass@456', confirmPassword: 'NewPass@456' });

        const user = { userId: 'u1', fullName: 'Người bệnh', role: 'Patient' };
        resolve({ success: true, data: { accessToken: 'new-token', expiresAt: '2026-12-07T00:00:00Z', user } });
        await waitFor(() => expect(mocks.login).toHaveBeenCalledWith('new-token', user));
        expect(onClose).toHaveBeenCalled();
        expect(mocks.dialog.showAlert).toHaveBeenCalledWith(expect.stringContaining('Đổi mật khẩu thành công'), 'Thành công', 'success');
        expect(mocks.logout).not.toHaveBeenCalled();
    });

    it('signs out and goes to the login page when no new session is returned', async () => {
        vi.mocked(axiosClient.post).mockResolvedValue({ success: true, data: null });
        renderModal();
        fill('Pass@123', 'NewPass@456', 'NewPass@456');
        fireEvent.click(screen.getByRole('button', { name: 'Đổi mật khẩu' }));

        expect(await screen.findByText('Trang đăng nhập')).toBeInTheDocument();
        expect(mocks.logout).toHaveBeenCalled();
    });

    it('is reachable from the staff account card for every staff role', async () => {
        for (const role of ['Doctor', 'Receptionist', 'Admin', 'Pharmacist', 'LabSupervisor', 'DiagnosticTechnician']) {
            mocks.user = { ...mocks.user, role };
            const { unmount } = render(wrap(<MemoryRouter initialEntries={['/home']}><Routes>
                <Route element={<MainLayout />}><Route path="/home" element={<div>Nội dung</div>} /></Route>
            </Routes></MemoryRouter>));
            fireEvent.click(screen.getByRole('button', { name: 'Đổi mật khẩu' }));
            expect(await screen.findByRole('dialog', { name: 'Đổi mật khẩu' })).toBeInTheDocument();
            unmount();
        }
    });
});

describe('Patient account menu', () => {
    it('offers Đổi mật khẩu in the patient account dropdown', async () => {
        mocks.user = { userId: 'pat-1', fullName: 'Người bệnh', role: 'Patient' };
        vi.mocked(axiosClient.get).mockResolvedValue({ success: true, data: [] } as never);
        render(wrap(<ChatProvider><MemoryRouter initialEntries={['/']}><Routes>
            <Route element={<PublicLayout />}><Route path="/" element={<div>Trang chủ</div>} /></Route>
        </Routes></MemoryRouter></ChatProvider>));

        fireEvent.click(screen.getByRole('button', { name: /Người bệnh/ }));
        fireEvent.click(screen.getByRole('button', { name: 'Đổi mật khẩu' }));
        expect(await screen.findByLabelText('Mật khẩu hiện tại')).toBeInTheDocument();
    });
});

describe('Admin password reset', () => {
    beforeEach(() => {
        mocks.user = { userId: 'admin-1', fullName: 'Nguyễn Quản Trị', role: 'Admin' };
        vi.mocked(axiosClient.get).mockResolvedValue({ success: true, data: { items: [
            { id: 'admin-1', fullName: 'Nguyễn Quản Trị', email: 'admin@cliniccare.local', phoneNumber: '0900000001', roles: ['Admin'], isActive: true, createdAt: '2026-10-01T00:00:00' },
            { id: 'rec-2', fullName: 'Trần Lễ Tân', email: 'rec@cliniccare.local', phoneNumber: '0900000002', roles: ['Receptionist'], isActive: true, createdAt: '2026-10-01T00:00:00' },
        ], totalItems: 2 } } as never);
    });

    const rowOf = async (name: string) => (await screen.findByText(name)).closest('tr')!;

    it('names the account, warns about signed-out sessions and resets with the new password', async () => {
        vi.mocked(axiosClient.post).mockResolvedValue({ success: true, data: null });
        render(wrap(<MemoryRouter><AdminUsers /></MemoryRouter>));
        fireEvent.click(within(await rowOf('Trần Lễ Tân')).getByRole('button', { name: 'Đặt lại mật khẩu' }));

        const dialog = await screen.findByRole('dialog');
        expect(within(dialog).getByText('Đặt lại mật khẩu', { selector: '.ant-modal-title' })).toBeInTheDocument();
        expect(within(dialog).getByText('Trần Lễ Tân')).toBeInTheDocument();
        expect(within(dialog).getByText(/rec@cliniccare\.local/)).toBeInTheDocument();
        expect(within(dialog).getByText(/mọi phiên đăng nhập của tài khoản này sẽ bị đăng xuất/)).toBeInTheDocument();

        fireEvent.change(within(dialog).getByLabelText('Mật khẩu mới'), { target: { value: 'Reset@789' } });
        fireEvent.change(within(dialog).getByLabelText('Xác nhận mật khẩu mới'), { target: { value: 'Reset@789' } });
        fireEvent.click(within(dialog).getByRole('button', { name: 'Xác nhận đặt lại' }));

        await waitFor(() => expect(axiosClient.post).toHaveBeenCalledWith('/admin/users/rec-2/reset-password',
            { newPassword: 'Reset@789', confirmPassword: 'Reset@789' }));
        expect(mocks.dialog.showAlert).toHaveBeenCalledWith(expect.stringContaining('Trần Lễ Tân'), 'Thành công', 'success');
    }, 20000);

    it('rejects a weak password locally and shows server errors', async () => {
        vi.mocked(axiosClient.post).mockRejectedValue({ status: 422, errorCode: 'INVALID_NEW_PASSWORD', message: 'Mật khẩu phải chứa ít nhất một ký tự đặc biệt.' });
        render(wrap(<MemoryRouter><AdminUsers /></MemoryRouter>));
        fireEvent.click(within(await rowOf('Trần Lễ Tân')).getByRole('button', { name: 'Đặt lại mật khẩu' }));
        const dialog = await screen.findByRole('dialog');
        expect(within(dialog).getByText('Đặt lại mật khẩu', { selector: '.ant-modal-title' })).toBeInTheDocument();

        fireEvent.change(within(dialog).getByLabelText('Mật khẩu mới'), { target: { value: 'weak' } });
        fireEvent.change(within(dialog).getByLabelText('Xác nhận mật khẩu mới'), { target: { value: 'weak' } });
        fireEvent.click(within(dialog).getByRole('button', { name: 'Xác nhận đặt lại' }));
        expect(await within(dialog).findByText('Mật khẩu mới phải có ít nhất 8 ký tự.')).toBeInTheDocument();
        expect(axiosClient.post).not.toHaveBeenCalled();

        fireEvent.change(within(dialog).getByLabelText('Mật khẩu mới'), { target: { value: 'Reset@789' } });
        fireEvent.change(within(dialog).getByLabelText('Xác nhận mật khẩu mới'), { target: { value: 'Reset@789' } });
        fireEvent.click(within(dialog).getByRole('button', { name: 'Xác nhận đặt lại' }));
        expect(await within(dialog).findByText('Mật khẩu phải chứa ít nhất một ký tự đặc biệt.')).toBeInTheDocument();
    }, 20000);

    it('does not offer a reset for the signed-in admin account', async () => {
        render(wrap(<MemoryRouter><AdminUsers /></MemoryRouter>));
        expect(within(await rowOf('Nguyễn Quản Trị')).getByRole('button', { name: 'Đặt lại mật khẩu' })).toBeDisabled();
        expect(within(await rowOf('Trần Lễ Tân')).getByRole('button', { name: 'Đặt lại mật khẩu' })).toBeEnabled();
    });
});
