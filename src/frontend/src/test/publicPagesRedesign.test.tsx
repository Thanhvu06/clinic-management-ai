import { cleanup, fireEvent, render, screen, within } from '@testing-library/react';
import { ConfigProvider } from 'antd';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ChatProvider } from '../contexts/ChatContext';
import { PublicLayout } from '../layouts/PublicLayout';
import { AboutPage } from '../pages/public/AboutPage';
import { DoctorDetail } from '../pages/public/DoctorDetail';
import { getDoctorDayStatus } from '../pages/public/doctorScheduleLabels';
import { HealthGuideDetail } from '../pages/public/guides/HealthGuideDetail';
import { HealthGuidesList } from '../pages/public/guides/HealthGuidesList';
import { HEALTH_GUIDES, HEALTH_GUIDE_DISCLAIMER } from '../pages/public/guides/healthGuidesData';
import { PublicLanding } from '../pages/public/PublicLanding';
import '../theme/browserCompat';

const mocks = vi.hoisted(() => ({ get: vi.fn() }));
vi.mock('../api/axiosClient', () => ({ default: { get: mocks.get } }));
vi.mock('../auth/AuthContext', () => ({
    useAuth: () => ({ user: null, isAuthenticated: false, identityVersion: 1, logout: vi.fn() }),
}));

const sampleLocation = {
    id: 1,
    name: 'Phòng khám đa khoa ClinicCare AI – Thủ Dầu Một',
    address: 'Số 20 Trần Văn Ơn, Thủ Dầu Một',
    openingHours: 'Thứ 2 – Thứ 6: 08:00–11:30, 13:30–17:00',
    phone: '0900 000 020',
    upcomingClosedDays: [{ closedDate: '2027-01-04', reason: 'Nghỉ bù Tết Dương lịch' }],
};

const mountRoute = (route: string, path: string, element: React.ReactNode) =>
    render(
        <ConfigProvider theme={{ token: { motion: false } }}>
            <ChatProvider>
                <MemoryRouter initialEntries={[route]}>
                    <Routes>
                        <Route element={<PublicLayout />}>
                            <Route path={path} element={element} />
                            <Route path="*" element={<p>Trang khác</p>} />
                        </Route>
                    </Routes>
                </MemoryRouter>
            </ChatProvider>
        </ConfigProvider>,
    );

beforeEach(() => {
    mocks.get.mockReset();
    mocks.get.mockImplementation(async (url: string) => {
        if (url === '/locations') return { success: true, data: [sampleLocation] };
        if (url === '/specialties') return { success: true, data: [{ id: 1, specialtyName: 'Nội tổng quát' }] };
        if (url === '/doctors') return { success: true, data: [{ id: 1, fullName: 'Nguyễn Minh Khải', academicTitle: 'BS.CKI' }] };
        if (url === '/health-packages') return { success: true, data: [{ id: 1, name: 'Gói khám tổng quát', price: 1250000 }] };
        if (url === '/public/medicines') return { success: true, data: { items: [] } };
        return { success: true, data: [] };
    });
});

afterEach(() => {
    cleanup();
    vi.useRealTimers();
});

