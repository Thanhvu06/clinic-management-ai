import { createRef } from 'react';
import { act, cleanup, fireEvent, render, screen, within } from '@testing-library/react';
import { ConfigProvider } from 'antd';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { AssistantLauncher } from '../components/assistant/AssistantLauncher';
import { ChatProvider } from '../contexts/ChatContext';
import { PublicLayout } from '../layouts/PublicLayout';
import { DoctorsList } from '../pages/public/DoctorsList';
import { HealthPackageDetail } from '../pages/public/HealthPackageDetail';
import { HealthGuideDetail } from '../pages/public/guides/HealthGuideDetail';
import { HEALTH_GUIDES } from '../pages/public/guides/healthGuidesData';
import { LandingFaq } from '../pages/public/landing/LandingFaq';
import '../theme/browserCompat';

const mocks = vi.hoisted(() => ({ get: vi.fn() }));
vi.mock('../api/axiosClient', () => ({ default: { get: mocks.get } }));
vi.mock('../auth/AuthContext', () => ({
    useAuth: () => ({ user: null, isAuthenticated: false, identityVersion: 1, logout: vi.fn() }),
}));

const EXPECTED_FASTING =
    'Nếu gói có xét nghiệm đường huyết lúc đói, nhịn ăn ít nhất 8 giờ; có xét nghiệm mỡ máu, nhịn ăn 10–12 giờ trước khi lấy máu. Được uống nước lọc. Làm theo hướng dẫn cụ thể của phòng khám.';

beforeEach(() => {
    mocks.get.mockReset();
    Object.defineProperty(window, 'scrollY', { value: 0, writable: true, configurable: true });
});

afterEach(() => {
    cleanup();
    vi.useRealTimers();
});

describe('1. Fasting guidance accuracy in HealthPackageDetail and LandingFaq', () => {
    it('shows the exact 8h / 10–12h fasting instructions on HealthPackageDetail without 6–8 tiếng', async () => {
        mocks.get.mockResolvedValue({
            success: true,
            data: {
                id: 1,
                code: 'PKG01',
                name: 'Gói khám sức khỏe tổng quát tiêu chuẩn',
                price: 1250000,
                includedServices: ['Xét nghiệm đường huyết', 'Xét nghiệm mỡ máu'],
            },
        });

        render(
            <ConfigProvider theme={{ token: { motion: false } }}>
                <MemoryRouter initialEntries={['/health-packages/1']}>
                    <Routes>
                        <Route path="/health-packages/:id" element={<HealthPackageDetail />} />
                    </Routes>
                </MemoryRouter>
            </ConfigProvider>,
        );

        const prepare = await screen.findByRole('region', { name: 'Chuẩn bị trước khi khám' });
        expect(prepare).toHaveTextContent(EXPECTED_FASTING);
        expect(prepare).not.toHaveTextContent(/6–8 tiếng|6-8 tiếng/);
    });

    it('shows the updated fasting guidance and records reminder in LandingFaq', () => {
        render(
            <ConfigProvider theme={{ token: { motion: false } }}>
                <MemoryRouter>
                    <LandingFaq />
                </MemoryRouter>
            </ConfigProvider>,
        );

        const pkgQuestion = screen.getByRole('button', { name: 'Khám gói sức khỏe cần chuẩn bị gì?' });
        fireEvent.click(pkgQuestion);
        expect(
            screen.getByText(`${EXPECTED_FASTING} Mang theo kết quả khám và đơn thuốc đang dùng nếu có.`),
        ).toBeVisible();
        expect(screen.queryByText(/6–8 tiếng|6-8 tiếng/)).not.toBeInTheDocument();
    });
});

describe('3. Floating chat launcher scroll hide/show behavior on mobile', () => {
    it('hides while scrolling down past 40px and reappears on scroll stop or scroll up', () => {
        vi.useFakeTimers();
        const launcherRef = createRef<HTMLButtonElement>();
        render(
            <MemoryRouter initialEntries={['/']}>
                <AssistantLauncher launcherRef={launcherRef} label="Mở trợ lý AI" onOpen={vi.fn()} />
            </MemoryRouter>,
        );

        const button = screen.getByRole('button', { name: 'Mở trợ lý AI' });
        const container = button.parentElement!;
        expect(container).not.toHaveAttribute('data-scroll-hidden');

        // Cuộn xuống quá 40px -> ẩn
        Object.defineProperty(window, 'scrollY', { value: 120, writable: true, configurable: true });
        fireEvent.scroll(window);
        expect(container).toHaveAttribute('data-scroll-hidden', 'true');

        // Dừng cuộn -> hiện lại sau thời gian chờ ngắn
        act(() => {
            vi.advanceTimersByTime(520);
        });
        expect(container).not.toHaveAttribute('data-scroll-hidden');

        // Cuộn xuống lại rồi cuộn ngược lên -> hiện lại ngay lập tức
        Object.defineProperty(window, 'scrollY', { value: 260, writable: true, configurable: true });
        fireEvent.scroll(window);
        expect(container).toHaveAttribute('data-scroll-hidden', 'true');

        Object.defineProperty(window, 'scrollY', { value: 200, writable: true, configurable: true });
        fireEvent.scroll(window);
        expect(container).not.toHaveAttribute('data-scroll-hidden');
    });
});

