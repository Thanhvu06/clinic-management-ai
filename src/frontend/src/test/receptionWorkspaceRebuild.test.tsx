import { enterCalendarDate } from './enterCalendarDate';
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { act, render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { ReceptionWorkspace } from '../pages/reception/ReceptionWorkspace';
import { WalkInPatientRegistration } from '../pages/reception/WalkInPatientRegistration';
import { organizationApi } from '../api/organizationApi';
import { patientVisitApi } from '../api/patientVisitApi';
import axiosClient from '../api/axiosClient';
import { DialogProvider } from '../contexts/DialogContext';
import { CopilotResourceProvider, useCopilotResource } from '../components/copilot/copilotResourceContext';

vi.mock('../api/organizationApi', () => ({
    organizationApi: {
        getFacilities: vi.fn(),
        getMyFacilities: vi.fn(),
        getDepartments: vi.fn(),
        getRooms: vi.fn(),
        getStaffAssignments: vi.fn(),
        createStaffAssignment: vi.fn(),
        deleteStaffAssignment: vi.fn(),
    },
}));

vi.mock('../api/patientVisitApi', () => ({
    patientVisitApi: {
        receptionIntake: vi.fn(),
        getDepartmentQueue: vi.fn(),
    },
}));

vi.mock('../api/mpiApi', () => ({
    mpiApi: {
        searchPatients: vi.fn(),
        getPatientById: vi.fn(),
    },
}));

vi.mock('../api/axiosClient', () => ({
    default: {
        get: vi.fn(),
        post: vi.fn(),
    },
}));

const mockFacilities = [
    { id: 1, code: 'FAC-01', name: 'Phòng khám đa khoa ClinicCare AI – Thủ Dầu Một', address: 'Số 20 Trần Văn Ơn, Thủ Dầu Một', isActive: true },
    { id: 2, code: 'FAC-02', name: 'Cơ sở Quận 7 - Nam Sài Gòn', address: '456 Nguyễn Lương Bằng', isActive: true },
];

const mockAppointments = [
    {
        id: 101,
        appointmentCode: 'APT-101',
        patientId: 1,
        patientName: 'Nguyễn Văn An',
        patientPhone: '0901234567',
        medicalRecordNumber: 'BN-2026-000001',
        nationalId: '079199000111',
        doctorId: 10,
        doctorName: 'BS. Lê Trọng Nghĩa',
        specialtyId: 2,
        specialtyName: 'Tim mạch',
        appointmentDate: new Date().toISOString().split('T')[0],
        startTime: '08:30',
        endTime: '09:00',
        reason: 'Khám kiểm tra huyết áp',
        status: 'Confirmed',
    },
    {
        id: 102,
        appointmentCode: 'APT-102',
        patientId: 2,
        patientName: 'Trần Thị Bình',
        patientPhone: '0902345678',
        medicalRecordNumber: 'BN-2026-000002',
        nationalId: '079199000222',
        doctorId: 10,
        doctorName: 'BS. Lê Trọng Nghĩa',
        specialtyId: 2,
        specialtyName: 'Tim mạch',
        appointmentDate: new Date().toISOString().split('T')[0],
        startTime: '09:00',
        endTime: '09:30',
        reason: 'Tái khám định kỳ',
        status: 'Completed',
    }
];

function CopilotSelectionProbe() {
    const { selection } = useCopilotResource();
    return <output data-testid="copilot-selection">{selection?.context.appointmentId ?? ''}</output>;
}

describe('Reception Workspace Rebuild', () => {
    beforeEach(() => {
        vi.clearAllMocks();

        vi.mocked(organizationApi.getFacilities).mockResolvedValue({
            success: true,
            data: mockFacilities,
        } as any);

        vi.mocked(organizationApi.getMyFacilities).mockResolvedValue({
            success: true,
            data: mockFacilities,
        } as any);

        vi.mocked(organizationApi.getDepartments).mockResolvedValue({
            success: true,
            data: [
                { id: 10, code: 'K01', name: 'Khoa Nội Tổng Quát', facilityId: 1, isActive: true },
            ],
        } as any);

        vi.mocked(organizationApi.getRooms).mockResolvedValue({
            success: true,
            data: [
                { id: 101, roomNumber: 'P101', name: 'Phòng 101', departmentId: 10, isActive: true },
            ],
        } as any);

        vi.mocked(axiosClient.get).mockImplementation((url: string) => {
            if (url.includes('/reception/appointments')) {
                return Promise.resolve({
                    success: true,
                    data: {
                        items: mockAppointments,
                        totalCount: 2,
                        pageNumber: 1,
                        pageSize: 20,
                        totalPages: 1,
                    },
                } as any);
            }
            if (url.includes('/reception/stats')) {
                return Promise.resolve({
                    success: true,
                    data: {
                        appointmentsToday: 14,
                        pendingAppointmentsToday: 3,
                        confirmedAppointmentsToday: 5,
                        completedAppointmentsToday: 6,
                    },
                } as any);
            }
            if (url.includes('/doctors')) {
                return Promise.resolve({
                    success: true,
                    data: [
                        { id: 10, fullName: 'BS. Lê Trọng Nghĩa', specialtyName: 'Tim mạch' }
                    ]
                } as any);
            }
            return Promise.resolve({ success: true, data: [] } as any);
        });
    });

    it('renders workspace topbar, facility selector, metric cards and appointment table', async () => {
        render(
            <MemoryRouter>
                <DialogProvider>
                    <ReceptionWorkspace />
                </DialogProvider>
            </MemoryRouter>
        );

        // Header
        expect(screen.getByRole('heading', { name: /Bàn Làm Việc Lễ Tân/i })).toBeInTheDocument();

        // Facilities loaded
        await waitFor(() => {
            expect(organizationApi.getMyFacilities).toHaveBeenCalled();
        });

        // Metric cards rendered
        await waitFor(() => {
            expect(screen.getByText('Lịch khám hôm nay')).toBeInTheDocument();
            expect(screen.getByText('Đã xác nhận hôm nay')).toBeInTheDocument();
            expect(screen.getByText('Đã khám xong hôm nay')).toBeInTheDocument();
        });

        // Action panel quick links
        expect(screen.getByRole('button', { name: 'Tiếp nhận người bệnh' })).toBeInTheDocument();
        expect(screen.getByRole('button', { name: 'Thu ngân' })).toBeInTheDocument();
        expect(screen.getByRole('button', { name: 'Gói khám' })).toBeInTheDocument();

        // Appointment table items
        await waitFor(() => {
            expect(screen.getByText('Nguyễn Văn An')).toBeInTheDocument();
            expect(screen.getByText('Trần Thị Bình')).toBeInTheDocument();
            expect(screen.getByText(/BN-2026-000001/)).toBeInTheDocument();
        });
    }, 15000);

    it('selects the appointment from the rendered worklist row for Copilot', async () => {
        const originalGet = vi.mocked(axiosClient.get).getMockImplementation()!;
        let releaseFacilityRows!: () => void;
        const facilityRows = new Promise<void>(resolve => { releaseFacilityRows = resolve; });
        vi.mocked(axiosClient.get).mockImplementation(async (url: string) => {
            if (url.includes('/reception/appointments') && url.includes('facilityId=1')) await facilityRows;
            return originalGet(url);
        });
        render(
            <MemoryRouter>
                <DialogProvider>
                    <CopilotResourceProvider>
                        <CopilotSelectionProbe />
                        <ReceptionWorkspace />
                    </CopilotResourceProvider>
                </DialogProvider>
            </MemoryRouter>
        );

        // Initial unscoped rows can render before facility selection clears Copilot.
        await waitFor(() => expect(vi.mocked(axiosClient.get).mock.calls.some(([url]) =>
            url.includes('/reception/appointments') && url.includes('facilityId=1'))).toBe(true));
        await act(async () => { releaseFacilityRows(); });
        await waitFor(() => expect(screen.getAllByRole('button', { name: 'Hỏi trợ lý' }).length).toBe(2));
        fireEvent.click(screen.getAllByRole('button', { name: 'Hỏi trợ lý' })[0]);
        await waitFor(() => expect(screen.getByTestId('copilot-selection')).toHaveTextContent('101'));
    }, 15000);

    it('confirms a pending appointment from its worklist row and shows a toast', async () => {
        const defaultGet = vi.mocked(axiosClient.get).getMockImplementation()!;
        let status = 'Pending';
        vi.mocked(axiosClient.get).mockImplementation(async (url, config) => url.includes('/reception/appointments')
            ? {success: true, data: {items: [{...mockAppointments[0], status}], totalCount: 1, totalPages: 1}}
            : defaultGet(url, config));
        vi.mocked(axiosClient.post).mockImplementation(async () => {
            status = 'Confirmed';
            return {success: true};
        });
        render(<MemoryRouter><DialogProvider><CopilotResourceProvider><ReceptionWorkspace />
        </CopilotResourceProvider></DialogProvider></MemoryRouter>);
        fireEvent.click(await screen.findByRole('button', {name: /Chờ xác nhận/}));
        const row = await screen.findByRole('row', {name: /APT-101/});
        fireEvent.click(await within(row).findByRole('button', {name: 'Xác nhận'}));
        const dialog = await screen.findByRole('dialog');
        fireEvent.click(within(dialog).getByRole('button', {name: 'Xác nhận'}));
        expect(axiosClient.post).toHaveBeenCalledWith('/reception/appointments/101/confirm', {});
        expect(await screen.findByText('Đã xác nhận lịch hẹn.')).toBeVisible();
        expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    });

    it('filters worklist by appointment tabs', async () => {
        render(
            <MemoryRouter>
                <DialogProvider>
                    <ReceptionWorkspace />
                </DialogProvider>
            </MemoryRouter>
        );

        // Check tabs exist
        const upcomingTab = screen.getByRole('button', { name: /Sắp tới/i });
        const historyTab = screen.getByRole('button', { name: /Lịch sử/i });

        expect(upcomingTab).toBeInTheDocument();
        expect(historyTab).toBeInTheDocument();

        // Click upcoming tab
        fireEvent.click(upcomingTab);

        await waitFor(() => {
            expect(axiosClient.get).toHaveBeenCalledWith(
                expect.stringContaining('tab=upcoming')
            );
        });
    });

    it('supports 3-step walk-in intake flow with idempotency key and emergency contact fallback', async () => {
        vi.mocked(patientVisitApi.receptionIntake).mockResolvedValue({
            success: true,
            data: {
                visitId: 501,
                visitCode: 'VIS-20260914-0001',
                queueNumber: 1,
                queueDisplay: '01',
                patientId: 99,
                patientName: 'Bé Nguyễn Cún',
                medicalRecordNumber: 'BN-2026-000099',
                phoneNumber: '0988112233',
                facilityId: 1,
                facilityName: 'Phòng khám đa khoa ClinicCare AI – Thủ Dầu Một',
                departmentId: 10,
                departmentName: 'Khoa Nội Tổng Quát',
                roomId: 101,
                roomNumber: 'P101',
                assignedDoctorId: 10,
                doctorName: 'BS. Lê Trọng Nghĩa',
                checkedInAtUtc: new Date().toISOString(),
                receptionistName: 'Lễ tân',
                status: 'WaitingForDoctor',
                priority: 'Normal',
                arrivalType: 'WalkIn',
            },
        } as any);

        const { container } = render(
            <MemoryRouter>
                <DialogProvider>
                    <WalkInPatientRegistration />
                </DialogProvider>
            </MemoryRouter>
        );

        // Step 1: Default is "Tra cứu hồ sơ cũ" vs "Đăng ký hồ sơ người bệnh mới"
        expect(screen.getByText('Tìm & chọn người bệnh')).toBeInTheDocument();
        const registerNewTab = screen.getByText(/Đăng ký hồ sơ người bệnh mới/i);
        fireEvent.click(registerNewTab);

        // Fill new patient profile without personal phone, but with emergency contact phone
        const fullNameInput = screen.getByPlaceholderText('VD: NGUYỄN VĂN A');
        fireEvent.change(fullNameInput, { target: { value: 'Bé Nguyễn Cún' } });

        const dobInput = container.querySelector('#intake-date-of-birth')!;
        enterCalendarDate(dobInput, '2022-06-15');

        const ecNameInput = screen.getByPlaceholderText('VD: Trần Thị B');
        fireEvent.change(ecNameInput, { target: { value: 'Mẹ Hoàng Thị Hoa' } });

        const phoneInputs = screen.getAllByPlaceholderText('09xx xxx xxx');
        // phoneInputs[1] is the emergency contact phone
        fireEvent.change(phoneInputs[1], { target: { value: '0988112233' } });

        // Advance to Step 2
        const nextButton = screen.getByText(/Tiếp tục: Chuẩn bị lượt khám/i);
        fireEvent.click(nextButton);

        await waitFor(() => {
            expect(screen.getByText('Chuẩn bị lượt khám')).toBeInTheDocument();
        });

        // Fill chief complaint
        const reasonInput = screen.getByPlaceholderText(/Mô tả lý do đến khám/i);
        fireEvent.change(reasonInput, { target: { value: 'Bé bị ho sốt 2 ngày' } });

        // Advance to Step 3
        const nextToConfirm = screen.getByText(/Tiếp tục: Xác nhận thông tin/i);
        fireEvent.click(nextToConfirm);

        await waitFor(() => {
            expect(screen.getByText('Xác nhận & cấp STT')).toBeInTheDocument();
            expect(screen.getByText('Bé Nguyễn Cún')).toBeInTheDocument();
        });

        // Submit intake
        const submitBtn = screen.getByText(/Xác nhận tiếp nhận & Cấp STT/i);
        fireEvent.click(submitBtn);

        await waitFor(() => {
            expect(patientVisitApi.receptionIntake).toHaveBeenCalledWith(
                expect.objectContaining({
                    facilityId: 1,
                    newPatient: expect.objectContaining({
                        fullName: 'Bé Nguyễn Cún',
                        emergencyContact: expect.objectContaining({
                            phoneNumber: '0988112233',
                        }),
                    }),
                }),
                expect.any(String) // Idempotency key
            );
        });
    });

    it('sends nationalId without identityCardNumber for new patient intake', async () => {
        vi.mocked(patientVisitApi.receptionIntake).mockResolvedValue({
            success: false,
            message: 'Payload captured',
        });

        const { container } = render(
            <MemoryRouter>
                <DialogProvider>
                    <WalkInPatientRegistration />
                </DialogProvider>
            </MemoryRouter>
        );

        fireEvent.click(screen.getByText(/Đăng ký hồ sơ người bệnh mới/i));
        fireEvent.change(screen.getByPlaceholderText('VD: NGUYỄN VĂN A'), {
            target: { value: 'Nguyễn Văn CCCD' },
        });
        fireEvent.change(screen.getByPlaceholderText('12 chữ số CCCD...'), {
            target: { value: '079199001234' },
        });
        enterCalendarDate(container.querySelector('#intake-date-of-birth')!, '1990-01-01');
        fireEvent.change(screen.getAllByPlaceholderText('09xx xxx xxx')[0], {
            target: { value: '0901234567' },
        });
        fireEvent.click(screen.getByText(/Tiếp tục: Chuẩn bị lượt khám/i));

        await waitFor(() => expect(screen.getByText('Chuẩn bị lượt khám')).toBeInTheDocument());
        fireEvent.change(screen.getByPlaceholderText(/Mô tả lý do đến khám/i), {
            target: { value: 'Khám sức khỏe định kỳ' },
        });
        fireEvent.click(screen.getByText(/Tiếp tục: Xác nhận thông tin/i));

        await waitFor(() => expect(screen.getByText('Xác nhận & cấp STT')).toBeInTheDocument());
        fireEvent.click(screen.getByText(/Xác nhận tiếp nhận & Cấp STT/i));

        await waitFor(() => expect(patientVisitApi.receptionIntake).toHaveBeenCalledTimes(1));
        const [payload] = vi.mocked(patientVisitApi.receptionIntake).mock.calls[0];
        expect(payload.newPatient).toHaveProperty('nationalId', '079199001234');
        expect(payload.newPatient).not.toHaveProperty('identityCardNumber');
    });

    it('sends isGuardian true when the emergency contact checkbox is checked', async () => {
        vi.mocked(patientVisitApi.receptionIntake).mockResolvedValue({
            success: false,
            message: 'Payload captured',
        });

        const { container } = render(
            <MemoryRouter>
                <DialogProvider>
                    <WalkInPatientRegistration />
                </DialogProvider>
            </MemoryRouter>
        );

        fireEvent.click(screen.getByText(/Đăng ký hồ sơ người bệnh mới/i));
        const guardianCheckbox = screen.getByRole('checkbox', {
            name: 'Người liên hệ này là người giám hộ của người bệnh',
        });
        expect(guardianCheckbox).toBeDisabled();
        expect(guardianCheckbox).not.toBeChecked();
        expect(screen.getByText('Nhập số điện thoại liên hệ để chọn.')).toBeInTheDocument();

        fireEvent.change(screen.getByPlaceholderText('VD: NGUYỄN VĂN A'), {
            target: { value: 'Nguyễn Văn Giám Hộ' },
        });
        enterCalendarDate(container.querySelector('#intake-date-of-birth')!, '1990-01-01');
        fireEvent.change(screen.getByPlaceholderText('VD: Trần Thị B'), {
            target: { value: 'Trần Thị B' },
        });
        fireEvent.change(screen.getAllByPlaceholderText('09xx xxx xxx')[1], {
            target: { value: '0901234567' },
        });
        expect(guardianCheckbox).toBeEnabled();
        expect(screen.queryByText('Nhập số điện thoại liên hệ để chọn.')).not.toBeInTheDocument();
        fireEvent.click(guardianCheckbox);
        expect(guardianCheckbox).toBeChecked();
        fireEvent.click(screen.getByText(/Tiếp tục: Chuẩn bị lượt khám/i));

        await waitFor(() => expect(screen.getByText('Chuẩn bị lượt khám')).toBeInTheDocument());
        fireEvent.change(screen.getByPlaceholderText(/Mô tả lý do đến khám/i), {
            target: { value: 'Khám sức khỏe định kỳ' },
        });
        fireEvent.click(screen.getByText(/Tiếp tục: Xác nhận thông tin/i));

        await waitFor(() => expect(screen.getByText('Xác nhận & cấp STT')).toBeInTheDocument());
        fireEvent.click(screen.getByText(/Xác nhận tiếp nhận & Cấp STT/i));

        await waitFor(() => expect(patientVisitApi.receptionIntake).toHaveBeenCalledTimes(1));
        const [payload] = vi.mocked(patientVisitApi.receptionIntake).mock.calls[0];
        expect(payload.newPatient?.emergencyContact?.isGuardian).toBe(true);
    });

    it('sends isGuardian false when the emergency contact checkbox is left unchecked', async () => {
        vi.mocked(patientVisitApi.receptionIntake).mockResolvedValue({
            success: false,
            message: 'Payload captured',
        });

        const { container } = render(
            <MemoryRouter>
                <DialogProvider>
                    <WalkInPatientRegistration />
                </DialogProvider>
            </MemoryRouter>
        );

        fireEvent.click(screen.getByText(/Đăng ký hồ sơ người bệnh mới/i));
        const guardianCheckbox = screen.getByRole('checkbox', {
            name: 'Người liên hệ này là người giám hộ của người bệnh',
        });
        expect(guardianCheckbox).toBeDisabled();
        expect(guardianCheckbox).not.toBeChecked();
        expect(screen.getByText('Nhập số điện thoại liên hệ để chọn.')).toBeInTheDocument();

        fireEvent.change(screen.getByPlaceholderText('VD: NGUYỄN VĂN A'), {
            target: { value: 'Nguyễn Văn Giám Hộ' },
        });
        enterCalendarDate(container.querySelector('#intake-date-of-birth')!, '1990-01-01');
        fireEvent.change(screen.getByPlaceholderText('VD: Trần Thị B'), {
            target: { value: 'Trần Thị B' },
        });
        fireEvent.change(screen.getAllByPlaceholderText('09xx xxx xxx')[1], {
            target: { value: '0901234567' },
        });
        expect(guardianCheckbox).toBeEnabled();
        expect(screen.queryByText('Nhập số điện thoại liên hệ để chọn.')).not.toBeInTheDocument();
        expect(guardianCheckbox).not.toBeChecked();
        fireEvent.click(screen.getByText(/Tiếp tục: Chuẩn bị lượt khám/i));

        await waitFor(() => expect(screen.getByText('Chuẩn bị lượt khám')).toBeInTheDocument());
        fireEvent.change(screen.getByPlaceholderText(/Mô tả lý do đến khám/i), {
            target: { value: 'Khám sức khỏe định kỳ' },
        });
        fireEvent.click(screen.getByText(/Tiếp tục: Xác nhận thông tin/i));

        await waitFor(() => expect(screen.getByText('Xác nhận & cấp STT')).toBeInTheDocument());
        fireEvent.click(screen.getByText(/Xác nhận tiếp nhận & Cấp STT/i));

        await waitFor(() => expect(patientVisitApi.receptionIntake).toHaveBeenCalledTimes(1));
        const [payload] = vi.mocked(patientVisitApi.receptionIntake).mock.calls[0];
        expect(payload.newPatient?.emergencyContact?.isGuardian).toBe(false);
    });

    it('handles 0 facilities by displaying unassigned banner and notice', async () => {
        vi.mocked(organizationApi.getMyFacilities).mockResolvedValue({
            success: true,
            data: [],
        } as any);

        render(
            <MemoryRouter>
                <DialogProvider>
                    <ReceptionWorkspace />
                </DialogProvider>
            </MemoryRouter>
        );

        await waitFor(() => {
            expect(screen.getByText('Chưa được phân công cơ sở trực')).toBeInTheDocument();
            expect(screen.getByText(/Tài khoản chưa được phân công cơ sở trực/)).toBeInTheDocument();
        });
    });

    it('handles 1 facility by rendering static badge without select dropdown', async () => {
        vi.mocked(organizationApi.getMyFacilities).mockResolvedValue({
            success: true,
            data: [mockFacilities[0]],
        } as any);

        render(
            <MemoryRouter>
                <DialogProvider>
                    <ReceptionWorkspace />
                </DialogProvider>
            </MemoryRouter>
        );

        await waitFor(() => {
            expect(screen.getByText('Phòng khám đa khoa ClinicCare AI – Thủ Dầu Một')).toBeInTheDocument();
        });
        expect(screen.queryByRole('combobox')).toBeNull();
    });

    it('displays error message and retry button on initial load failure', async () => {
        vi.mocked(axiosClient.get).mockImplementation((url: string) => {
            if (url.includes('/reception/appointments')) {
                return Promise.reject(new Error('Network error'));
            }
            return Promise.resolve({ success: true, data: {} } as any);
        });

        render(
            <MemoryRouter>
                <DialogProvider>
                    <ReceptionWorkspace />
                </DialogProvider>
            </MemoryRouter>
        );

        await waitFor(() => {
            expect(screen.getByText('Không thể tải danh sách lịch tiếp nhận. Vui lòng thử lại.')).toBeInTheDocument();
            expect(screen.getByRole('button', { name: /Thử lại/i })).toBeInTheDocument();
        });
    });
});
