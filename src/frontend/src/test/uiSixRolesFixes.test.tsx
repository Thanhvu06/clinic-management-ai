import { readFileSync } from 'node:fs';
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { ConfigProvider } from 'antd';
import type { ReactNode } from 'react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import axiosClient from '../api/axiosClient';
import { notificationApi } from '../api/notificationApi';
import { InvoiceReceiptModal } from '../components/billing/InvoiceReceiptModal';
import { NotificationBell } from '../components/common/NotificationBell';
import { DialogProvider } from '../contexts/DialogContext';
import { AdminDashboard } from '../pages/admin/AdminDashboard';
import { AdminHealthPackages } from '../pages/admin/AdminHealthPackages';
import { NotificationsPage } from '../pages/common/NotificationsPage';
import { PatientAppointments } from '../pages/patient/PatientAppointments';
import { PharmacyBatches } from '../pages/pharmacy/PharmacyBatches';
import { DoctorDetail } from '../pages/public/DoctorDetail';
import { formatFreeSlotCount, getDoctorDayStatus } from '../pages/public/doctorScheduleLabels';
import { ReceptionAppointments } from '../pages/reception/ReceptionAppointments';
import { Register } from '../pages/Register';
import { InvoiceStatus, type InvoiceDetailDto } from '../types';
import { NotificationType } from '../types/notification';
import type { MedicineBatch } from '../types/pharmacyBatch';
import { getAuditActionLabel, getAuditEntityLabel } from '../utils/auditLogLabels';
import { formatNotificationMessage } from '../utils/notificationLabels';
import { enterDate } from './dateFieldInput';
import '../theme/browserCompat';

vi.mock('../api/axiosClient', () => ({
    default: { get: vi.fn(), post: vi.fn(), put: vi.fn(), patch: vi.fn(), delete: vi.fn() },
}));
vi.mock('../api/patientVisitApi', () => ({
    patientVisitApi: { receptionCheckInAppointment: vi.fn(), getCheckInTicket: vi.fn() },
}));
vi.mock('../api/organizationApi', () => ({
    organizationApi: { getMyFacilities: vi.fn(), getDepartments: vi.fn() },
}));
vi.mock('../api/notificationApi', () => ({
    notificationApi: {
        getMyNotifications: vi.fn(),
        getUnreadCount: vi.fn(),
        markAsRead: vi.fn(),
        markAllAsRead: vi.fn(),
    },
}));
vi.mock('../auth/AuthContext', () => ({
    useAuth: () => ({
        isAuthenticated: true,
        user: { id: 'user-1', userId: 'user-1', fullName: 'Người dùng thử', role: 'Patient' },
        logout: vi.fn(),
    }),
}));

const get = vi.mocked(axiosClient.get);
const post = vi.mocked(axiosClient.post);
const ok = <T,>(data: T) => ({ success: true, message: '', data });

const wrap = (ui: ReactNode, initialEntry = '/') =>
    render(
        <ConfigProvider theme={{ token: { motion: false } }}>
            <DialogProvider>
                <MemoryRouter initialEntries={[initialEntry]}>{ui}</MemoryRouter>
            </DialogProvider>
        </ConfigProvider>
    );

beforeEach(() => {
    vi.resetAllMocks();
});

afterEach(() => {
    cleanup();
    vi.useRealTimers();
    vi.restoreAllMocks();
});

