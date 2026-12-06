import React, { useState } from 'react';
import { Alert, Button, Form, Input, Modal, Typography } from 'antd';
import { accountPasswordApi } from '../../api/accountPasswordApi';
import { getApiErrorMessage } from '../../utils/apiError';
import { PASSWORD_POLICY_HINT, getPasswordPolicyError } from './passwordPolicy';
import styles from './AccountPasswordForm.module.css';

export interface ResetPasswordTarget {
    id: string;
    fullName: string;
    email: string;
}

interface AdminResetPasswordModalProps {
    target: ResetPasswordTarget | null;
    onClose: () => void;
    onDone: (target: ResetPasswordTarget) => void;
}

const EMPTY_FORM = { newPassword: '', confirmPassword: '' };

export const AdminResetPasswordModal: React.FC<AdminResetPasswordModalProps> = ({ target, onClose, onDone }) => {
    const [form, setForm] = useState(EMPTY_FORM);
    const [error, setError] = useState('');
    const [submitting, setSubmitting] = useState(false);

    const close = () => {
        if (submitting) return;
        setForm(EMPTY_FORM);
        setError('');
        onClose();
    };

    const submit = async () => {
        if (!target) return;
        const validationError = getPasswordPolicyError(form.newPassword)
            || (form.newPassword !== form.confirmPassword ? 'Mật khẩu xác nhận không khớp với mật khẩu mới.' : '');
        setError(validationError);
        if (validationError) return;
        setSubmitting(true);
        try {
            await accountPasswordApi.adminResetPassword(target.id, form);
            setForm(EMPTY_FORM);
            onDone(target);
        } catch (err) {
            setError(getApiErrorMessage(err, 'Không thể đặt lại mật khẩu. Vui lòng thử lại.'));
        } finally {
            setSubmitting(false);
        }
    };

    return (
        <Modal title="Đặt lại mật khẩu" open={target !== null} footer={null} destroyOnHidden onCancel={close}
            mask={{ closable: !submitting }} closable={!submitting} keyboard={!submitting}>
            {target && <div className={styles.target}>
                <Typography.Text>Tài khoản: <Typography.Text strong>{target.fullName}</Typography.Text> ({target.email})</Typography.Text>
            </div>}
            <Alert className={styles.formAlert} type="warning" showIcon
                title="Sau khi đặt lại, mọi phiên đăng nhập của tài khoản này sẽ bị đăng xuất. Người dùng phải đăng nhập lại bằng mật khẩu mới." />
            {error && <Alert className={styles.formAlert} type="error" title={error} showIcon />}
            <Form layout="vertical" onFinish={submit} disabled={submitting}>
                <Form.Item label="Mật khẩu mới" htmlFor="resetNewPassword" extra={PASSWORD_POLICY_HINT}>
                    <Input.Password id="resetNewPassword" autoComplete="new-password" value={form.newPassword}
                        onChange={e => setForm({ ...form, newPassword: e.target.value })} />
                </Form.Item>
                <Form.Item label="Xác nhận mật khẩu mới" htmlFor="resetConfirmPassword">
                    <Input.Password id="resetConfirmPassword" autoComplete="new-password" value={form.confirmPassword}
                        onChange={e => setForm({ ...form, confirmPassword: e.target.value })} />
                </Form.Item>
                <div className={styles.formActions}>
                    <Button onClick={close}>Hủy</Button>
                    <Button type="primary" danger htmlType="submit">{submitting ? 'Đang đặt lại...' : 'Xác nhận đặt lại'}</Button>
                </div>
            </Form>
        </Modal>
    );
};
