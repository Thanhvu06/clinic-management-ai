export const PASSWORD_POLICY_HINT = 'Tối thiểu 8 ký tự, gồm chữ hoa, chữ thường, chữ số và ký tự đặc biệt.';

export const getPasswordPolicyError = (password: string): string => {
    if (password.length < 8) return 'Mật khẩu mới phải có ít nhất 8 ký tự.';
    if (!/[A-Z]/.test(password)) return 'Mật khẩu mới phải chứa ít nhất một chữ cái hoa.';
    if (!/[a-z]/.test(password)) return 'Mật khẩu mới phải chứa ít nhất một chữ cái thường.';
    if (!/\d/.test(password)) return 'Mật khẩu mới phải chứa ít nhất một chữ số.';
    if (!/[^A-Za-z0-9]/.test(password)) return 'Mật khẩu mới phải chứa ít nhất một ký tự đặc biệt.';
    return '';
};
