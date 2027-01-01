import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { ConfigProvider } from 'antd';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { MedicalChatWidget } from '../components/MedicalChatWidget';
import { ChatProvider } from '../contexts/ChatContext';
import '../theme/browserCompat';
import { chooseDoctor, chooseSpecialty, chooseTime, confirmBooking, confirmButton, dayButton, formPanel, reasonAllowed, reasonBox, typeReason } from './bookingFormInput';

const mocks = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn() }));
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ user: { userId: 'form-patient', fullName: 'Người Kiểm Thử', role: 'Patient' }, identityVersion: 1, isAuthenticated: true }) }));
vi.mock('../api/axiosClient', () => ({ default: { get: mocks.get, post: mocks.post } }));
vi.mock('../api/aiSuggestionApi', () => ({ getCopilotSuggestions: async () => ({ role: 'Patient', suggestions: [{ code: 'patient.start_booking', label: 'Đặt lịch khám' }, { code: 'patient.my_appointments', label: 'Lịch hẹn của tôi' }] }) }));

const ok = (data: unknown) => ({ success: true, message: '', data });
const specialties = [{ id: 4, specialtyName: 'Da liễu', consultationFee: 200000 }, { id: 6, specialtyName: 'Tim mạch', consultationFee: 250000 }];
const doctorsOf: Record<number, unknown[]> = { 4: [{ id: 41, fullName: 'Đinh Thị Yến' }, { id: 42, fullName: 'Phạm Hùng' }], 6: [{ id: 61, fullName: 'Lê Nam' }, { id: 42, fullName: 'Phạm Hùng' }] };
const slot = (slotId: number, doctorId: number, slotDate: string, startTime: string) => ({ slotId, doctorId, slotDate, startTime, endTime: startTime.replace(':00', ':30'), facilityId: 1, facilityName: 'Cơ sở A' });
let slots: ReturnType<typeof slot>[];
const wizardStart = ok({ step: 'specialty', title: 'Chọn chuyên khoa', message: 'Chọn', options: [], actions: [], suggestions: [], canGoBack: false, assistantMode: 'Ready', providerWasCalled: false });
const booked = ok({ id: 77, appointmentCode: 'LH0077', status: 'Pending' });
const postTo = (url: string) => mocks.post.mock.calls.filter(call => call[0] === url);

const mount = () => {
    render(<ConfigProvider theme={{ token: { motion: false } }}><MemoryRouter initialEntries={['/patient']}><ChatProvider><MedicalChatWidget /></ChatProvider></MemoryRouter></ConfigProvider>);
    fireEvent.click(screen.getByRole('button', { name: 'Mở Trợ lý ClinicCare AI' }));
};
const say = (text: string) => {
    fireEvent.change(screen.getByRole('textbox', { name: 'Nội dung tin nhắn gửi tới ClinicCare AI' }), { target: { value: text } });
    fireEvent.click(screen.getByRole('button', { name: 'Gửi tin nhắn' }));
};
const openFromChip = async () => { fireEvent.click(await screen.findByRole('button', { name: 'Gợi ý: Đặt lịch khám' })); await screen.findByRole('dialog', { name: 'Đặt lịch khám' }); };

beforeEach(() => {
    vi.clearAllMocks(); localStorage.clear(); sessionStorage.clear();
    vi.useFakeTimers({ toFake: ['Date'] }); vi.setSystemTime(new Date('2026-12-31T03:00:00Z'));
    HTMLElement.prototype.scrollIntoView = vi.fn();
    slots = [slot(1, 41, '2027-01-04', '08:00'), slot(2, 41, '2027-01-05', '08:00'), slot(3, 41, '2027-01-05', '14:00'), slot(4, 42, '2027-01-05', '08:00'), slot(5, 61, '2027-01-06', '09:00')];
    mocks.get.mockImplementation(async (url: string) => {
        if (url === '/appointments/online-eligibility') return ok({ isBlocked: false });
        if (url === '/specialties') return ok(specialties);
        const bySpecialty = /^\/specialties\/(\d+)\/doctors$/.exec(url);
        if (bySpecialty) return ok(doctorsOf[Number(bySpecialty[1])]);
        const byDoctor = /^\/doctors\/(\d+)\/available-slots/.exec(url);
        if (byDoctor) return ok(slots.filter(item => item.doctorId === Number(byDoctor[1])));
        return ok([]);
    });
    mocks.post.mockImplementation(async (url: string) => url === '/ai/booking-wizard' ? wizardStart : url === '/appointments/reason-check' ? reasonAllowed : booked);
});
afterEach(() => { cleanup(); vi.useRealTimers(); });

