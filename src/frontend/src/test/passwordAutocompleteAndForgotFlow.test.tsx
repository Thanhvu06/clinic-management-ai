import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { ConfigProvider } from 'antd';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import axiosClient from '../api/axiosClient';
import { ForgotPasswordModal } from '../components/ForgotPasswordModal';
import { ChangePasswordModal } from '../components/account/ChangePasswordModal';
import { AdminResetPasswordModal } from '../components/account/AdminResetPasswordModal';

vi.mock('../api/axiosClient', () => ({ default: { post: vi.fn() } }));
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ login: vi.fn(), logout: vi.fn() }) }));
vi.mock('../contexts/DialogContext', () => ({ useDialog: () => ({ showAlert: vi.fn() }) }));

// Ant Design modals read breakpoints, which jsdom does not provide.
window.matchMedia ??= ((query: string) => ({ matches: false, media: query, onchange: null, addListener: () => {}, removeListener: () => {},
    addEventListener: () => {}, removeEventListener: () => {}, dispatchEvent: () => false })) as typeof window.matchMedia;

const RECORDED = 'Nếu email tồn tại, yêu cầu đã được ghi nhận. Vui lòng liên hệ quản trị viên hoặc lễ tân để được đặt lại mật khẩu.';

describe('password fields never invite the browser to fill a saved password', () => {
    it('forgot-password reset step marks the token as a one-time code and both passwords as new', () => {
        render(<ForgotPasswordModal isOpen onClose={vi.fn()} />);
        fireEvent.change(screen.getByLabelText(/Địa chỉ Email tài khoản/i), { target: { value: 'patient@cliniccare.vn' } });
        fireEvent.click(screen.getByRole('button', { name: 'Tôi đã có mã xác thực' }));

        expect(screen.getByLabelText(/Mã xác thực \(Token\)/i)).toHaveAttribute('autocomplete', 'one-time-code');
        expect(screen.getByLabelText(/Mật khẩu mới \(tối thiểu 8 ký tự\)/i)).toHaveAttribute('autocomplete', 'new-password');
        expect(screen.getByLabelText(/Xác nhận mật khẩu mới/i)).toHaveAttribute('autocomplete', 'new-password');
    });

    it('change-password marks the current password and the two new passwords', () => {
        render(<ConfigProvider theme={{ token: { motion: false } }}><MemoryRouter><ChangePasswordModal open onClose={vi.fn()} /></MemoryRouter></ConfigProvider>);
        expect(document.getElementById('changeCurrentPassword')).toHaveAttribute('autocomplete', 'current-password');
        expect(document.getElementById('changeNewPassword')).toHaveAttribute('autocomplete', 'new-password');
        expect(document.getElementById('changeConfirmPassword')).toHaveAttribute('autocomplete', 'new-password');
    });

    it('admin reset marks both passwords as new', () => {
        render(<ConfigProvider theme={{ token: { motion: false } }}><AdminResetPasswordModal target={{ id: 'u1', fullName: 'Bệnh nhân A', email: 'a@cliniccare.local' }} onClose={vi.fn()} onDone={vi.fn()} /></ConfigProvider>);
        expect(document.getElementById('resetNewPassword')).toHaveAttribute('autocomplete', 'new-password');
        expect(document.getElementById('resetConfirmPassword')).toHaveAttribute('autocomplete', 'new-password');
    });
});

describe('forgot password guides the user to staff instead of a token step', () => {
    beforeEach(() => vi.clearAllMocks());

    it('records the request, stays on the email step and offers the token step only on request', async () => {
        vi.mocked(axiosClient.post).mockResolvedValueOnce({ success: true, message: 'ignored server wording' });
        render(<ForgotPasswordModal isOpen onClose={vi.fn()} />);
        fireEvent.change(screen.getByLabelText(/Địa chỉ Email tài khoản/i), { target: { value: 'patient@cliniccare.vn' } });
        fireEvent.click(screen.getByRole('button', { name: /Gửi mã đặt lại mật khẩu/i }));

        expect(await screen.findByText(RECORDED)).toBeInTheDocument();
        expect(axiosClient.post).toHaveBeenCalledWith('/auth/forgot-password', { email: 'patient@cliniccare.vn' });
        expect(screen.getByRole('heading', { name: 'Quên mật khẩu' })).toBeInTheDocument();
        expect(screen.queryByLabelText(/Mã xác thực \(Token\)/i)).toBeNull();

        fireEvent.click(screen.getByRole('button', { name: 'Tôi đã có mã xác thực' }));
        expect(screen.getByRole('heading', { name: 'Đặt lại mật khẩu' })).toBeInTheDocument();
        expect(screen.getByLabelText(/Mã xác thực \(Token\)/i)).toHaveValue('');
    });

    it('asks for the email before opening the token step', () => {
        render(<ForgotPasswordModal isOpen onClose={vi.fn()} />);
        fireEvent.click(screen.getByRole('button', { name: 'Tôi đã có mã xác thực' }));
        expect(screen.getByText('Vui lòng nhập địa chỉ email.')).toBeInTheDocument();
        expect(screen.queryByLabelText(/Mã xác thực \(Token\)/i)).toBeNull();
    });

    it('resets with the token from the secondary link using the same API', async () => {
        vi.mocked(axiosClient.post).mockResolvedValueOnce({ success: true, message: 'Đặt lại mật khẩu thành công!' });
        render(<ForgotPasswordModal isOpen onClose={vi.fn()} />);
        fireEvent.change(screen.getByLabelText(/Địa chỉ Email tài khoản/i), { target: { value: ' patient@cliniccare.vn ' } });
        fireEvent.click(screen.getByRole('button', { name: 'Tôi đã có mã xác thực' }));
        fireEvent.change(screen.getByLabelText(/Mã xác thực \(Token\)/i), { target: { value: ' abc ' } });
        fireEvent.change(screen.getByLabelText(/Mật khẩu mới \(tối thiểu 8 ký tự\)/i), { target: { value: 'StrongPass@123' } });
        fireEvent.change(screen.getByLabelText(/Xác nhận mật khẩu mới/i), { target: { value: 'StrongPass@123' } });
        fireEvent.click(screen.getByRole('button', { name: 'Đặt lại mật khẩu' }));

        await waitFor(() => expect(axiosClient.post).toHaveBeenCalledWith('/auth/reset-password',
            { email: 'patient@cliniccare.vn', token: 'abc', newPassword: 'StrongPass@123' }));
    });
});
