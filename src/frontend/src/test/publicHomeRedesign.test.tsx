import { existsSync, readFileSync } from 'node:fs';
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { ConfigProvider } from 'antd';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ChatProvider } from '../contexts/ChatContext';
import { PublicLayout } from '../layouts/PublicLayout';
import { PublicLanding } from '../pages/public/PublicLanding';
import { PublicCarousel } from '../components/public/motion/PublicCarousel';
import { Reveal } from '../components/public/motion/Reveal';
import { AnimatedCounter } from '../components/public/motion/AnimatedCounter';
import { SpecialtySection } from '../pages/public/landing/SpecialtySection';
import '../theme/browserCompat';

const mocks = vi.hoisted(() => ({ get: vi.fn() }));
vi.mock('../api/axiosClient', () => ({ default: { get: mocks.get } }));
vi.mock('../auth/AuthContext', () => ({
    useAuth: () => ({ user: null, isAuthenticated: false, identityVersion: 1, logout: vi.fn() }),
}));

const sampleSpecialties = [
    { id: 1, specialtyName: 'Nội tổng quát', description: 'Khám nội khoa' },
    { id: 2, specialtyName: 'Nhi khoa', description: 'Khám cho trẻ em' },
    { id: 3, specialtyName: 'Sản phụ khoa', description: 'Khám thai định kỳ' },
    { id: 4, specialtyName: 'Da liễu', description: 'Khám các bệnh về da' },
];

const sampleDoctors = [
    { id: 10, fullName: 'Nguyễn Minh Khải', academicTitle: 'BS.CKI', specialtyName: 'Nội tổng quát', experienceYears: 12 },
    { id: 11, fullName: 'Trần Thu Hà', academicTitle: 'BS', specialtyName: 'Sản phụ khoa', experienceYears: 7 },
];

const samplePackages = [
    { id: 1, name: 'Gói khám sức khỏe tổng quát tiêu chuẩn', price: 1250000, includedServices: ['Khám nội', 'Xét nghiệm máu'] },
    { id: 2, name: 'Gói khám sức khỏe nhi khoa', price: 950000, includedServices: ['Khám nhi'] },
];

const sampleLocation = {
    id: 1,
    name: 'Phòng khám đa khoa ClinicCare AI – Thủ Dầu Một',
    address: 'Số 20 Trần Văn Ơn, Thủ Dầu Một',
    openingHours: 'Thứ 2 – Thứ 6: 08:00–17:00',
    phone: '0900 000 020',
    upcomingClosedDays: [{ closedDate: '2027-01-04', reason: 'Nghỉ bù Tết Dương lịch' }],
};

const originalMatchMedia = window.matchMedia;
const originalIntersectionObserver = window.IntersectionObserver;

function mockMatchMedia(matchesMap: Record<string, boolean>) {
    window.matchMedia = ((query: string) => ({
        matches: Object.entries(matchesMap).some(([key, value]) => value && query.includes(key)),
        media: query,
        onchange: null,
        addEventListener: vi.fn(),
        removeEventListener: vi.fn(),
        addListener: vi.fn(),
        removeListener: vi.fn(),
        dispatchEvent: vi.fn(),
    })) as unknown as typeof window.matchMedia;
}

const mountLayout = (child: React.ReactNode = <p>Trang mẫu</p>) =>
    render(
        <ConfigProvider theme={{ token: { motion: false } }}>
            <ChatProvider>
                <MemoryRouter initialEntries={['/']}>
                    <Routes>
                        <Route element={<PublicLayout />}>
                            <Route path="/" element={child} />
                            <Route path="*" element={<p>Trang đích</p>} />
                        </Route>
                    </Routes>
                </MemoryRouter>
            </ChatProvider>
        </ConfigProvider>,
    );

beforeEach(() => {
    mocks.get.mockReset();
    mockMatchMedia({ 'hover: hover': true, 'prefers-reduced-motion: reduce': false });
    mocks.get.mockImplementation(async (url: string) => {
        if (url === '/specialties') return { success: true, data: sampleSpecialties };
        if (url === '/doctors') return { success: true, data: sampleDoctors };
        if (url === '/health-packages') return { success: true, data: samplePackages };
        if (url === '/locations') return { success: true, data: [sampleLocation] };
        if (url === '/public/medicines') return { success: true, data: { items: [] } };
        return { success: true, data: [] };
    });
});

afterEach(() => {
    cleanup();
    window.matchMedia = originalMatchMedia;
    window.IntersectionObserver = originalIntersectionObserver;
});

