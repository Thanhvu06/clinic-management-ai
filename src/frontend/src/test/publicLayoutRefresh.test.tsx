import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ChatProvider } from '../contexts/ChatContext';
import { PublicLayout } from '../layouts/PublicLayout';
import { DoctorsList } from '../pages/public/DoctorsList';
import { HealthPackagesList } from '../pages/public/HealthPackagesList';
import { LocationsList } from '../pages/public/LocationsList';
import { MedicinePrices } from '../pages/public/MedicinePrices';
import { SearchResults } from '../pages/public/SearchResults';
import { SpecialtiesList } from '../pages/public/SpecialtiesList';
import { SpecialtyDetail } from '../pages/public/SpecialtyDetail';
import '../theme/browserCompat';

const mocks = vi.hoisted(() => ({ get: vi.fn(), role: null as string | null }));
vi.mock('../api/axiosClient', () => ({ default: { get: mocks.get } }));
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({
    user: mocks.role ? { role: mocks.role, fullName: 'Người bệnh' } : null, isAuthenticated: Boolean(mocks.role), identityVersion: 1, logout: vi.fn(),
}) }));

const endocrine = 'Khám và điều trị bệnh lý tiểu đường, tuyến giáp và rối loạn nội tiết';
const specialties = [
    { id: 6, specialtyCode: 'SP06', specialtyName: 'Tim mạch', description: 'Kiểm tra huyết áp', aiEnabled: true },
    { id: 9, specialtyCode: 'SP09', specialtyName: 'Nội tiết', description: endocrine, aiEnabled: false },
];
const doctors = [{ id: 7, fullName: 'Nguyễn Văn An', academicTitle: 'BS', experienceYears: 12 }, { id: 8, fullName: 'Trần Thị Bình', experienceYears: 5 }];
const slot = (slotId: number, doctorId: number, slotDate: string, startTime: string) => ({ slotId, doctorId, slotDate, startTime, endTime: '18:00:00' });
const slots: Record<number, unknown[]> = {
    7: [slot(70, 7, '2026-10-26', '08:00:00'), slot(71, 7, '2026-10-26', '09:30:00'), slot(72, 7, '2026-10-28', '08:00:00'), slot(73, 7, '2026-10-24', '07:00:00')],
    8: [slot(80, 8, '2026-10-26', '08:00:00'), slot(81, 8, '2026-10-26', '09:00:00')],
};
const clinic = { id: 1, name: 'Phòng khám', address: '12 Lê Lợi', city: 'Bình Dương', phone: '0901 234 567', openingHours: '08:00–16:00', isActive: true };
let failSlots = false;

beforeEach(() => {
    mocks.role = null; failSlots = false;
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(new Date('2026-10-24T01:30:00Z'));
    mocks.get.mockReset();
    mocks.get.mockImplementation(async (url: string) => {
        const slotOwner = /^\/doctors\/(\d+)\/available-slots/.exec(url);
        if (slotOwner && failSlots) throw { status: 503, message: 'Máy chủ bận' };
        return { success: true, data: slotOwner ? slots[Number(slotOwner[1])] ?? []
            : url === '/specialties' ? specialties : url === '/specialties/9' ? specialties[1]
                : url === '/specialties/9/doctors?page=1&pageSize=20' ? doctors : url === '/locations' ? [clinic]
                    : url === '/public/medicines' ? { items: [], totalItems: 0 } : [] };
    });
});
afterEach(() => { cleanup(); vi.useRealTimers(); });

const mount = (route: string, path: string, page: React.ReactNode) => render(<ChatProvider><MemoryRouter initialEntries={[route]}>
    <Routes><Route element={<PublicLayout />}><Route path={path} element={page} /></Route></Routes>
</MemoryRouter></ChatProvider>);
const specialtyPage = () => mount('/specialties/9', '/specialties/:id', <SpecialtyDetail />);

describe('Giờ trống sớm nhất ở trang chuyên khoa', () => {
    it('offers the three earliest future times of the department and opens booking with that slot', async () => {
        specialtyPage();
        const card = await screen.findByRole('region', { name: 'Giờ trống sớm nhất' });
        await within(card).findByRole('link', { name: /08:00 · Thứ Hai, 26\/10/ });
        const links = within(card).getAllByRole('listitem').map(item => within(item).getByRole('link'));
        expect(links.map(link => link.getAttribute('href'))).toEqual([
            '/patient/book?specialtyId=9&doctorId=7&date=2026-10-26&slotId=70',
            '/patient/book?specialtyId=9&doctorId=8&date=2026-10-26&slotId=81',
            '/patient/book?specialtyId=9&doctorId=7&date=2026-10-26&slotId=71',
        ]);
        expect(links[0]).toHaveTextContent('08:00 · Thứ Hai, 26/10');
        expect(links[0]).toHaveTextContent('BS. Nguyễn Văn An');
        expect(within(card).getByRole('link', { name: 'Xem tất cả giờ trống' })).toHaveAttribute('href', '/patient/book?specialtyId=9');
    });

    it('keeps a single booking button in the page body', async () => {
        specialtyPage();
        await screen.findByRole('heading', { level: 1, name: 'Nội tiết' });
        expect(within(screen.getByRole('main')).getAllByRole('link', { name: 'Đặt lịch khám' })).toHaveLength(1);
    });

    it('explains a failed load and retries it', async () => {
        failSlots = true;
        specialtyPage();
        const card = await screen.findByRole('region', { name: 'Giờ trống sớm nhất' });
        expect(await within(card).findByRole('alert')).toBeInTheDocument();
        failSlots = false;
        fireEvent.click(within(card).getByRole('button', { name: 'Thử lại' }));
        expect(await within(card).findByRole('link', { name: /09:30/ })).toBeInTheDocument();
        expect(within(card).getAllByRole('listitem')).toHaveLength(3);
    });
});

