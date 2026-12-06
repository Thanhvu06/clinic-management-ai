import React, { useState } from 'react';
import { Alert, Button, Form, Input, Modal } from 'antd';
import { useNavigate } from 'react-router-dom';
import { accountPasswordApi } from '../../api/accountPasswordApi';
import { useAuth } from '../../auth/AuthContext';
import { useDialog } from '../../contexts/DialogContext';
import { getApiErrorMessage } from '../../utils/apiError';
import { PASSWORD_POLICY_HINT, getPasswordPolicyError } from './passwordPolicy';
import styles from './AccountPasswordForm.module.css';

interface ChangePasswordModalProps {
    open: boolean;
    onClose: () => void;
}

const EMPTY_FORM = { currentPassword: '', newPassword: '', confirmPassword: '' };

export const ChangePasswordModal: React.FC<ChangePasswordModalProps> = ({ open, onClose }) => {
    const { login, logout } = useAuth();
    const { showAlert } = useDialog();
    const navigate = useNavigate();
    const [form, setForm] = useState(EMPTY_FORM);
    const [error, setError] = useState('');
    const [submitting, setSubmitting] = useState(false);

    const close = () => {
        if (submitting) return;
        setForm(EMPTY_FORM);
        setError('');
        onClose();
    };

    const validate = () => {
        if (!form.currentPassword) return 'Vui lòng nhập mật khẩu hiện tại.';
        const policyError = getPasswordPolicyError(form.newPassword);
        if (policyError) return policyError;
        if (form.newPassword === form.currentPassword) return 'Mật khẩu mới phải khác mật khẩu hiện tại.';
        if (form.newPassword !== form.confirmPassword) return 'Mật khẩu xác nhận không khớp với mật khẩu mới.';
        return '';
    };

    const submit = async () => {
        const validationError = validate();
        setError(validationError);
        if (validationError) return;
        setSubmitting(true);
        try {
            const res = await accountPasswordApi.changePassword(form);
            setForm(EMPTY_FORM);
            onClose();
            if (res.data?.accessToken) {
                login(res.data.accessToken, res.data.user);
                showAlert('Đổi mật khẩu thành công. Các phiên đăng nhập khác đã bị đăng xuất.', 'Thành công', 'success');
            } else {
                await logout();
                showAlert('Đổi mật khẩu thành công. Vui lòng đăng nhập lại bằng mật khẩu mới.', 'Thành công', 'success');
                navigate('/login');
            }
        } catch (err) {
            setError(getApiErrorMessage(err, 'Không thể đổi mật khẩu. Vui lòng thử lại.'));
        } finally {
            setSubmitting(false);
        }
    };

    return (
        <Modal title="Đổi mật khẩu" open={open} footer={null} destroyOnHidden onCancel={close}
            mask={{ closable: !submitting }} closable={!submitting} keyboard={!submitting}>
            {error && <Alert className={styles.formAlert} type="error" title={error} showIcon />}
            <Form layout="vertical" onFinish={submit} disabled={submitting}>
                <Form.Item label="Mật khẩu hiện tại" htmlFor="changeCurrentPassword">
                    <Input.Password id="changeCurrentPassword" autoComplete="current-password" value={form.currentPassword}
                        onChange={e => setForm({ ...form, currentPassword: e.target.value })} />
                </Form.Item>
                <Form.Item label="Mật khẩu mới" htmlFor="changeNewPassword" extra={PASSWORD_POLICY_HINT}>
                    <Input.Password id="changeNewPassword" autoComplete="new-password" value={form.newPassword}
                        onChange={e => setForm({ ...form, newPassword: e.target.value })} />
                </Form.Item>
                <Form.Item label="Xác nhận mật khẩu mới" htmlFor="changeConfirmPassword">
                    <Input.Password id="changeConfirmPassword" autoComplete="new-password" value={form.confirmPassword}
                        onChange={e => setForm({ ...form, confirmPassword: e.target.value })} />
                </Form.Item>
                <div className={styles.formActions}>
                    <Button onClick={close}>Hủy</Button>
                    <Button type="primary" htmlType="submit">{submitting ? 'Đang đổi mật khẩu...' : 'Đổi mật khẩu'}</Button>
                </div>
            </Form>
        </Modal>
    );
};
