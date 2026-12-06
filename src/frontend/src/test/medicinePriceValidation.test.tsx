import { cleanup, fireEvent, render, screen, within } from '@testing-library/react';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import axiosClient from '../api/axiosClient';
import { AdminMedicines } from '../pages/admin/AdminMedicines';

vi.mock('../api/axiosClient', () => ({ default: { get: vi.fn(), post: vi.fn(), put: vi.fn() } }));
vi.mock('../contexts/DialogContext', () => ({ useDialog: () => ({ showAlert: vi.fn() }) }));

beforeEach(() => {
    vi.mocked(axiosClient.get).mockImplementation(async url => ({
        success: true,
        data: String(url).includes('medicine-categories') ? [] : {
            items: [{ id: 1, code: 'MED1', name: 'Thuốc mẫu', unit: 'Viên', unitPrice: 5000, isActive: true }],
            totalItems: 1,
        },
    }));
});

afterEach(() => { cleanup(); vi.resetAllMocks(); });

it.each(['create', 'edit'])('shows a price error and preserves negative or zero input on %s', async mode => {
    render(<AdminMedicines />);
    await screen.findByText('Thuốc mẫu');
    fireEvent.click(screen.getByRole('button', { name: mode === 'create' ? 'Thêm thuốc mới' : 'Sửa' }));
    const modal = within(screen.getByRole('dialog'));

    if (mode === 'create') {
        fireEvent.change(modal.getByLabelText('Mã thuốc (*)'), { target: { value: 'NEW100' } });
        fireEvent.change(modal.getByLabelText('Tên thuốc (*)'), { target: { value: 'Thuốc mới' } });
    }
    const priceInput = modal.getByLabelText('Đơn giá bán (VNĐ)');
    const save = modal.getByRole('button', { name: mode === 'create' ? 'Thêm thuốc' : 'Lưu thay đổi' });

    for (const invalid of ['-5000', '0', '']) {
        fireEvent.change(priceInput, { target: { value: invalid } });
        fireEvent.blur(priceInput);
        expect(priceInput).toHaveValue(invalid);
        fireEvent.click(save);
        expect(await modal.findByText(/Đơn giá bán phải lớn hơn 0/)).toBeInTheDocument();
        expect(priceInput).toHaveAttribute('aria-invalid', 'true');
    }

    expect(axiosClient.post).not.toHaveBeenCalled();
    expect(axiosClient.put).not.toHaveBeenCalled();
});