describe('One-panel booking from the assistant', () => {

    it('shows the explicit past year and waits for a new date', async () => {
        mount(); say('đặt lịch da liễu ngày 01/12/2026');
        expect(await screen.findByText('Ngày 01/12/2026 đã qua. Bạn chọn một ngày còn trống bên dưới.')).toBeVisible();
        expect(await dayButton('2027-01-05')).toHaveAttribute('aria-pressed', 'false');
    });

    it('starts a fresh chat session after success in the form', async () => {
        mocks.post.mockResolvedValueOnce(ok({ message: 'Thông tin khám', contextSnapshotId: 'old-snapshot' }));
        mount(); say('giá khám bao nhiêu');
        await waitFor(() => expect(document.querySelector('[data-chat-messages]')).toHaveTextContent('Thông tin khám'));
        const before = postTo('/ai/chat')[0][1];
        await openFromChip();
        await chooseSpecialty('Da liễu');
        fireEvent.click(await dayButton('2027-01-05')); await chooseTime('14:00');
        typeReason('Nổi mẩn ngứa ba ngày nay'); await confirmBooking();
        await screen.findByText('Đặt lịch khám thành công!');
        fireEvent.click(screen.getByRole('button', { name: 'Đóng form đặt lịch' }));
        mocks.post.mockResolvedValueOnce(ok({ message: 'Chưa thực hiện thao tác nào.' }));
        say('xác nhận');
        await waitFor(() => expect(postTo('/ai/chat')).toHaveLength(2));
        const after = postTo('/ai/chat')[1][1];
        expect(after.sessionId).toBeTruthy();
        expect(after.sessionId).not.toBe(before.sessionId);
        expect(after.contextSnapshotId).toBeUndefined();
        expect(after.draftId).toBeUndefined();
    });

    it('opens from the booking button without a step-by-step request and hides the floating button', async () => {
        mount(); await openFromChip();
        expect(postTo('/ai/booking-wizard')).toHaveLength(0);
        fireEvent.click(screen.getByRole('button', { name: 'Đóng' }));
        expect(screen.queryByRole('button', { name: 'Mở Trợ lý ClinicCare AI' })).not.toBeInTheDocument();
        expect(formPanel().getByRole('combobox', { name: 'Khoa' })).toBeInTheDocument();
    });

    it('opens from a typed request with specialty, date and part of day filled, never with the sentence as reason', async () => {
        mount(); say('đặt lịch khám da liễu sáng thứ 3');
        expect(await dayButton('2027-01-05')).toHaveAttribute('aria-pressed', 'true');
        expect(postTo('/ai/booking-wizard')[0][1]).toMatchObject({ step: 'start', typedMessage: 'đặt lịch khám da liễu sáng thứ 3' });
        expect(formPanel().getByText('Da liễu', { selector: '.ant-select-content *, .ant-select-content' })).toBeInTheDocument();
        expect(screen.getByRole('button', { name: '08:00' })).toBeInTheDocument();
        expect(screen.queryByRole('button', { name: '14:00' })).not.toBeInTheDocument();
        expect(reasonBox()).toHaveValue('');
        fireEvent.click(screen.getByRole('button', { name: 'Xem mọi giờ trong ngày' }));
        expect(screen.getByRole('button', { name: '14:00' })).toBeInTheDocument();
    });

    it('says so when the requested day is full instead of moving to another day silently', async () => {
        mount(); say('đặt lịch khám da liễu ngày 08/01/2027');
        expect(await screen.findByText('Ngày 08/01/2027 không còn chỗ. Bạn chọn một ngày còn trống bên dưới.')).toBeInTheDocument();
        expect(await dayButton('2027-01-05')).toHaveAttribute('aria-pressed', 'false');
    });

    it('shows an emergency from a typed request without opening the form', async () => {
        mocks.post.mockResolvedValueOnce(ok({ step: 'stopped', errorCode: 'EMERGENCY', message: 'Hãy gọi 115 ngay.', actions: [], options: [] }));
        mount(); say('Ông em vừa méo miệng, đặt lịch khám thần kinh sáng mai');
        expect(await screen.findByRole('link', { name: 'Gọi cấp cứu 115' })).toHaveAttribute('href', 'tel:115');
        expect(screen.queryByRole('dialog', { name: 'Đặt lịch khám' })).not.toBeInTheDocument();
    });

    it('keeps the reason and drops only what the new specialty cannot serve', async () => {
        mount(); await openFromChip();
        await chooseSpecialty('Da liễu'); await chooseDoctor('Phạm Hùng');
        await chooseTime('08:00'); typeReason('Nổi mẩn ngứa ba ngày nay');
        await chooseSpecialty('Tim mạch');
        // Phạm Hùng also sees heart patients, so doctor, day and time all remain.
        await waitFor(() => expect(screen.getByRole('button', { name: '08:00' })).toHaveAttribute('aria-pressed', 'true'));
        expect(confirmButton()).toBeEnabled();
        await chooseDoctor('Lê Nam');
        expect(await dayButton('2027-01-06')).toHaveAttribute('aria-pressed', 'true');
        await waitFor(() => expect(confirmButton()).toBeDisabled());
        await chooseSpecialty('Da liễu');
        expect(await screen.findByText(/Lê Nam không khám chuyên khoa này/)).toBeInTheDocument();
        expect(reasonBox()).toHaveValue('Nổi mẩn ngứa ba ngày nay');
    });

    it('books once for a double click, records the result in the chat and links to the appointment', async () => {
        mount(); await openFromChip();
        await chooseSpecialty('Da liễu'); await dayButton('2027-01-05'); fireEvent.click(await dayButton('2027-01-05')); await chooseTime('14:00');
        typeReason('Nổi mẩn ngứa ba ngày nay');
        await waitFor(() => expect(confirmButton()).toBeEnabled());
        const confirm = confirmButton(); fireEvent.click(confirm); fireEvent.click(confirm);
        expect(await screen.findByText('Đặt lịch khám thành công!')).toBeInTheDocument();
        expect(postTo('/appointments')).toHaveLength(1);
        expect(postTo('/appointments')[0].slice(1)).toEqual([
            { doctorId: 41, specialtyId: 4, appointmentSlotId: 3, reason: 'Nổi mẩn ngứa ba ngày nay' }, { headers: { 'Idempotency-Key': expect.any(String) } }]);
        const result = within(screen.getAllByRole('region', { name: 'Kết quả đặt lịch' }).at(-1)!);
        expect(result.getByText('LH0077')).toBeInTheDocument();
        expect(result.getByText('Chờ xác nhận')).toBeInTheDocument();
        expect(result.getByRole('button', { name: 'Xem lịch của tôi' })).toBeInTheDocument();
        expect(document.querySelector('[data-chat-messages]')).toHaveTextContent('LH0077');
    });

    it('frees only the time when somebody else has just taken it', async () => {
        mocks.post.mockImplementation(async (url: string) => {
            if (url === '/appointments/reason-check') return reasonAllowed;
            slots = slots.filter(item => item.slotId !== 3);
            throw { status: 409, errorCode: 'SLOT_ALREADY_BOOKED', message: 'Khung giờ này vừa được đặt bởi người khác. Vui lòng chọn giờ khác.' };
        });
        mount(); await openFromChip();
        await chooseSpecialty('Da liễu'); fireEvent.click(await dayButton('2027-01-05')); await chooseTime('14:00');
        typeReason('Nổi mẩn ngứa ba ngày nay'); await confirmBooking();
        expect(await screen.findByText('Khung giờ này vừa được đặt bởi người khác. Vui lòng chọn giờ khác.')).toBeInTheDocument();
        await waitFor(() => expect(screen.queryByRole('button', { name: '14:00' })).not.toBeInTheDocument());
        expect(await dayButton('2027-01-05')).toHaveAttribute('aria-pressed', 'true');
        expect(reasonBox()).toHaveValue('Nổi mẩn ngứa ba ngày nay');
        expect(confirmButton()).toBeDisabled();
        expect(screen.queryByText(/chưa rõ kết quả/)).not.toBeInTheDocument();
    });

    it.each(['EMERGENCY', 'SELF_HARM_RISK'])('never books a reason the server marks %s and shows the 115 call', async code => {
        mocks.post.mockImplementation(async (url: string) => url === '/appointments/reason-check' ? ok({ allowed: false, code, message: 'Hãy gọi 115 ngay.' }) : booked);
        mount(); await openFromChip();
        await chooseSpecialty('Da liễu'); await chooseTime('08:00'); typeReason('Đau ngực dữ dội và khó thở'); await confirmBooking();
        expect(await screen.findByText('Lịch khám chưa được đặt.')).toBeInTheDocument();
        expect(formPanel().getByRole('link', { name: 'Gọi cấp cứu 115' })).toHaveAttribute('href', 'tel:115');
        expect(postTo('/appointments')).toHaveLength(0);
    });

    it('does not book when the reason check cannot be reached, and a retry works', async () => {
        let fail = true;
        mocks.post.mockImplementation(async (url: string) => {
            if (url !== '/appointments/reason-check') return booked;
            if (fail) throw new Error('offline');
            return reasonAllowed;
        });
        mount(); await openFromChip();
        await chooseSpecialty('Da liễu'); await chooseTime('08:00'); typeReason('Nổi mẩn ngứa ba ngày nay'); await confirmBooking();
        expect(await screen.findByText(/Chưa kiểm tra được lý do khám nên lịch chưa được gửi/)).toBeInTheDocument();
        expect(postTo('/appointments')).toHaveLength(0);
        fail = false; await confirmBooking();
        expect(await screen.findByText('Đặt lịch khám thành công!')).toBeInTheDocument();
        expect(postTo('/appointments')).toHaveLength(1);
    });

    it('blocks the form for a patient whose online booking is locked', async () => {
        const base = mocks.get.getMockImplementation()!;
        mocks.get.mockImplementation(async (url: string) => url === '/appointments/online-eligibility' ? ok({ isBlocked: true, message: 'Tạm khóa đặt lịch online.' }) : base(url));
        mount(); await openFromChip();
        expect(await screen.findByText('Tạm khóa đặt lịch online.')).toBeInTheDocument();
        expect(screen.queryByRole('button', { name: 'Xác nhận đặt lịch' })).not.toBeInTheDocument();
    });

    it('lets the patient go on step by step in the chat with the answer already received', async () => {
        mount(); say('đặt lịch');
        await screen.findByRole('dialog', { name: 'Đặt lịch khám' });
        fireEvent.click(await screen.findByRole('button', { name: 'Trả lời từng bước trong chat' }));
        expect(screen.queryByRole('dialog', { name: 'Đặt lịch khám' })).not.toBeInTheDocument();
        expect(screen.getByRole('region', { name: 'Đặt lịch khám từng bước' })).toBeInTheDocument();
        expect(postTo('/ai/booking-wizard')).toHaveLength(1);
    });
});
