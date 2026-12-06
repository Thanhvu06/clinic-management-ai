import { describe, it, expect, vi, afterEach } from 'vitest';
import { render, screen, fireEvent, cleanup, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { MedicineThumb } from '../components/medicines/MedicineThumb';
import { MedicineSection } from '../pages/public/landing/MedicineSection';
import { RelatedMedicines } from '../pages/public/medicine/RelatedMedicines';
import { medicineApi } from '../api/medicineApi';
import type { PublicMedicineDto } from '../types';

vi.mock('../api/medicineApi', async importOriginal => ({
    ...(await importOriginal<typeof import('../api/medicineApi')>()),
    medicineApi: { getPublicCategories: vi.fn(), getPublicMedicines: vi.fn() },
}));

const medicine = (id: number, name: string, imageUrl: string | null): PublicMedicineDto => ({
    id, name, code: `MED${id}`, unit: 'Viên', activeIngredient: null, strength: '500 mg', dosageForm: 'Viên nén',
    categoryName: 'Giảm đau', availability: 'in_stock', isPrescriptionRequired: false, unitPrice: 1000, imageUrl,
} as unknown as PublicMedicineDto);

afterEach(cleanup);

describe('Medicine image fallback', () => {
    it('replaces a broken image with the placeholder icon', () => {
        render(<MedicineThumb name="Paracetamol" imageUrl="/media/medicines/22-missing.png" />);
        const image = screen.getByRole('img', { name: 'Thuốc Paracetamol' });
        expect(image).toHaveAttribute('src', expect.stringContaining('/media/medicines/22-missing.png'));
        fireEvent.error(image);
        expect(screen.queryByRole('img', { name: 'Thuốc Paracetamol' })).not.toBeInTheDocument();
        expect(screen.getByTestId('medicine-thumb-placeholder')).toBeInTheDocument();
    });

    it('shows the placeholder when the medicine has no image', () => {
        render(<MedicineThumb name="Paracetamol" imageUrl={null} />);
        expect(screen.queryByRole('img')).not.toBeInTheDocument();
        expect(screen.getByTestId('medicine-thumb-placeholder')).toBeInTheDocument();
    });

    it('falls back on the home page medicine section', () => {
        render(<MemoryRouter><MedicineSection medicines={[medicine(22, 'Thuốc A', '/media/medicines/22-missing.png'), medicine(23, 'Thuốc B', '/media/medicines/23-ok.png')]} /></MemoryRouter>);
        fireEvent.error(screen.getByRole('img', { name: 'Thuốc Thuốc A' }));
        const brokenCard = screen.getByText('Thuốc A').closest('a')!;
        expect(within(brokenCard).queryByRole('img')).not.toBeInTheDocument();
        expect(within(brokenCard).getByTestId('medicine-thumb-placeholder')).toBeInTheDocument();
        expect(screen.getByRole('img', { name: 'Thuốc Thuốc B' })).toBeInTheDocument();
    });

    it('falls back in the related medicines list on the detail page', async () => {
        vi.mocked(medicineApi.getPublicCategories).mockResolvedValue({ success: true, message: '', data: [{ id: 3, name: 'Giảm đau' }] } as never);
        vi.mocked(medicineApi.getPublicMedicines).mockResolvedValue({ success: true, message: '', data: {
            items: [medicine(8, 'Thuốc liên quan', '/media/medicines/8-missing.png')], totalItems: 1, page: 1, pageSize: 6,
        } } as never);
        render(<MemoryRouter><RelatedMedicines medicine={medicine(22, 'Thuốc gốc', null)} /></MemoryRouter>);
        fireEvent.error(await screen.findByRole('img', { name: 'Thuốc Thuốc liên quan' }));
        expect(screen.queryByRole('img', { name: 'Thuốc Thuốc liên quan' })).not.toBeInTheDocument();
        expect(screen.getByTestId('medicine-thumb-placeholder')).toBeInTheDocument();
    });
});
