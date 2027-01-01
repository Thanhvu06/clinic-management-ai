import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { ConfigProvider } from 'antd';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { BookAppointment } from '../pages/patient/BookAppointment';
import { ChatProvider } from '../contexts/ChatContext';
import { chooseDoctor, chooseSpecialty, chooseTime, confirmBooking, confirmButton, dayButton, reasonBox, typeReason } from './bookingFormInput';

const mocks = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), showAlert: vi.fn(), send: vi.fn(), clear: vi.fn(), flow: {} as Record<string, unknown>, menu: [] }));
vi.mock('../api/axiosClient', () => ({ default: { get: mocks.get, post: mocks.post } }));
vi.mock('../api/bookingApi', () => ({ checkBookingReason: async () => ({ allowed: true }) }));
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ user: { userId: 'batch3-patient', role: 'Patient' }, identityVersion: 1, isAuthenticated: true }) }));
vi.mock('../contexts/DialogContext', () => ({ useDialog: () => ({ showAlert: mocks.showAlert }) }));
vi.mock('../components/copilot/useSuggestionMenu', async importOriginal => ({ ...await importOriginal<typeof import('../components/copilot/useSuggestionMenu')>(), useSuggestionMenu: () => mocks.menu }));
vi.mock('../hooks/useAiBookingFlow', async importOriginal => ({ ...await importOriginal<typeof import('../hooks/useAiBookingFlow')>(), useAiBookingFlow: () => mocks.flow }));

const specialty = { id: 1, specialtyCode: 'SP01', specialtyName: 'Nội khoa', description: 'Khám tổng quát', aiEnabled: true };
const doctor = { id: 2, fullName: 'Nguyễn Minh', specialtyId: 1, experienceYears: 12 };
const slot = { slotId: 10, doctorId: 2, slotDate: '2030-01-02', startTime: '08:00', endTime: '08:30' };
const ok = (data: unknown) => ({ success: true, data });
const defaultGet = async (url: string) => url === '/specialties' ? ok([specialty]) : url.includes('/available-slots') ? ok([slot]) : ok([doctor]);
const mount = (node: React.ReactNode = <BookAppointment />, route = '/patient/book') => render(<ConfigProvider theme={{ token: { motion: false } }}><MemoryRouter initialEntries={[route]}><ChatProvider><Routes>
    <Route path="/patient/book" element={node} /><Route path="/patient/ai-consultation" element={node} /><Route path="/patient/appointments" element={<p>Danh sách lịch hẹn</p>} />
</Routes></ChatProvider></MemoryRouter></ConfigProvider>);
const fill = async () => {
    await chooseSpecialty('Nội khoa');
    await chooseDoctor('Nguyễn Minh');
    await chooseTime('08:00');
    typeReason('Khám sức khỏe định kỳ');
};
const slotCalls = () => mocks.get.mock.calls.filter(([url]) => String(url).includes('/available-slots')).length;
beforeEach(() => {
    vi.clearAllMocks(); mocks.get.mockReset(); mocks.post.mockReset(); localStorage.clear(); sessionStorage.clear();
    mocks.get.mockImplementation(defaultGet);
    mocks.post.mockResolvedValue(ok({ id: 42, appointmentCode: 'APT-B3', doctorName: doctor.fullName, specialtyName: specialty.specialtyName, startTime: '08:00', endTime: '08:30', reason: 'Khám sức khỏe định kỳ' }));
    mocks.flow = { input: '', setInput: vi.fn(), loading: false, submittingBooking: false, errorMsg: '', messages: [], activeDraft: null,
        clearChat: mocks.clear, handleSendMessage: mocks.send, handleSuggestion: vi.fn(), wizard: null, handleWizardStep: vi.fn(), handleActionClick: vi.fn(), formatVietnameseDate: vi.fn() };
});
afterEach(cleanup);