describe('1. ReceptionAppointments pagination, search reset and NoShow filter', () => {
    const makeRow = (id: number, status = 'Confirmed') => ({
        id,
        appointmentCode: `LH00${id}`,
        patientId: id,
        patientName: `Bệnh nhân ${id}`,
        patientPhone: '0901234567',
        doctorId: 1,
        doctorName: 'BS. Nguyễn Minh Khải',
        specialtyId: 1,
        specialtyName: 'Nội tổng quát',
        appointmentDate: '2027-01-05',
        startTime: '08:00:00',
        endTime: '08:30:00',
        reason: 'Khám tổng quát',
        status,
        facilityId: 1,
        facilityName: 'Cơ sở 1',
    });

    it('paginates to page 2, filters by NoShow from page 2, and resets search to page 1 from page 2', async () => {
        get.mockImplementation(async (url: string) => {
            const params = new URLSearchParams(url.split('?')[1] ?? '');
            const p = Number(params.get('page') || 1);
            return ok({ items: [makeRow(p * 10 + 1)], totalItems: 76 }) as never;
        });

        wrap(<ReceptionAppointments />, '/reception/appointments');
        expect(await screen.findByText('LH0011')).toBeInTheDocument();
        expect(screen.getByText('Tổng cộng: 76 lịch hẹn')).toBeInTheDocument();

        fireEvent.click(screen.getByRole('button', { name: 'Sau' }));
        expect(await screen.findByText('LH0021')).toBeInTheDocument();
        expect(get).toHaveBeenLastCalledWith('/reception/appointments?page=2&pageSize=10');

        fireEvent.mouseDown(screen.getByRole('combobox'));
        fireEvent.click(await screen.findByText('Vắng mặt'));
        await waitFor(() =>
            expect(get).toHaveBeenLastCalledWith('/reception/appointments?page=1&pageSize=10&status=NoShow')
        );

        fireEvent.click(screen.getByRole('button', { name: 'Sau' }));
        await waitFor(() =>
            expect(get).toHaveBeenLastCalledWith('/reception/appointments?page=2&pageSize=10&status=NoShow')
        );

        get.mockClear();
        fireEvent.change(screen.getByPlaceholderText('Tìm theo mã lịch, tên, SĐT...'), { target: { value: 'LH0039' } });
        fireEvent.click(screen.getByRole('button', { name: 'Tìm' }));
        await waitFor(() => expect(get).toHaveBeenCalledTimes(1));
        expect(get).toHaveBeenLastCalledWith('/reception/appointments?page=1&pageSize=10&search=LH0039&status=NoShow');
    }, 15000);
});

