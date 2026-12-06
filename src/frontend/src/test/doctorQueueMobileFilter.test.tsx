import { readFileSync } from 'node:fs';
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { render, screen, within, fireEvent, cleanup } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { DoctorQueue } from '../pages/doctor/DoctorQueue';
import { DialogProvider } from '../contexts/DialogContext';
import { doctorApi } from '../api/doctorApi';

vi.mock('../api/doctorApi', () => ({
    doctorApi: { getQueue: vi.fn(), checkInAppointment: vi.fn(), startConsultation: vi.fn(), markNoShow: vi.fn() }
}));

const item = (id: number, patientName: string, status: string, isCompletionOverdue = false) => ({
    appointmentId: id, appointmentCode: `LH${id}`, patientId: id, patientName, patientPhone: `09000000${id}`,
    patientGender: 'Male', patientAge: 40, reason: 'Khám', appointmentDate: '2026-12-06', startTime: '08:00',
    endTime: '08:30', status, queueOrder: id, isVitalsRecorded: false, vitalSummaryText: null, chiefComplaint: null,
    isCompletionOverdue,
});

const queue = [
    item(1, 'BN Đã xác nhận', 'Confirmed'),
    item(2, 'BN Chờ khám', 'CheckedIn'),
    item(3, 'BN Đang khám', 'InConsultation', true),
    item(4, 'BN Chờ CLS', 'InDiagnostics'),
    item(5, 'BN Có kết quả', 'ResultsReady'),
    item(6, 'BN Xong', 'Completed'),
    item(7, 'BN Vắng', 'NoShow'),
];

const optionLabels = [/^Tất cả/, /^Quá giờ/, /^Chờ CLS/, /^Có kết quả CLS/, /Vắng mặt/];

function mount() {
    return render(<MemoryRouter><DialogProvider><DoctorQueue /></DialogProvider></MemoryRouter>);
}

describe('DoctorQueue status filter on narrow viewports', () => {
    const originalWidth = window.innerWidth;
    beforeEach(() => {
        vi.clearAllMocks();
        Object.defineProperty(window, 'innerWidth', { configurable: true, value: 360 });
        vi.mocked(doctorApi.getQueue).mockResolvedValue({ success: true, message: '', data: queue } as never);
    });
    afterEach(() => {
        cleanup();
        Object.defineProperty(window, 'innerWidth', { configurable: true, value: originalWidth });
    });

    it('keeps every status option inside a horizontally scrollable container', async () => {
        mount();
        await screen.findByText('BN Vắng');
        const scroller = screen.getByTestId('queue-status-scroll');
        const options = within(scroller).getAllByRole('radio');
        expect(options).toHaveLength(9);
        for (const label of optionLabels) expect(within(scroller).getByText(label)).toBeInTheDocument();

        const stylesheet = new CSSStyleSheet();
        stylesheet.replaceSync(readFileSync('src/pages/doctor/DoctorQueue.module.css', 'utf8'));
        const rule = (Array.from(stylesheet.cssRules) as CSSStyleRule[]).find(r => r.selectorText === '.statusScroll')!;
        expect(rule.style.overflowX).toBe('auto');
        expect(['0', '0px']).toContain(rule.style.minWidth);
        expect(rule.style.maxWidth).toBe('100%');
    });

    it('filters by the options that used to fall off the right edge', async () => {
        mount();
        await screen.findByText('BN Vắng');
        const scroller = screen.getByTestId('queue-status-scroll');

        fireEvent.click(within(scroller).getByText(/Vắng mặt/));
        expect(screen.getByText('BN Vắng')).toBeInTheDocument();
        expect(screen.queryByText('BN Xong')).not.toBeInTheDocument();

        fireEvent.click(within(scroller).getByText(/^Có kết quả CLS/));
        expect(screen.getByText('BN Có kết quả')).toBeInTheDocument();
        expect(screen.queryByText('BN Vắng')).not.toBeInTheDocument();

        fireEvent.click(within(scroller).getByText(/^Quá giờ/));
        expect(screen.getByText('BN Đang khám')).toBeInTheDocument();
        expect(screen.queryByText('BN Có kết quả')).not.toBeInTheDocument();
    });
});