describe('Public header dropdowns and utility ribbon', () => {
    it('renders clinic phone, hours, closed days, and address in the top ribbon from API', async () => {
        mountLayout();
        const banner = screen.getByRole('banner');
        await waitFor(() => expect(banner.previousElementSibling).toBeTruthy());
        const ribbon = banner.previousElementSibling as HTMLElement;
        expect(within(ribbon).getByRole('link', { name: '0900 000 020' })).toHaveAttribute('href', 'tel:0900000020');
        expect(within(ribbon).getByText(sampleLocation.openingHours)).toBeInTheDocument();
        expect(within(ribbon).getByText(sampleLocation.address)).toBeInTheDocument();
        expect(within(ribbon).getByText(/Ngày nghỉ sắp tới: 04\/01\/2027 \(Nghỉ bù Tết Dương lịch\)/)).toBeInTheDocument();
    });

    it('opens Chuyên khoa and Dịch vụ dropdowns by mouse hover and keyboard, and closes on Escape', async () => {
        mountLayout();
        const nav = screen.getByRole('navigation', { name: 'Điều hướng chính' });
        const specBtn = within(nav).getByRole('button', { name: 'Chuyên khoa' });

        // Hover opens specialties dropdown and loads API data
        fireEvent.mouseEnter(specBtn.parentElement!);
        expect(specBtn).toHaveAttribute('aria-expanded', 'true');
        expect(await within(nav).findByRole('link', { name: 'Nội tổng quát' })).toHaveAttribute('href', '/specialties/1');
        expect(within(nav).getByRole('link', { name: 'Nhi khoa' })).toHaveAttribute('href', '/specialties/2');

        // Escape closes dropdown and returns focus to trigger
        fireEvent.keyDown(window, { key: 'Escape' });
        expect(specBtn).toHaveAttribute('aria-expanded', 'false');
        expect(document.activeElement).toBe(specBtn);

        // Keyboard ArrowDown opens Dịch vụ dropdown
        const servicesBtn = within(nav).getByRole('button', { name: 'Dịch vụ' });
        fireEvent.keyDown(servicesBtn, { key: 'ArrowDown' });
        expect(servicesBtn).toHaveAttribute('aria-expanded', 'true');
        expect(within(nav).getByRole('link', { name: 'Gói khám' })).toHaveAttribute('href', '/health-packages');
        expect(within(nav).getByRole('link', { name: 'Bảng giá thuốc' })).toHaveAttribute('href', '/medicines');
        fireEvent.click(within(nav).getByRole('button', { name: 'Tra cứu lịch hẹn' }));
        expect(screen.getByPlaceholderText(/LH0001/)).toBeInTheDocument();
    });

    it('retries when Chuyên khoa dropdown API fails', async () => {
        mocks.get.mockImplementation(async (url: string) => {
            if (url === '/specialties') throw new Error('Mất kết nối chuyên khoa');
            if (url === '/locations') return { success: true, data: [sampleLocation] };
            return { success: true, data: [] };
        });
        mountLayout();
        const nav = screen.getByRole('navigation', { name: 'Điều hướng chính' });
        fireEvent.click(within(nav).getByRole('button', { name: 'Chuyên khoa' }));
        expect(await within(nav).findByRole('alert')).toBeInTheDocument();

        mocks.get.mockImplementation(async (url: string) => ({
            success: true,
            data: url === '/specialties' ? sampleSpecialties : url === '/locations' ? [sampleLocation] : [],
        }));
        fireEvent.click(within(nav).getByRole('button', { name: 'Thử lại' }));
        expect(await within(nav).findByRole('link', { name: 'Da liễu' })).toBeInTheDocument();
    });

    it('expands Chuyên khoa and Dịch vụ accordions inside the mobile menu', async () => {
        mountLayout();
        fireEvent.click(screen.getByRole('button', { name: 'Mở thực đơn điều hướng' }));
        const drawer = document.querySelector('[data-site-menu="open"]') as HTMLElement;
        expect(drawer).toBeTruthy();

        const mobileSpecBtn = within(drawer).getByRole('button', { name: 'Chuyên khoa' });
        fireEvent.click(mobileSpecBtn);
        expect(mobileSpecBtn).toHaveAttribute('aria-expanded', 'true');
        expect(await within(drawer).findByRole('link', { name: 'Sản phụ khoa' })).toHaveAttribute('href', '/specialties/3');

        const mobileServBtn = within(drawer).getByRole('button', { name: 'Dịch vụ' });
        fireEvent.click(mobileServBtn);
        expect(within(drawer).getByRole('link', { name: 'Gói khám' })).toBeInTheDocument();
        expect(within(drawer).getByRole('link', { name: 'Bảng giá thuốc' })).toBeInTheDocument();
    });
});

describe('API counts and failure handling on redesigned landing', () => {
    it('shows real specialty, doctor, and package counts from API', async () => {
        mountLayout(<PublicLanding />);
        const stats = await screen.findByLabelText('Số liệu chuyên khoa và bác sĩ');
        expect(stats).toHaveTextContent('4');
        expect(stats).toHaveTextContent('Chuyên khoa');
        expect(stats).toHaveTextContent('2');
        expect(stats).toHaveTextContent('Bác sĩ');

        const pkgSection = screen.getByRole('region', { name: 'Gói khám' });
        expect(pkgSection).toHaveTextContent(/Hiện triển khai\s*2/);
    });

    it('omits the API stat badge cleanly when specialty and doctor APIs fail', async () => {
        mocks.get.mockImplementation(async (url: string) => {
            if (url === '/specialties' || url === '/doctors') throw new Error('API down');
            if (url === '/locations') return { success: true, data: [sampleLocation] };
            if (url === '/public/medicines') return { success: true, data: { items: [] } };
            return { success: true, data: [] };
        });
        mountLayout(<PublicLanding />);
        await screen.findByRole('heading', { level: 2, name: 'Khám theo hẹn, không phải chờ đoán' });
        await waitFor(() => expect(screen.queryByRole('status', { name: 'Đang tải thông tin phòng khám' })).not.toBeInTheDocument());
        expect(screen.queryByLabelText('Số liệu chuyên khoa và bác sĩ')).not.toBeInTheDocument();
        expect(screen.getByRole('heading', { level: 2, name: 'Câu hỏi thường gặp' })).toBeInTheDocument();
    });
});

