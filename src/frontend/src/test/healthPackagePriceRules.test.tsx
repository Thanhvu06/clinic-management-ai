import { cleanup, fireEvent, render, screen } from '@testing-library/react';
import { ConfigProvider } from 'antd';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import axiosClient from '../api/axiosClient';
import { AdminHealthPackages } from '../pages/admin/AdminHealthPackages';

const dialog = vi.hoisted(() => ({ showAlert: vi.fn(), showConfirm: vi.fn(), showToast: vi.fn() }));
vi.mock('../api/axiosClient', () => ({ default: { get: vi.fn(), post: vi.fn(), put: vi.fn(), delete: vi.fn() } }));
vi.mock('../contexts/DialogContext', () => ({ useDialog: () => dialog }));

const backendPackage = {
    id: 5, code: 'PKG-ADULT', name: 'Gói người lớn', targetAudience: 'Người lớn', description: 'Khám tổng quát định kỳ',
    price: 1500000, imageUrl: null, includedServices: ['Khám nội', 'Xét nghiệm máu'], isActive: true, createdAt: '2026-10-01T00:00:00Z'
};

beforeEach(() => {
    vi.resetAllMocks();
    vi.mocked(axiosClient.get).mockResolvedValue({ success: true, data: { items: [backendPackage], totalItems: 1 } });
});
afterEach(cleanup);

const openCreateForm = async (services = 'Khám nội') => {
    render(<MemoryRouter><ConfigProvider theme={{ token: { motion: false } }}><AdminHealthPackages /></ConfigProvider></MemoryRouter>);
    await screen.findByText('Gói người lớn');
    fireEvent.click(screen.getByRole('button', { name: /Thêm gói khám mới/ }));
    fireEvent.change(screen.getByLabelText('Mã gói (*)'), { target: { value: 'PKG-NEW' } });
    fireEvent.change(screen.getByLabelText('Tên gói khám (*)'), { target: { value: 'Gói mới' } });
    fireEvent.change(screen.getByLabelText('Đối tượng phù hợp (*)'), { target: { value: 'Người lớn' } });
    fireEvent.change(screen.getByLabelText('Mô tả ngắn (*)'), { target: { value: 'Mô tả gói' } });
    fireEvent.change(screen.getByLabelText(/Danh mục dịch vụ bao gồm/), { target: { value: services } });
};

const submit = () => fireEvent.submit(screen.getByRole('button', { name: 'Tạo gói khám' }).closest('form')!);

describe('Admin health package price and services', () => {
    it.each(['', '0', '-1'])('rejects price "%s" without clamping it', async price => {
        await openCreateForm();
        const input = screen.getByLabelText('Giá niêm yết (VNĐ) (*)');
        fireEvent.change(input, { target: { value: price } });
        fireEvent.blur(input);
        submit();

        expect(await screen.findByText('Giá gói khám phải lớn hơn 0 (tối thiểu 0,01 VNĐ).')).toBeInTheDocument();
        expect(input).toHaveValue(price);
        expect(axiosClient.post).not.toHaveBeenCalled();
    });

    it.each(['', '   \n  \n'])('requires at least one included service', async services => {
        await openCreateForm(services);
        submit();

        expect(await screen.findByText('Gói khám phải có ít nhất 1 dịch vụ bao gồm.')).toBeInTheDocument();
        expect(axiosClient.post).not.toHaveBeenCalled();
    });

    it('shows the server validation message when the backend rejects the package', async () => {
        vi.mocked(axiosClient.post).mockRejectedValue({ status: 422, errorCode: 'INVALID_PACKAGE_PRICE', message: 'Giá gói khám phải lớn hơn 0 (máy chủ).' });
        await openCreateForm();
        submit();

        expect(await screen.findByText('Giá gói khám phải lớn hơn 0 (máy chủ).')).toBeInTheDocument();
        const payload = vi.mocked(axiosClient.post).mock.calls[0][1] as Record<string, unknown>;
        expect(payload.price).toBe(1000000);
        expect(payload.includedServices).toEqual(['Khám nội']);
    });
});
