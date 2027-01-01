import { cleanup, fireEvent, render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import axiosClient from '../api/axiosClient';
import { packageImage } from '../pages/public/landing/landingImages';
import { LocationSection } from '../pages/public/landing/LocationSection';
import { specialtyImage } from '../pages/public/landing/specialtyImages';
import { LocationsList } from '../pages/public/LocationsList';
import { SpecialtiesList } from '../pages/public/SpecialtiesList';

vi.mock('../api/axiosClient', () => ({ default: { get: vi.fn() } }));
beforeEach(() => vi.clearAllMocks());
afterEach(cleanup);

const location = (id: number, city: string) => ({ id, code: `CS${id}`, name: `Cơ sở ${id}`, address: 'Số 1', city }) as never;

describe('Chọn ảnh theo nguyên từ', () => {
    it('does not show a pediatric photo for "Truyền nhiễm"', () => {
        expect(specialtyImage('Truyền nhiễm').src).toBe('/images/quy-trinh/kham-benh.webp');
        expect(packageImage('Gói tầm soát truyền nhiễm')).toBeUndefined();
    });

    it('still matches whole words in any case, order, punctuation or Unicode form', () => {
        expect(specialtyImage('Khoa NHI').src).toContain('nhi-khoa');
        expect(specialtyImage('Tai-Mũi-Họng').src).toContain('tai-mui-hong');
        expect(specialtyImage('Tim mạch'.normalize('NFD')).src).toContain('tim-mach');
        expect(packageImage('Khám gan, mật')).toContain('goi-gan-mat');
        expect(packageImage('Gói nhi')).toContain('goi-nhi-khoa');
    });
});

describe('Ảnh cơ sở', () => {
    it('keeps the same labelled photo for a location after filtering', async () => {
        vi.mocked(axiosClient.get).mockResolvedValue({ success: true, data: [location(1, 'Hà Nội'), location(2, 'Đà Nẵng')] });
        render(<MemoryRouter><LocationsList /></MemoryRouter>);
        const photo = () => within(screen.getByRole('heading', { name: 'Cơ sở 2' }).closest<HTMLElement>('[class*="location"]:has(figure)')!).getByRole('img').getAttribute('src');
        await screen.findByRole('heading', { name: 'Cơ sở 2' });
        expect(screen.getAllByText('Ảnh minh họa')).toHaveLength(2);
        const before = photo();
        fireEvent.click(screen.getByRole('button', { name: 'Đà Nẵng' }));
        expect(screen.queryByRole('heading', { name: 'Cơ sở 1' })).not.toBeInTheDocument();
        expect(photo()).toBe(before);
    });

    it('labels the landing photo too', () => {
        render(<MemoryRouter><LocationSection locations={[location(1, 'Hà Nội')]} /></MemoryRouter>);
        expect(screen.getByRole('figure')).toHaveTextContent('Ảnh minh họa');
    });
});

it('tells which specialties the assistant can suggest', async () => {
    const specialty = (id: number, aiEnabled: boolean) => ({ id, specialtyCode: `K${id}`, specialtyName: `Khoa ${id}`, description: '', aiEnabled });
    vi.mocked(axiosClient.get).mockResolvedValue({ success: true, data: [specialty(1, true), specialty(2, false)] });
    render(<MemoryRouter><SpecialtiesList /></MemoryRouter>);
    expect(await screen.findAllByText('Trợ lý AI có thể gợi ý khoa này')).toHaveLength(1);
});