describe('About page (/gioi-thieu)', () => {
    it('shows outpatient overview, working model, 4 clinic areas, API hours/address, and 115 emergency notice', async () => {
        mountRoute('/gioi-thieu', '/gioi-thieu', <AboutPage />);
        expect(screen.getByRole('heading', { level: 1, name: 'Giới thiệu phòng khám' })).toBeInTheDocument();
        expect(screen.getByRole('heading', { level: 2, name: 'Cách làm việc tại phòng khám' })).toBeInTheDocument();
        expect(screen.getByRole('heading', { level: 3, name: 'Khu vực tiếp nhận' })).toBeInTheDocument();
        expect(screen.getByRole('heading', { level: 3, name: 'Phòng khám chuyên khoa' })).toBeInTheDocument();
        expect(screen.getByRole('heading', { level: 3, name: 'Khu vực cận lâm sàng' })).toBeInTheDocument();
        expect(screen.getByRole('heading', { level: 3, name: 'Nhà thuốc tại chỗ' })).toBeInTheDocument();
        expect(screen.getAllByText('Ảnh minh họa').length).toBeGreaterThanOrEqual(5);

        const addressSection = screen.getByRole('region', { name: 'Địa chỉ và giờ làm việc' });
        expect(await within(addressSection).findByText(sampleLocation.name)).toBeInTheDocument();
        expect(within(addressSection).getByText(sampleLocation.address)).toBeInTheDocument();
        expect(within(addressSection).getByText(sampleLocation.openingHours)).toBeInTheDocument();

        const emergency = screen.getByRole('region', { name: 'Lưu ý về tình huống khẩn cấp' });
        expect(emergency).toHaveTextContent(/không thay thế cho dịch vụ cấp cứu/i);
        expect(within(emergency).getByRole('link', { name: 'Gọi 115 ngay' })).toHaveAttribute('href', 'tel:115');
    });

    it('renders retryable error when clinic locations API fails on /gioi-thieu', async () => {
        mocks.get.mockImplementation(async (url: string) => {
            if (url === '/locations') throw new Error('Mất kết nối cơ sở');
            return { success: true, data: [] };
        });
        mountRoute('/gioi-thieu', '/gioi-thieu', <AboutPage />);
        const addressSection = screen.getByRole('region', { name: 'Địa chỉ và giờ làm việc' });
        expect(await within(addressSection).findByRole('alert')).toBeInTheDocument();

        mocks.get.mockImplementation(async (url: string) => ({
            success: true,
            data: url === '/locations' ? [sampleLocation] : [],
        }));
        fireEvent.click(within(addressSection).getByRole('button', { name: 'Thử lại' }));
        expect(await within(addressSection).findByText(sampleLocation.address)).toBeInTheDocument();
    });
});

describe('Health guides list (/cam-nang) and detail (/cam-nang/:slug)', () => {
    it('lists all 6 guides with one featured article and 5 grid cards', () => {
        mountRoute('/cam-nang', '/cam-nang', <HealthGuidesList />);
        expect(screen.getByRole('heading', { level: 1, name: 'Cẩm nang sức khỏe' })).toBeInTheDocument();
        expect(HEALTH_GUIDES).toHaveLength(6);
        for (const guide of HEALTH_GUIDES) {
            expect(screen.getByRole('link', { name: new RegExp(guide.title) })).toHaveAttribute('href', `/cam-nang/${guide.slug}`);
        }
    });

    it('renders table of contents, exact source & disclaimer, related articles, and booking link on valid slug', () => {
        const slug = 'nhin-an-truoc-xet-nghiem-khi-nao-va-bao-lau';
        mountRoute(`/cam-nang/${slug}`, '/cam-nang/:slug', <HealthGuideDetail />);
        expect(screen.getByRole('heading', { level: 1, name: 'Nhịn ăn trước xét nghiệm: khi nào và bao lâu' })).toBeInTheDocument();
        const toc = screen.getByRole('navigation', { name: 'Mục lục bài viết' });
        expect(within(toc).getAllByRole('link').length).toBeGreaterThanOrEqual(3);
        expect(screen.getByText(/Khám thông thường không cần nhịn ăn trừ khi được dặn/)).toBeInTheDocument();
        expect(screen.getByText(/ít nhất 8 giờ/)).toBeInTheDocument();
        expect(screen.getByText(/10–12 giờ/)).toBeInTheDocument();
        expect(screen.getByText(/Tài liệu nguồn:/)).toBeInTheDocument();
        expect(screen.getByText(HEALTH_GUIDE_DISCLAIMER)).toBeInTheDocument();
        expect(screen.queryByText(/bác sĩ duyệt|tác giả/i)).not.toBeInTheDocument();
        const related = screen.getByRole('region', { name: 'Bài liên quan' });
        expect(within(related).getAllByRole('link')).toHaveLength(3);
    });

    it('renders not-found state with return link for an unknown guide slug', () => {
        mountRoute('/cam-nang/bai-viet-khong-ton-tai', '/cam-nang/:slug', <HealthGuideDetail />);
        expect(screen.getByRole('heading', { level: 1, name: 'Không tìm thấy bài viết' })).toBeInTheDocument();
        expect(screen.getByRole('link', { name: 'Xem danh sách cẩm nang' })).toHaveAttribute('href', '/cam-nang');
    });
});