describe('BookAppointment batch 3', () => {
    it.each(['reject', 'success=false'])('B1 specialties %s shows an alert and retry reloads the API', async mode => {
        mocks.get.mockImplementationOnce(() => mode === 'reject' ? Promise.reject(new Error('network')) : Promise.resolve({ success: false }));
        mount();
        expect(await screen.findByRole('alert')).toHaveTextContent('Không tải được danh sách chuyên khoa.');
        expect(screen.queryByText('Chưa có chuyên khoa để đặt lịch.')).not.toBeInTheDocument();
        fireEvent.click(screen.getByRole('button', { name: 'Thử lại' }));
        await chooseSpecialty('Nội khoa');
        expect(mocks.get.mock.calls.filter(([url]) => url === '/specialties')).toHaveLength(2);
    });
    it('B1 empty specialties have a separate empty state without an error alert', async () => {
        mocks.get.mockResolvedValue(ok([])); mount();
        expect(await screen.findByText('Chưa có chuyên khoa để đặt lịch.')).toBeInTheDocument();
        expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    });
    it('F2 an AI draft keeps the date, reason and slots when specialties fail', async () => {
        sessionStorage.setItem('cliniccare_booking_draft_batch3-patient', JSON.stringify({
            draftId: 'batch3-draft', specialtyId: 1, specialtyName: specialty.specialtyName,
            doctorId: doctor.id, doctorName: doctor.fullName, slotId: slot.slotId, slotDate: slot.slotDate,
            startTime: slot.startTime, endTime: slot.endTime, reason: 'Khám sức khỏe định kỳ', isComplete: true, version: 1
        }));
        mocks.get.mockImplementation((url: string) => url === '/specialties' ? Promise.reject(new Error('network')) : defaultGet(url));
        mount();
        const alert = await screen.findByRole('alert');
        expect(alert).toHaveTextContent('Không tải được danh sách chuyên khoa.');
        expect(alert).toHaveClass('ant-alert-warning');
        expect(within(alert).getByRole('button', { name: 'Thử lại' })).toBeInTheDocument();
        expect(reasonBox()).toHaveValue('Khám sức khỏe định kỳ');
        expect(await dayButton(slot.slotDate)).toHaveAttribute('aria-pressed', 'true');
        expect(await screen.findByRole('button', { name: '08:00' })).toHaveAttribute('aria-pressed', 'true');
        expect(confirmButton()).toBeEnabled();
    });
    it.each(['reject', 'success=false'])('B2 doctors %s shows retry instead of the empty state', async mode => {
        mocks.get.mockImplementation((url: string) => url.includes('/specialties/1/doctors') ? mode === 'reject' ? Promise.reject(new Error('network')) : Promise.resolve({ success: false }) : defaultGet(url));
        mount(); await chooseSpecialty('Nội khoa');
        expect(await screen.findByRole('alert')).toHaveTextContent('Không tải được danh sách bác sĩ.');
        expect(screen.queryByText(/Chưa có bác sĩ thuộc chuyên khoa này/)).not.toBeInTheDocument();
        const calls = mocks.get.mock.calls.length; mocks.get.mockImplementation(defaultGet);
        fireEvent.click(screen.getByRole('button', { name: 'Thử lại' }));
        await chooseDoctor('Nguyễn Minh');
        expect(mocks.get.mock.calls.slice(calls).some(([url]) => url === '/specialties/1/doctors')).toBe(true);
    });
    it('B2/B9 empty doctors explain themselves and leave the specialty selectable', async () => {
        mocks.get.mockImplementation((url: string) => url.includes('/doctors') ? Promise.resolve(ok([])) : defaultGet(url));
        mount(); await chooseSpecialty('Nội khoa');
        expect(await screen.findByText(/Chưa có bác sĩ thuộc chuyên khoa này/)).toBeInTheDocument();
        expect(screen.queryByRole('alert')).not.toBeInTheDocument();
        expect(screen.getByRole('combobox', { name: 'Khoa' })).toBeEnabled();
        expect(confirmButton()).toBeDisabled();
    });
    it.each(['reject', 'success=false'])('B3 slots %s shows retry instead of no availability', async mode => {
        mocks.get.mockImplementation((url: string) => url.includes('/available-slots') ? mode === 'reject' ? Promise.reject(new Error('network')) : Promise.resolve({ success: false }) : defaultGet(url));
        mount(); await chooseSpecialty('Nội khoa');
        expect(await screen.findByRole('alert')).toHaveTextContent('Không tải được khung giờ khám.');
        expect(screen.queryByText(/chưa có lịch trống/)).not.toBeInTheDocument();
        const calls = slotCalls(); mocks.get.mockImplementation(defaultGet);
        fireEvent.click(screen.getByRole('button', { name: 'Thử lại' }));
        expect(await screen.findByRole('button', { name: '08:00' })).toBeInTheDocument();
        expect(slotCalls()).toBeGreaterThan(calls);
    });
    it('B3 empty slots differ from errors', async () => {
        mocks.get.mockImplementation((url: string) => url.includes('/available-slots') ? Promise.resolve(ok([])) : defaultGet(url));
        mount(); await chooseSpecialty('Nội khoa'); await chooseDoctor('Nguyễn Minh');
        expect(await screen.findByText(/Bác sĩ chưa có lịch trống/)).toBeInTheDocument();
        expect(screen.queryByRole('alert')).not.toBeInTheDocument();
        expect(screen.queryByRole('button', { name: 'Thử lại' })).not.toBeInTheDocument();
    });
    it('B4 submitting changes the button text, disables it and has no loading class', async () => {
        mocks.post.mockImplementation(() => new Promise(() => {})); mount(); await fill(); await confirmBooking();
        const submit = await screen.findByRole('button', { name: 'Đang đặt lịch...' });
        expect(submit).toBeDisabled(); expect(submit).not.toHaveClass('ant-btn-loading');
        await waitFor(() => expect(mocks.post).toHaveBeenCalledTimes(1));
        fireEvent.click(submit); expect(mocks.post).toHaveBeenCalledTimes(1);
    });
    it('B5 success shows all five saved fields, the arrival note and the reset action', async () => {
        mount(); await fill(); await confirmBooking();
        await screen.findByText('Đặt lịch khám thành công!');
        for (const label of ['Mã lịch hẹn', 'Chuyên khoa', 'Bác sĩ khám', 'Thời gian hẹn', 'Lý do khám']) expect(screen.getByText(label)).toBeInTheDocument();
        expect(screen.getByText('APT-B3')).toBeInTheDocument();
        expect(screen.getByText('08:00 - 08:30 (02/01/2030)')).toBeInTheDocument();
        expect(screen.getByText('Khám sức khỏe định kỳ')).toBeInTheDocument();
        expect(screen.getByText(/trước giờ hẹn 10–15 phút và đọc mã lịch hẹn APT-B3/)).toBeInTheDocument();
        fireEvent.click(screen.getByRole('button', { name: 'Đặt thêm lịch khác' }));
        expect(await screen.findByRole('combobox', { name: 'Khoa' })).toBeInTheDocument();
        expect(reasonBox()).toHaveValue('');
        expect(confirmButton()).toBeDisabled();
    });
    it('shows the clinic and specialty fee before confirming and the pending deadline on the receipt', async () => {
        mocks.get.mockImplementation((url: string) => url === '/specialties' ? ok([{...specialty, consultationFee: 180000}])
            : url.includes('/available-slots') ? ok([{...slot, facilityName: 'Cơ sở A', facilityAddress: '12 Đường Y Tế'}]) : ok([doctor]));
        mount(); await fill();
        const summary = within(screen.getByRole('region', { name: 'Tóm tắt lịch khám' }));
        expect(summary.getByText('Cơ sở A · 12 Đường Y Tế')).toBeVisible();
        expect(summary.getByText(/^180\.000\s*₫$/)).toBeVisible();
        await confirmBooking();
        expect(await screen.findByText('Chờ xác nhận')).toBeVisible();
        expect(screen.getByText('Lịch sẽ tự hủy lúc 08:00 02/01 nếu chưa được xác nhận.')).toBeVisible();
        expect(screen.getByText('Bạn sẽ nhận được thông báo khi lễ tân xác nhận lịch.')).toBeVisible();
        expect(screen.getByText('Cơ sở A · 12 Đường Y Tế')).toBeVisible();
        expect(screen.getByText(/180\.000\s*₫/)).toBeVisible();
    });
    it('B5 success navigates to my appointments', async () => {
        mount(); await fill(); await confirmBooking();
        fireEvent.click(await screen.findByRole('button', { name: 'Xem lịch của tôi' }));
        expect(screen.getByText('Danh sách lịch hẹn')).toBeInTheDocument();
    });
    it('B6 loading keeps every field in place, locked, without an empty or error state', async () => {
        mocks.get.mockImplementation((url: string) => url === '/specialties' ? new Promise(() => {}) : defaultGet(url)); mount();
        expect(await screen.findByRole('combobox', { name: 'Khoa' })).toBeDisabled();
        expect(screen.getByRole('combobox', { name: 'Bác sĩ' })).toBeDisabled();
        expect(confirmButton()).toBeDisabled();
        expect(screen.queryByText('Chưa có chuyên khoa để đặt lịch.')).not.toBeInTheDocument();
        expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    });
    it('B7 revisit remains a status banner and accepts through the revisit endpoint', async () => {
        mount(<BookAppointment />, '/patient/book?revisitRequestId=7');
        expect(await screen.findByRole('status')).toHaveTextContent('đề xuất tái khám');
        await fill(); await confirmBooking();
        await waitFor(() => expect(mocks.post).toHaveBeenCalledWith('/revisit-requests/7/accept', { targetSlotId: 10, reason: 'Khám sức khỏe định kỳ' },
            { headers: { 'Idempotency-Key': expect.any(String) } }));
        expect(mocks.post).toHaveBeenCalledTimes(1);
    });
    it('B7 uncertain attempt preserves status/actions and hides the technical term', async () => {
        mocks.post.mockRejectedValue(new Error('Gián đoạn kết nối')); mount(); await fill(); await confirmBooking();
        const banner = await screen.findByRole('status');
        expect(banner).toHaveTextContent('Lượt đặt lịch trước đó đang chưa rõ kết quả');
        expect(banner).not.toHaveTextContent('Idempotency-Key');
        expect(within(banner).getByRole('button', { name: 'Đối soát lịch hẹn đã tạo' })).toBeInTheDocument();
        fireEvent.click(within(banner).getByRole('button', { name: 'Hủy & bắt đầu lượt đặt lịch mới' }));
        await waitFor(() => expect(reasonBox()).toHaveValue(''));
        expect(screen.queryByText(/chưa rõ kết quả/)).not.toBeInTheDocument();
    });
    it('B8 one panel names what is still missing instead of four steps', async () => {
        const { container } = mount(); await screen.findByRole('combobox', { name: 'Khoa' });
        expect(container.querySelector('.ant-steps')).toBeNull();
        expect(screen.getByText('Còn thiếu: khoa, ngày khám, giờ khám, lý do khám')).toBeInTheDocument();
        await chooseSpecialty('Nội khoa');
        expect(await screen.findByText('Còn thiếu: giờ khám, lý do khám')).toBeInTheDocument();
        await chooseTime('08:00'); typeReason('Khám tổng quát');
        expect(screen.queryByText(/Còn thiếu/)).not.toBeInTheDocument();
        expect(confirmButton()).toBeEnabled();
    });
    it('B9 specialty and doctor fields are searchable, labelled controls with an any-doctor choice', async () => {
        mount(); await chooseSpecialty('Nội khoa');
        for (const name of ['Khoa', 'Bác sĩ']) expect(screen.getByRole('combobox', { name })).toHaveAttribute('aria-autocomplete', 'list');
        expect(await screen.findByText('Bác sĩ nào cũng được', { selector: '.ant-select-content *, .ant-select-content' })).toBeInTheDocument();
        await chooseDoctor('Nguyễn Minh');
        await chooseDoctor('Bác sĩ nào cũng được');
        expect(await screen.findByRole('button', { name: '08:00' })).toBeInTheDocument();
    });
    it('B10 slots are antd Buttons in the grid and expose selection', async () => {
        mount(); await chooseSpecialty('Nội khoa'); const button = await screen.findByRole('button', { name: '08:00' });
        expect(button).toHaveClass('ant-btn'); expect(button.parentElement?.className).toMatch(/slotGrid/);
        expect(button).toHaveAttribute('aria-pressed', 'false'); fireEvent.click(button);
        expect(button).toHaveAttribute('aria-pressed', 'true'); expect(button).toHaveClass('ant-btn-primary');
    });
    it('B11 reason ID, character help and 10/500 validation stay intact', async () => {
        mount(); await chooseSpecialty('Nội khoa'); await chooseTime('08:00');
        expect(reasonBox()).toHaveAttribute('id', 'reason');
        typeReason('Đau'); expect(screen.getByText('Lý do khám phải có tối thiểu 10 ký tự.')).toBeInTheDocument();
        expect(screen.getByText('3/500 ký tự')).toBeInTheDocument(); expect(confirmButton()).toBeDisabled();
        typeReason('a'.repeat(501)); expect(screen.getByText('Lý do khám vượt quá 500 ký tự.')).toBeInTheDocument();
        expect(confirmButton()).toBeDisabled();
    });
    it('B12 summary repeats every choice before confirming and makes no promise', async () => {
        mount(); await fill();
        const summary = within(screen.getByRole('region', { name: 'Tóm tắt lịch khám' }));
        for (const label of ['Khoa', 'Bác sĩ', 'Ngày', 'Giờ', 'Phí khám']) expect(summary.getByText(label)).toBeInTheDocument();
        expect(summary.getByText('02/01/2030')).toBeInTheDocument(); expect(summary.getByText('08:00 - 08:30')).toBeInTheDocument();
        expect(screen.queryByRole('alert')).not.toBeInTheDocument(); expect(screen.queryByText(/cam kết/)).not.toBeInTheDocument();
    });
    it('B13 empty summary says what is not chosen and the AI link stays', async () => {
        mount(); await screen.findByRole('combobox', { name: 'Khoa' });
        const summary = within(screen.getByRole('region', { name: 'Tóm tắt lịch khám' }));
        expect(summary.getByRole('heading', { name: 'Tóm tắt lịch khám' })).toBeInTheDocument(); expect(summary.getAllByText('Chưa chọn')).toHaveLength(6);
        expect(screen.getByRole('link', { name: 'Hỏi trợ lý AI' })).toHaveAttribute('href', '/patient/ai-consultation');
    });
});