describe('Shared PublicCarousel and SpecialtySection mode toggle', () => {
    const items = [
        { key: 'a', label: 'Tấm 1', content: <div>Nội dung tấm 1</div> },
        { key: 'b', label: 'Tấm 2', content: <div>Nội dung tấm 2</div> },
        { key: 'c', label: 'Tấm 3', content: <div>Nội dung tấm 3</div> },
    ];

    it('supports keyboard ArrowRight/ArrowLeft navigation and Pause toggle without relying on timers', () => {
        render(<PublicCarousel ariaLabel="Băng thử nghiệm" items={items} variant="slide" autoPlayMs={5000} />);
        const region = screen.getByRole('region', { name: 'Băng thử nghiệm' });
        expect(region).toHaveAttribute('data-auto-running', 'true');
        expect(screen.getByRole('button', { name: 'Chuyển tới Tấm 1' })).toHaveAttribute('aria-current', 'true');

        fireEvent.keyDown(region, { key: 'ArrowRight' });
        expect(screen.getByRole('button', { name: 'Chuyển tới Tấm 2' })).toHaveAttribute('aria-current', 'true');

        fireEvent.keyDown(region, { key: 'ArrowLeft' });
        expect(screen.getByRole('button', { name: 'Chuyển tới Tấm 1' })).toHaveAttribute('aria-current', 'true');

        fireEvent.click(screen.getByRole('button', { name: 'Tạm dừng' }));
        expect(region).toHaveAttribute('data-auto-running', 'false');
        expect(screen.getByRole('button', { name: 'Tiếp tục' })).toBeInTheDocument();
    });

    it('disables autoplay under prefers-reduced-motion: reduce', () => {
        mockMatchMedia({ 'prefers-reduced-motion: reduce': true });
        render(<PublicCarousel ariaLabel="Băng giảm chuyển động" items={items} variant="slide" autoPlayMs={5000} />);
        const region = screen.getByRole('region', { name: 'Băng giảm chuyển động' });
        expect(region).toHaveAttribute('data-auto-running', 'false');
        expect(screen.getByRole('button', { name: 'Tiếp tục' })).toBeInTheDocument();
    });

    it('switches SpecialtySection between coverflow carousel and grid view', () => {
        render(
            <ChatProvider>
                <MemoryRouter>
                    <SpecialtySection specialties={sampleSpecialties} />
                </MemoryRouter>
            </ChatProvider>,
        );
        expect(screen.getByRole('region', { name: 'Danh sách chuyên khoa nổi bật' })).toBeInTheDocument();
        fireEvent.click(screen.getByRole('button', { name: 'Xem dạng lưới' }));
        expect(screen.queryByRole('region', { name: 'Danh sách chuyên khoa nổi bật' })).not.toBeInTheDocument();
        expect(screen.getByRole('button', { name: 'Xem dạng băng trượt' })).toBeInTheDocument();
    });
});

describe('Graceful fallback when IntersectionObserver is unavailable', () => {
    it('renders Reveal and AnimatedCounter content immediately visible without IntersectionObserver', () => {
        // @ts-expect-error simulating environment without IntersectionObserver
        window.IntersectionObserver = undefined;

        render(
            <div>
                <Reveal direction="up">
                    <p>Nội dung luôn hiển thị</p>
                </Reveal>
                <AnimatedCounter value={11} suffix=" chuyên khoa" />
            </div>,
        );

        const text = screen.getByText('Nội dung luôn hiển thị');
        expect(text.parentElement).toHaveAttribute('data-reveal', 'static');
        expect(screen.getByText('11 chuyên khoa', { selector: '.visually-hidden' })).toBeInTheDocument();
    });
});

describe('Local Be Vietnam Pro font assets and OFL license', () => {
    it('bundles local Vietnamese woff2 fonts for weights 400-700 with OFL license and swap display', () => {
        expect(existsSync('public/fonts/OFL.txt')).toBe(true);
        for (const weight of [400, 500, 600, 700]) {
            expect(existsSync(`public/fonts/be-vietnam-pro-${weight}-vietnamese.woff2`)).toBe(true);
            expect(existsSync(`public/fonts/be-vietnam-pro-${weight}-latin.woff2`)).toBe(true);
        }
        const css = readFileSync('src/index.css', 'utf8');
        expect(css).toContain("font-family: 'Be Vietnam Pro'");
        expect(css).toContain('font-display: swap');
        expect(css).not.toMatch(/fonts\.googleapis\.com|fonts\.gstatic\.com/);
    });
});
