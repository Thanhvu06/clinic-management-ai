import { existsSync } from 'node:fs';
import { cleanup, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it } from 'vitest';
import { DataTable } from '../components/common/DataTable';
import { EmptyState } from '../components/common/EmptyState';
import '../theme/browserCompat';

afterEach(cleanup);
const columns = [{ header: 'Tên thuốc', accessor: 'name' as const }, { header: 'Liều dùng', accessor: 'dosage' as const }];
const data = [{ name: 'Losartan', dosage: '1 viên/lần' }];

describe('Trang bệnh nhân trên màn hẹp', () => {
    it('labels every cell only when the table is stacked on mobile', () => {
        const { container, rerender } = render(<DataTable stackOnMobile data={data} columns={columns} keyExtractor={item => item.name} />);
        expect(screen.getByText('1 viên/lần').closest('td')).toHaveAttribute('data-label', 'Liều dùng');
        expect(container.querySelector('[class*="stackedTable"]')).not.toBeNull();
        rerender(<DataTable data={data} columns={columns} keyExtractor={item => item.name} />);
        expect(screen.getByText('1 viên/lần').closest('td')).not.toHaveAttribute('data-label');
        expect(container.querySelector('[class*="stackedTable"]')).toBeNull();
    });

    it('shows a photo in an empty state only when one is supplied', () => {
        const photo = { src: '/images/trang-thai/lich-hen.webp', alt: 'Dãy ghế trống ở khu chờ khám' };
        const { rerender } = render(<EmptyState title="Bạn chưa có lịch hẹn nào" photo={photo} />);
        expect(screen.getByAltText(photo.alt)).toHaveAttribute('loading', 'lazy');
        expect(existsSync(`public${photo.src}`)).toBe(true);
        rerender(<EmptyState title="Không có dữ liệu" />);
        expect(screen.queryByRole('img')).not.toBeInTheDocument();
    });
});