describe('2. InvoiceReceiptModal mobile stacked item blocks and print preservation', () => {
    const invoice: InvoiceDetailDto = {
        id: 10,
        invoiceCode: 'HD0010',
        patientId: 1,
        patientName: 'Nguyễn Đình Thành',
        patientPhone: '0900000004',
        sourceType: 1,
        sourceTypeName: 'Lượt khám',
        status: InvoiceStatus.Paid,
        statusName: 'Đã thanh toán',
        subtotal: 2800000,
        totalAmount: 2800000,
        createdAtUtc: '2026-12-26T01:56:00Z',
        items: [{
            id: 1,
            invoiceId: 10,
            itemCode: 'PKG02',
            description: 'Gói tầm soát tim mạch',
            quantity: 1,
            unitPrice: 2800000,
            lineTotal: 2800000,
            referenceType: 'HealthPackage',
            referenceId: 2,
        }],
        payments: [],
    };

    it('renders label attributes on every line-item cell and scopes stacked card layout to narrow screens only', () => {
        render(<InvoiceReceiptModal isOpen invoice={invoice} onClose={vi.fn()} />);
        const row = screen.getByText('Gói tầm soát tim mạch').closest('tr')!;
        const cells = within(row).getAllByRole('cell');
        expect(cells.map(cell => cell.getAttribute('data-label'))).toEqual([
            'STT',
            'Mô tả khoản mục',
            'SL',
            'Đơn giá',
            'Thành tiền',
        ]);
        const css = readFileSync('src/components/billing/InvoiceReceiptModal.module.css', 'utf8');
        expect(css).toMatch(/@media\s+screen\s+and\s+\(max-width:\s*767px\)[\s\S]*\.itemsTable\s+td\[data-label\]::before/);
        expect(css).toMatch(/@media\s+print\s*\{/);
    });
});

describe('3. AdminDashboard mobile stacking and leave time wrapping', () => {
    it('enables stackOnMobile on recent activity table and keeps leave time wrappable', async () => {
        get.mockImplementation(async (url: string) => {
            if (url.startsWith('/admin/stats')) return ok({ totalAppointmentsToday: 1, totalPatients: 1, totalDoctors: 1, lowStockMedicinesCount: 0 }) as never;
            if (url.startsWith('/admin/leave-requests')) {
                return ok({ items: [{ id: 1, doctorName: 'Nguyễn Minh Khải', startDateTime: '2027-01-04T08:00:00', endDateTime: '2027-01-04T17:00:00', reason: 'Nghỉ' }] }) as never;
            }
            if (url.startsWith('/admin/audit-logs')) {
                return ok({ items: [{ id: 2, userFullName: 'Hệ thống', action: 'CreateClinicClosedDay', entityName: 'ClinicClosedDay', description: 'Thêm ngày nghỉ bù', createdAt: '2027-01-02T04:00:00Z' }] }) as never;
            }
            return ok({ items: [] }) as never;
        });

        wrap(<AdminDashboard />, '/admin');
        const descCell = (await screen.findByText('Thêm ngày nghỉ bù')).closest('td')!;
        expect(descCell).toHaveAttribute('data-label', 'Mô tả');
        expect(screen.getByText('Thêm ngày nghỉ phòng khám')).toBeInTheDocument();
        expect(screen.getByText('Ngày nghỉ phòng khám')).toBeInTheDocument();
    });
});

describe('4. DoctorDetail 14-day schedule statuses (Nghỉ, Không có ca, Hết chỗ)', () => {
    it('keeps formatFreeSlotCount(0) returning Hết chỗ and distinguishes closed, no-shift, and full days', () => {
        expect(formatFreeSlotCount(0)).toBe('Hết chỗ');
        expect(formatFreeSlotCount(3)).toBe('3 giờ trống');
        const closedDays = new Map([['2027-01-04', 'Nghỉ bù Tết Dương lịch']]);
        expect(getDoctorDayStatus({ date: '2027-01-03', hasWorkSchedule: false, availableSlots: [] }, { closedDays, sundayClosed: true }).label).toBe('Nghỉ');
        expect(getDoctorDayStatus({ date: '2027-01-04', hasWorkSchedule: true, availableSlots: [] }, { closedDays, sundayClosed: true }).label).toBe('Nghỉ');
        expect(getDoctorDayStatus({ date: '2027-01-06', hasWorkSchedule: false, availableSlots: [] }, { closedDays, sundayClosed: true }).label).toBe('Không có ca');
        expect(getDoctorDayStatus({ date: '2027-01-02', hasWorkSchedule: true, availableSlots: [] }, { closedDays, sundayClosed: true }).label).toBe('Hết chỗ');
    });

    it('renders Nghỉ for Sunday and clinic closed day, Không có ca when doctor has no shift, and Hết chỗ when booked full', async () => {
        get.mockImplementation(async (url: string) => {
            if (url === '/doctors/1') return ok({ id: 1, fullName: 'Nguyễn Minh Khải', academicTitle: 'BS.CKI', experienceYears: 12 }) as never;
            if (url === '/doctors/1/specialties') return ok([{ id: 1, specialtyName: 'Nội tổng quát', specialtyCode: 'NTQ' }]) as never;
            if (url === '/clinic-closed-days') return ok([{ closedDate: '2027-01-04', reason: 'Nghỉ bù Tết Dương lịch' }]) as never;
            if (url === '/locations') return ok([{ id: 1, name: 'Cơ sở 1', openingHours: 'Thứ 2 – Thứ 6: 08:00–17:00 · Chủ nhật nghỉ', upcomingClosedDays: [] }]) as never;
            if (url === '/doctors/1/availability') {
                return ok({
                    doctorId: 1,
                    doctorName: 'Nguyễn Minh Khải',
                    specialtyName: 'Nội tổng quát',
                    days: [
                        { date: '2027-01-02', dayOfWeek: 'Saturday', hasWorkSchedule: true, scheduleBlocks: [{ startTime: '08:00:00', endTime: '11:30:00' }], availableSlots: [] },
                        { date: '2027-01-03', dayOfWeek: 'Sunday', hasWorkSchedule: false, scheduleBlocks: [], availableSlots: [] },
                        { date: '2027-01-04', dayOfWeek: 'Monday', hasWorkSchedule: true, scheduleBlocks: [{ startTime: '08:00:00', endTime: '11:30:00' }], availableSlots: [] },
                        { date: '2027-01-05', dayOfWeek: 'Tuesday', hasWorkSchedule: true, scheduleBlocks: [{ startTime: '08:00:00', endTime: '11:30:00' }], availableSlots: [{ slotId: 1, startTime: '09:30:00', endTime: '10:00:00' }] },
                        { date: '2027-01-06', dayOfWeek: 'Wednesday', hasWorkSchedule: false, scheduleBlocks: [], availableSlots: [] },
                    ],
                }) as never;
            }
            return ok([]) as never;
        });

        wrap(
            <Routes><Route path="/doctors/:id" element={<DoctorDetail />} /></Routes>,
            '/doctors/1'
        );

        const strip = await screen.findByRole('group', { name: 'Chọn ngày khám' });
        const buttons = within(strip).getAllByRole('button');
        expect(buttons.map(btn => btn.textContent)).toEqual([
            'T7 02/01Hết chỗ',
            'CN 03/01Nghỉ',
            'T2 04/01Nghỉ',
            'T3 05/011 giờ trống',
            'T4 06/01Không có ca',
        ]);

        fireEvent.click(buttons[2]);
        expect(screen.getByText('Phòng khám nghỉ ngày 04/01/2027 (Nghỉ bù Tết Dương lịch). Bạn chọn ngày khác nhé.')).toBeInTheDocument();
        fireEvent.click(buttons[4]);
        expect(screen.getByText('Bác sĩ không có ca khám trong ngày này. Bạn chọn ngày khác nhé.')).toBeInTheDocument();
    });
});

describe('5. PatientAppointments reschedule modal nearest available date', () => {
    const sampleAppointment = {
        id: 1,
        appointmentCode: 'LH0047',
        doctorId: 2,
        doctorName: 'BS. Lê Hoàng Nam',
        specialtyId: 3,
        specialtyName: 'Cơ xương khớp',
        appointmentSlotId: 10,
        appointmentDate: '2027-01-02',
        startTime: '09:00:00',
        endTime: '09:30:00',
        reason: 'Đau khớp gối',
        status: 'Confirmed',
    };

    it('defaults to the nearest open date using one range request without showing a red error', async () => {
        vi.useFakeTimers({ toFake: ['Date'] });
        vi.setSystemTime(new Date('2027-01-02T09:00:00+07:00'));

        get.mockImplementation(async (url: string) => {
            if (url.startsWith('/appointments/my')) return ok({ items: [sampleAppointment] }) as never;
            if (url.startsWith('/appointment-change-requests')) return ok({ items: [] }) as never;
            if (url.startsWith('/doctors/2/available-slots')) {
                return ok([
                    { slotId: 50, doctorId: 2, slotDate: '2027-01-05', startTime: '09:00:00', endTime: '09:30:00' },
                    { slotId: 51, doctorId: 2, slotDate: '2027-01-05', startTime: '09:30:00', endTime: '10:00:00' },
                    { slotId: 52, doctorId: 2, slotDate: '2027-01-06', startTime: '08:00:00', endTime: '08:30:00' },
                ]) as never;
            }
            return ok([]) as never;
        });

        wrap(<PatientAppointments />, '/patient/appointments');
        fireEvent.click(await screen.findByRole('button', { name: 'Đổi lịch' }));

        expect(await screen.findByRole('button', { name: '09:00 - 09:30' })).toBeInTheDocument();
        expect(screen.getByRole('button', { name: '09:30 - 10:00' })).toBeInTheDocument();
        expect(screen.queryByRole('button', { name: '08:00 - 08:30' })).not.toBeInTheDocument();
        expect(screen.getByLabelText('Chọn ngày khám mới')).toHaveValue('05/01/2027');
        expect(screen.queryByRole('alert')).not.toBeInTheDocument();
        const slotCalls = get.mock.calls.filter(([url]) => String(url).includes('/available-slots'));
        expect(slotCalls).toHaveLength(1);
        expect(String(slotCalls[0][0])).toContain('fromDate=2027-01-03&toDate=2027-02-03');
    }, 15000);

    it('leaves date empty with plain text hint when no slots exist, and shows red error only after user picks an empty date', async () => {
        vi.useFakeTimers({ toFake: ['Date'] });
        vi.setSystemTime(new Date('2027-01-02T09:00:00+07:00'));

        get.mockImplementation(async (url: string) => {
            if (url.startsWith('/appointments/my')) return ok({ items: [sampleAppointment] }) as never;
            if (url.startsWith('/appointment-change-requests')) return ok({ items: [] }) as never;
            if (url.startsWith('/doctors/2/available-slots')) return ok([]) as never;
            return ok([]) as never;
        });

        wrap(<PatientAppointments />, '/patient/appointments');
        fireEvent.click(await screen.findByRole('button', { name: 'Đổi lịch' }));

        expect(await screen.findByText(/Không tìm thấy lịch trống gần nhất/)).toBeInTheDocument();
        expect(screen.getByLabelText('Chọn ngày khám mới')).toHaveValue('');
        expect(screen.queryByRole('alert')).not.toBeInTheDocument();

        enterDate(screen.getByLabelText('Chọn ngày khám mới'), '2027-01-04');
        expect(await screen.findByRole('alert')).toHaveTextContent('Bác sĩ không có ca khám trống trong ngày này. Vui lòng chọn ngày khác.');
    }, 15000);
});

describe('7. Audit log labels for ClinicClosedDay', () => {
    it('maps CreateClinicClosedDay, DeleteClinicClosedDay, and ClinicClosedDay to Vietnamese labels', () => {
        expect(getAuditActionLabel('CreateClinicClosedDay')).toBe('Thêm ngày nghỉ phòng khám');
        expect(getAuditActionLabel('DeleteClinicClosedDay')).toBe('Xóa ngày nghỉ phòng khám');
        expect(getAuditEntityLabel('ClinicClosedDay')).toBe('Ngày nghỉ phòng khám');
    });
});

describe('8. Cleanup fixes (packages, notifications, register, batches)', () => {
    it('8a. removes sortOrder column, input and payload field from AdminHealthPackages', async () => {
        get.mockResolvedValue(ok({
            items: [{
                id: 1, code: 'PKG01', name: 'Gói tổng quát', targetAudience: 'Người lớn',
                description: 'Khám định kỳ', price: 1000000, includedServices: ['Khám nội'], isActive: true,
            }],
            totalItems: 1,
        }) as never);
        post.mockResolvedValue(ok({ id: 2 }) as never);

        wrap(<AdminHealthPackages />, '/admin/packages');
        await screen.findByText('PKG01');
        expect(screen.queryByRole('columnheader', { name: 'Thứ tự' })).not.toBeInTheDocument();

        fireEvent.click(screen.getByRole('button', { name: /Thêm gói khám mới/ }));
        expect(screen.queryByLabelText('Thứ tự ưu tiên hiển thị')).not.toBeInTheDocument();

        fireEvent.change(screen.getByLabelText('Mã gói (*)'), { target: { value: 'PKG02' } });
        fireEvent.change(screen.getByLabelText('Tên gói khám (*)'), { target: { value: 'Gói tim mạch' } });
        fireEvent.change(screen.getByLabelText('Đối tượng phù hợp (*)'), { target: { value: 'Người lớn' } });
        fireEvent.change(screen.getByLabelText('Mô tả ngắn (*)'), { target: { value: 'Tầm soát' } });
        fireEvent.change(screen.getByLabelText(/Danh mục dịch vụ bao gồm/), { target: { value: 'Siêu âm tim' } });
        fireEvent.click(screen.getByRole('button', { name: 'Tạo gói khám' }));

        await waitFor(() => expect(post).toHaveBeenCalledTimes(1));
        expect(post.mock.calls[0][1]).not.toHaveProperty('sortOrder');
    }, 15000);

    it('8b. strips repeated title prefixes from notification messages and hides identical second lines', async () => {
        expect(formatNotificationMessage('Quá hạn xác nhận', 'Quá hạn xác nhận · Quá hạn xác nhận · LH0060')).toBe('LH0060');
        expect(formatNotificationMessage('Quá hạn xác nhận', 'Quá hạn xác nhận: LH0060.')).toBe('LH0060.');
        expect(formatNotificationMessage('11 lịch hẹn quá hạn xác nhận hôm nay', '11 lịch hẹn quá hạn xác nhận hôm nay')).toBeNull();

        const items = [
            {
                id: 1, type: NotificationType.Appointment, typeName: 'Appointment',
                title: '11 lịch hẹn quá hạn xác nhận hôm nay',
                message: '11 lịch hẹn quá hạn xác nhận hôm nay',
                route: '/reception/appointments', isRead: false, createdAtUtc: '2027-01-02T04:00:00Z',
            },
            {
                id: 2, type: NotificationType.Appointment, typeName: 'Appointment',
                title: 'Quá hạn xác nhận',
                message: 'Quá hạn xác nhận · Quá hạn xác nhận · Nguyễn Văn A · LH0060',
                route: '/reception/appointments', isRead: false, createdAtUtc: '2027-01-02T04:00:00Z',
            },
        ];
        vi.mocked(notificationApi.getMyNotifications).mockResolvedValue(ok({ items, page: 1, pageSize: 15, totalItems: 2, totalPages: 1 }));
        vi.mocked(notificationApi.getUnreadCount).mockResolvedValue(ok({ unreadCount: 2 }));

        wrap(<NotificationsPage />, '/notifications');
        expect(await screen.findAllByText('11 lịch hẹn quá hạn xác nhận hôm nay')).toHaveLength(1);
        expect(screen.getByText('Nguyễn Văn A · LH0060')).toBeInTheDocument();
        expect(screen.queryByText(/Quá hạn xác nhận · Quá hạn xác nhận/)).not.toBeInTheDocument();

        cleanup();
        wrap(<NotificationBell />, '/');
        fireEvent.click(screen.getByRole('button', { name: /Thông báo/i }));
        expect(await screen.findAllByText('11 lịch hẹn quá hạn xác nhận hôm nay')).toHaveLength(1);
        expect(screen.getByText('Nguyễn Văn A · LH0060')).toBeInTheDocument();
    });

    it('8c. displays mandatory password requirements on Register page', () => {
        wrap(<Register />, '/register');
        expect(screen.getByText('Tối thiểu 8 ký tự, gồm chữ hoa, chữ thường, số và ký tự đặc biệt.')).toBeInTheDocument();
        expect(screen.queryByText(/nên có/)).not.toBeInTheDocument();
    });

    it('8d & 8e. displays Đã hết for zero-remaining batch and opens Nhập lô thuốc mới without useForm warning', async () => {
        const errorSpy = vi.spyOn(console, 'error').mockImplementation(() => {});
        const zeroBatch: MedicineBatch = {
            id: 9, medicineId: 1, medicineCode: 'MED01', medicineName: 'Paracetamol', unit: 'viên',
            batchNumber: 'LOT-EMPTY', expiryDate: '2027-02-01', quantityReceived: 10,
            quantityRemaining: 0, daysToExpiry: 30, status: 'Expiring',
        };
        get.mockImplementation(async (url: string) =>
            url === '/medicines/active'
                ? ok([{ id: 1, code: 'MED01', name: 'Paracetamol', unit: 'viên' }]) as never
                : ok({ items: [zeroBatch], totalItems: 1, page: 1, pageSize: 20 }) as never
        );

        wrap(<PharmacyBatches />, '/pharmacy/batches');
        expect(await screen.findByText('LOT-EMPTY')).toBeInTheDocument();
        expect(screen.getByText('Đã hết')).toBeInTheDocument();
        expect(screen.queryByText('Sắp hết hạn')).not.toBeInTheDocument();

        fireEvent.click(screen.getByRole('button', { name: 'Nhập lô mới' }));
        const dialog = within(await screen.findByRole('dialog'));
        expect(await dialog.findByLabelText('Thuốc')).toBeInTheDocument();

        const useFormWarnings = errorSpy.mock.calls.filter(args =>
            args.some(arg => String(arg).includes('useForm'))
        );
        expect(useFormWarnings).toHaveLength(0);
    }, 15000);
});
