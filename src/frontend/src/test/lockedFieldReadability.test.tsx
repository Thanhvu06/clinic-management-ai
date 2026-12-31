import { readFileSync } from 'node:fs';
import { cleanup, render, screen } from '@testing-library/react';
import { ConfigProvider } from 'antd';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { CopilotResourceProvider } from '../components/copilot/copilotResourceContext';
import { ClinicalEditor } from '../pages/doctor/ClinicalEditor';
import { DoctorPrescriptionTable } from '../pages/doctor/DoctorPrescriptionTable';
import { TechnicianOrderDetail } from '../pages/technician/TechnicianOrderDetail';
import { colors } from '../theme/tokens';
import type { DiagnosticOrderDto } from '../types';

const mocks = vi.hoisted(() => ({ detail: vi.fn() }));
vi.mock('../api/diagnosticApi', () => ({ diagnosticApi: { getTechnicianOrderById: mocks.detail } }));
vi.mock('../contexts/DialogContext', () => ({ useDialog: () => ({ showAlert: vi.fn(), showToast: vi.fn(), showConfirm: vi.fn() }) }));
afterEach(cleanup);

const order = (status: DiagnosticOrderDto['status']): DiagnosticOrderDto => ({
    id: 1, appointmentId: 10, appointmentCode: 'LH0001', orderCode: 'CL0180', patientId: 2,
    patientName: 'Đặng Văn Toàn', patientPhone: '0983000006', patientGender: 'Male', patientAge: 44,
    orderingDoctorId: 5, orderingDoctorName: 'BS. Lê Minh', specialtyName: 'Nội khoa', clinicalIndication: 'Đau ngực',
    status, orderedAtUtc: '2026-10-12T01:15:00Z', startedAtUtc: '2026-10-12T01:30:00Z', completedAtUtc: '2026-10-12T02:00:00Z', rowVersion: 'v1',
    items: [{ id: 102, diagnosticOrderId: 1, diagnosticServiceId: 2, serviceCode: 'ECG', serviceName: 'Điện tâm đồ', category: 'Other', status,
        result: status === 'Completed' ? { id: 1, diagnosticOrderItemId: 102, resultText: 'Nhịp xoang đều', conclusion: '', referenceRange: '', unit: '',
            resultedByUserName: 'Nguyễn Thị Ánh', resultedAtUtc: '2026-10-12T02:00:00Z' } as never : null }],
});
const mount = (status: DiagnosticOrderDto['status']) => {
    mocks.detail.mockResolvedValue({ success: true, message: '', data: order(status) });
    render(<ConfigProvider theme={{ token: { motion: false } }}><CopilotResourceProvider><MemoryRouter initialEntries={['/diagnostics/orders/1']}>
        <Routes><Route path="/diagnostics/orders/:id" element={<TechnicianOrderDetail />} /></Routes>
    </MemoryRouter></CopilotResourceProvider></ConfigProvider>);
};

const channels = (color: string) => color.startsWith('#') ? [1, 3, 5].map(index => Number.parseInt(color.slice(index, index + 2), 16)) : color.match(/\d+/g)!.slice(0, 3).map(Number);
const luminance = (color: string) => channels(color).map(value => value / 255)
    .map(unit => unit <= 0.03928 ? unit / 12.92 : ((unit + 0.055) / 1.055) ** 2.4)
    .reduce((sum, value, index) => sum + value * [0.2126, 0.7152, 0.0722][index], 0);
const contrastOn = (background: number, color: string) => (background + 0.05) / (luminance(color) + 0.05);

describe('Ô bị khóa', () => {
    it('keeps saved results and says when a completed order left a field empty', async () => {
        mount('Completed');
        expect(await screen.findByLabelText(/Kết quả chi tiết/)).toHaveValue('Nhịp xoang đều');
        for (const label of ['Kết luận / Đánh giá', 'Chỉ số bình thường', 'Đơn vị tính']) {
            expect(screen.getByLabelText(label)).toBeDisabled();
            expect(screen.getByLabelText(label)).toHaveAttribute('placeholder', 'Không ghi nhận');
        }
        expect(screen.queryByPlaceholderText(/^VD:/)).not.toBeInTheDocument();
    });

    it('keeps the examples while results are being entered', async () => {
        mount('InProgress');
        expect(await screen.findByPlaceholderText('VD: 70 - 100 mg/dL')).toBeEnabled();
        expect(screen.queryByPlaceholderText('Không ghi nhận')).not.toBeInTheDocument();
    });

    it('drops the examples in a locked prescription', () => {
        const table = <DoctorPrescriptionTable dangerMedicineIds={new Set()} setPrescriptionItems={vi.fn()}
            prescriptionItems={[{ medicineId: 1, medicineName: 'Paracetamol', quantity: 1, dosage: '', frequency: '', durationDays: 1, instructions: '' } as never]} />;
        const { rerender } = render(<ClinicalEditor readOnly>{table}</ClinicalEditor>);
        expect(screen.getAllByPlaceholderText('Không ghi nhận')).toHaveLength(3);
        rerender(<ClinicalEditor readOnly={false}>{table}</ClinicalEditor>);
        expect(screen.getByPlaceholderText('Ngày 2 lần')).toBeInTheDocument();
    });

    it('draws locked values darker and heavier than hints, both readable on the grey field', () => {
        const css = readFileSync('src/index.css', 'utf8');
        const rule = (selector: string) => css.slice(css.indexOf('{', css.indexOf(selector)), css.indexOf('}', css.indexOf(selector)));
        expect(rule('.ant-input[disabled][disabled]')).toMatch(/color: var\(--cc-color-text-dark\);\s*font-weight: 500/);
        expect(rule('.ant-input[disabled]::placeholder')).toMatch(/color: var\(--cc-color-text-secondary\);\s*font-weight: 400/);
        const lockedBackground = luminance('#f5f5f5');
        expect(contrastOn(lockedBackground, colors.textDark)).toBeGreaterThanOrEqual(4.5);
        expect(contrastOn(lockedBackground, colors.textSecondary)).toBeGreaterThanOrEqual(4.5);
        expect(contrastOn(lockedBackground, colors.textDark)).toBeGreaterThan(contrastOn(lockedBackground, colors.textSecondary));
    });
});