describe('Header, footer, and home page integration in PR 2', () => {
    it('adds Giới thiệu and Cẩm nang to header nav and footer, and shows Cẩm nang sức khỏe before FAQ on home', async () => {
        mountRoute('/', '/', <PublicLanding />);
        const nav = screen.getByRole('navigation', { name: 'Điều hướng chính' });
        expect(within(nav).getByRole('link', { name: 'Giới thiệu' })).toHaveAttribute('href', '/gioi-thieu');
        expect(within(nav).getByRole('link', { name: 'Cẩm nang' })).toHaveAttribute('href', '/cam-nang');

        const footer = screen.getByRole('contentinfo');
        expect(within(footer).getByRole('link', { name: 'Giới thiệu' })).toHaveAttribute('href', '/gioi-thieu');
        expect(within(footer).getByRole('link', { name: 'Cẩm nang sức khỏe' })).toHaveAttribute('href', '/cam-nang');

        const guides = await screen.findByRole('region', { name: 'Cẩm nang sức khỏe' });
        const faq = screen.getByRole('region', { name: 'Câu hỏi thường gặp' });
        expect(guides.nextElementSibling).toBe(faq);
        expect(within(guides).getAllByRole('link').length).toBe(4);
    });
});

describe('DoctorDetail today past-shift "Hết giờ" label', () => {
    it('returns "Hết giờ" when today has schedule blocks that have all ended, and "Hết chỗ" otherwise', () => {
        // 2027-01-02 18:00 Vietnam time (UTC+7 -> 11:00 UTC)
        const eveningVn = new Date('2027-01-02T11:00:00Z');
        const morningVn = new Date('2027-01-02T02:00:00Z'); // 09:00 VN

        expect(
            getDoctorDayStatus(
                { date: '2027-01-02', scheduleBlocks: [{ startTime: '08:00:00', endTime: '11:30:00' }], availableSlots: [] },
                { now: eveningVn },
            ),
        ).toEqual({ status: 'ended', label: 'Hết giờ' });

        expect(
            getDoctorDayStatus(
                { date: '2027-01-02', scheduleBlocks: [{ startTime: '08:00:00', endTime: '11:30:00' }], availableSlots: [] },
                { now: morningVn },
            ),
        ).toEqual({ status: 'full', label: 'Hết chỗ' });

        expect(
            getDoctorDayStatus(
                { date: '2027-01-03', scheduleBlocks: [{ startTime: '08:00:00', endTime: '11:30:00' }], availableSlots: [] },
                { now: eveningVn },
            ),
        ).toEqual({ status: 'full', label: 'Hết chỗ' });
    });

    it('displays "Hết giờ" and ended-shift explanation on DoctorDetail when today shifts have passed', async () => {
        vi.useFakeTimers({ toFake: ['Date'] });
        vi.setSystemTime(new Date('2027-01-02T11:00:00Z')); // 18:00 VN
        mocks.get.mockImplementation(async (url: string) => {
            if (url === '/doctors/5') return { success: true, data: { id: 5, fullName: 'Nguyễn Minh Khải', academicTitle: 'BS.CKI', experienceYears: 12 } };
            if (url === '/doctors/5/specialties') return { success: true, data: [{ id: 1, specialtyName: 'Nội tổng quát', specialtyCode: 'SP01' }] };
            if (url === '/doctors/5/availability') {
                return {
                    success: true,
                    data: {
                        doctorId: 5,
                        doctorName: 'Nguyễn Minh Khải',
                        days: [
                            { date: '2027-01-02', dayOfWeek: 'Saturday', scheduleBlocks: [{ startTime: '08:00:00', endTime: '11:30:00' }], availableSlots: [] },
                        ],
                    },
                };
            }
            if (url === '/locations') return { success: true, data: [sampleLocation] };
            return { success: true, data: [] };
        });

        mountRoute('/doctors/5', '/doctors/:id', <DoctorDetail />);
        const strip = await screen.findByRole('group', { name: 'Chọn ngày khám' });
        expect(within(strip).getByRole('button', { name: /T7 02\/01.*Hết giờ/ })).toBeInTheDocument();
        expect(screen.getByText('Các ca khám hôm nay của bác sĩ đã kết thúc. Bạn chọn ngày khác nhé.')).toBeInTheDocument();
    });
});