describe('Một kiểu đầu trang cho các danh sách công khai', () => {
    it.each([
        ['/specialties', <SpecialtiesList key="s" />, 'Chuyên khoa', 'Chuyên khoa'], ['/doctors', <DoctorsList key="d" />, 'Bác sĩ', 'Đội ngũ bác sĩ'],
        ['/health-packages', <HealthPackagesList key="p" />, 'Gói khám', 'Gói khám sức khỏe'], ['/medicines', <MedicinePrices key="m" />, 'Bảng giá thuốc', 'Tra cứu giá thuốc'],
        ['/locations', <LocationsList key="l" />, 'Cơ sở khám', 'Cơ sở khám'], ['/search', <SearchResults key="r" />, 'Tìm kiếm', 'Tìm kiếm'],
    ])('%s has the shared breadcrumb and one title', async (route, page, crumb, title) => {
        mount(route, route, page);
        const trail = await screen.findByRole('navigation', { name: 'Đường dẫn trang' });
        expect(trail).toHaveTextContent(`Trang chủ/${crumb}`);
        expect(within(trail).getByRole('link', { name: 'Trang chủ' })).toHaveAttribute('href', '/');
        expect(within(trail).getByText(crumb)).toHaveAttribute('aria-current', 'page');
        expect(screen.getAllByRole('heading', { level: 1 }).map(node => node.textContent)).toEqual([title]);
        await waitFor(() => expect(screen.queryByRole('status', { name: /Đang tải/ })).not.toBeInTheDocument());
    });

    it('shows the full endocrinology description in the list', async () => {
        mount('/specialties', '/specialties', <SpecialtiesList />);
        expect(await screen.findByText(endocrine)).toBeInTheDocument();
    });

    it('retries a failed specialty list instead of calling it empty', async () => {
        mocks.get.mockRejectedValueOnce({ status: 500, message: 'Máy chủ bận' });
        mount('/specialties', '/specialties', <SpecialtiesList />);
        fireEvent.click(await screen.findByRole('button', { name: 'Thử lại' }));
        expect(await screen.findByRole('heading', { level: 2, name: 'Tim mạch' })).toBeInTheDocument();
        expect(screen.queryByText('Không tìm thấy chuyên khoa phù hợp')).not.toBeInTheDocument();
    });

    it('fills a short search with other specialties and the assistant', async () => {
        mount('/search?q=tim', '/search', <SearchResults />);
        expect(await screen.findByRole('heading', { level: 3, name: 'Tim mạch' })).toBeInTheDocument();
        const others = screen.getByRole('navigation', { name: 'Chuyên khoa khác' });
        expect(within(others).getAllByRole('link').map(link => link.textContent)).toEqual(['Nội tiết']);
        expect(screen.getByRole('link', { name: 'Hỏi trợ lý AI nên khám chuyên khoa nào' })).toBeInTheDocument();
    });
});

describe('Menu và chân trang', () => {
    it('puts booking first in the phone menu', () => {
        mount('/', '/', <p>Trang</p>);
        const menu = document.querySelector('[class*="mobileMenu"]:not([class*="Header"])')!;
        expect(menu.querySelectorAll('a')[0]).toHaveTextContent('Đặt lịch khám');
        expect(menu.querySelectorAll('a')[0]).toHaveAttribute('href', '/patient/book');
    });

    it.each([['Patient', '/tro-ly'], [null, '/patient/ai-consultation']])('sends the assistant links of %s to %s', (role, path) => {
        mocks.role = role;
        mount('/', '/', <p>Trang</p>);
        for (const link of [...screen.getAllByRole('link', { name: 'Trợ lý AI' }), screen.getByRole('link', { name: 'Hỏi trợ lý AI' })]) expect(link).toHaveAttribute('href', path);
    });

    it('gives directions to the real clinic address in the footer', async () => {
        mount('/', '/', <p>Trang</p>);
        const region = await screen.findByRole('region', { name: 'Thông tin cơ sở khám' });
        expect(within(region).getByRole('link', { name: 'Chỉ đường' })).toHaveAttribute('href', 'https://www.google.com/maps/search/?api=1&query=12%20L%C3%AA%20L%E1%BB%A3i');
        expect(within(region).getByRole('link', { name: '0901 234 567' })).toHaveAttribute('href', 'tel:0901234567');
    });
});
