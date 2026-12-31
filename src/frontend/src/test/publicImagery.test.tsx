import { existsSync, readdirSync, readFileSync, statSync } from 'node:fs';
import { join } from 'node:path';
import { cleanup, render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AuthShell } from '../components/forms';
import { SpecialtySection } from '../pages/public/landing/SpecialtySection';
import { VisitSteps } from '../pages/public/landing/VisitSteps';
import { specialtyImage } from '../pages/public/landing/specialtyImages';

vi.mock('../contexts/ChatContext', () => ({ useChatContext: () => ({ openChat: vi.fn() }) }));
afterEach(cleanup);

const root = 'public/images';
const files = readdirSync(root, { recursive: true, encoding: 'utf8' })
    .map(file => file.replaceAll('\\', '/')).filter(file => file.endsWith('.webp'));
const specialties = ['Nội tổng quát', 'Nhi khoa', 'Sản phụ khoa', 'Da liễu', 'Tai mũi họng', 'Tim mạch',
    'Cơ xương khớp', 'Thần kinh', 'Nội tiết', 'Nhãn khoa', 'Tiêu hóa'];

describe('Ảnh minh họa trang công khai', () => {
    it('gives every clinic specialty its own existing photo and a Vietnamese alt', () => {
        const images = specialties.map(specialtyImage);
        expect(new Set(images.map(image => image.src)).size).toBe(specialties.length);
        for (const image of images) {
            expect(existsSync(join('public', image.src)), image.src).toBe(true);
            expect(image.alt.length).toBeGreaterThan(10);
        }
    });

    it('falls back to a neutral consultation photo for an unknown specialty', () => {
        expect(specialtyImage('Răng hàm mặt').src).toBe('/images/quy-trinh/kham-benh.webp');
    });

    it('keeps photos within the size budget and lists each one in the credits', () => {
        const credits = readFileSync('../../docs/ui/IMAGE_CREDITS.md', 'utf8');
        for (const file of files) {
            const large = /hero|co-so\/|tai-khoan\//.test(file);
            expect(statSync(join(root, file)).size, file).toBeLessThan((large ? 200 : 60) * 1024);
            expect(credits).toContain(`\`${file}\``);
        }
    });

    it('lazy-loads section photos with fixed dimensions', () => {
        render(<MemoryRouter><SpecialtySection specialties={specialties.map((specialtyName, id) => ({ id, specialtyName }))} /><VisitSteps /></MemoryRouter>);
        const images = screen.getAllByRole('img');
        expect(images).toHaveLength(specialties.length + 4);
        for (const image of images) {
            expect(image).toHaveAttribute('loading', 'lazy');
            expect(image).toHaveAttribute('width');
            expect(image).toHaveAttribute('height');
        }
        const steps = screen.getByRole('region', { name: 'Quy trình khám tại phòng khám' });
        expect(within(steps).getAllByRole('listitem')).toHaveLength(4);
    });

    it('hides the decorative auth photo from assistive technology', () => {
        const { container } = render(<MemoryRouter><AuthShell title="Tạo tài khoản" scene="register">form</AuthShell></MemoryRouter>);
        expect(container.querySelector('[class*="authSceneRegister"]')).toHaveAttribute('aria-hidden', 'true');
    });
});