describe('4 & 5. Guides sources without .md, ribbon compact hours, and non-redundant DoctorCard bio', () => {
    it('removes .md filenames from all health guide sources while keeping document titles', () => {
        for (const guide of HEALTH_GUIDES) {
            expect(guide.sourceDocs.length).toBeGreaterThan(0);
            for (const source of guide.sourceDocs) {
                expect(source).not.toMatch(/\.md\b/i);
            }
        }

        render(
            <ConfigProvider theme={{ token: { motion: false } }}>
                <MemoryRouter initialEntries={['/cam-nang/nhin-an-truoc-xet-nghiem-khi-nao-va-bao-lau']}>
                    <Routes>
                        <Route path="/cam-nang/:slug" element={<HealthGuideDetail />} />
                    </Routes>
                </MemoryRouter>
            </ConfigProvider>,
        );

        expect(screen.getByText(/Chuẩn bị xét nghiệm và chẩn đoán hình ảnh/)).toBeInTheDocument();
        expect(screen.queryByText(/\.md/)).not.toBeInTheDocument();
    });

    it('omits redundant experience sentence on DoctorCard when experienceYears is shown, while keeping distinct bios', async () => {
        mocks.get.mockImplementation(async (url: string) => {
            if (url === '/doctors') {
                return {
                    success: true,
                    data: [
                        {
                            id: 1,
                            fullName: 'Bùi Hải Yến',
                            academicTitle: 'TS.BS',
                            specialtyName: 'Nội tiết',
                            experienceYears: 20,
                            description: 'Bác sĩ chuyên khoa tại ClinicCare AI với 20 năm kinh nghiệm trong lĩnh vực Nội tiết.',
                        },
                        {
                            id: 2,
                            fullName: 'Nguyễn Minh Khải',
                            academicTitle: 'BS.CKI',
                            specialtyName: 'Nội tổng quát',
                            experienceYears: 12,
                            description: 'Chuyên sâu tầm soát bệnh lý chuyển hóa và tăng huyết áp.',
                        },
                    ],
                };
            }
            if (url === '/specialties') return { success: true, data: [{ id: 1, specialtyName: 'Nội tiết' }] };
            return { success: true, data: [] };
        });

        render(
            <ConfigProvider theme={{ token: { motion: false } }}>
                <MemoryRouter initialEntries={['/doctors']}>
                    <DoctorsList />
                </MemoryRouter>
            </ConfigProvider>,
        );

        const card1 = (await screen.findByRole('heading', { level: 2, name: 'TS.BS Bùi Hải Yến' })).closest('article')!;
        expect(within(card1).getByText('20 năm kinh nghiệm')).toBeInTheDocument();
        expect(within(card1).queryByText(/Bác sĩ chuyên khoa tại ClinicCare AI với 20 năm/)).not.toBeInTheDocument();

        const card2 = screen.getByRole('heading', { level: 2, name: 'BS.CKI Nguyễn Minh Khải' }).closest('article')!;
        expect(within(card2).getByText('12 năm kinh nghiệm')).toBeInTheDocument();
        expect(within(card2).getByText('Chuyên sâu tầm soát bệnh lý chuyển hóa và tăng huyết áp.')).toBeInTheDocument();
    });

    it('renders compact opening hours in the top ribbon with full opening hours as accessible label', async () => {
        const fullHours = 'Thứ 2 – Thứ 6: 08:00–11:30, 13:30–17:00 · Thứ 7: 08:00–11:30 · Chủ nhật nghỉ';
        mocks.get.mockResolvedValue({
            success: true,
            data: [{ id: 1, name: 'ClinicCare', phone: '0900 000 020', address: 'Số 20 Trần Văn Ơn', openingHours: fullHours }],
        });

        render(
            <ConfigProvider theme={{ token: { motion: false } }}>
                <ChatProvider>
                    <MemoryRouter initialEntries={['/']}>
                        <Routes>
                            <Route element={<PublicLayout />}>
                                <Route path="/" element={<p>Nội dung</p>} />
                            </Route>
                        </Routes>
                    </MemoryRouter>
                </ChatProvider>
            </ConfigProvider>,
        );

        const hoursEl = await screen.findByLabelText(fullHours);
        expect(hoursEl).toHaveTextContent('T2–T6 08:00–11:30, 13:30–17:00 · T7 08:00–11:30');
    });
});
