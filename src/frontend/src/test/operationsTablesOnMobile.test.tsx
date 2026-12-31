import { readFileSync } from 'node:fs';
import { cleanup, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it } from 'vitest';
import { DataTable } from '../components/common/DataTable';
import '../theme/browserCompat';

afterEach(cleanup);

describe('Bảng của kỹ thuật viên, dược sĩ và quản trị trên màn hẹp', () => {
    it('does not add a wrapper around a cell that is already one element', () => {
        render(<DataTable stackOnMobile data={[{ id: 1 }]} keyExtractor={item => item.id} columns={[
            { header: 'Mã đơn', accessor: () => <strong>DT0001</strong> },
            { header: 'Số thuốc', accessor: () => '2 loại' },
        ]} />);
        expect(screen.getByText('DT0001').parentElement?.tagName).toBe('TD');
        expect(screen.getByText('2 loại').parentElement?.tagName).toBe('TD');
    });

    it('keeps routine stock-out out of the danger color', () => {
        expect(readFileSync('src/pages/pharmacy/PharmacyInventory.module.css', 'utf8')).not.toMatch(/\.stockDecrease \{[^}]*danger/);
        expect(readFileSync('src/pages/pharmacy/PharmacyInventory.tsx', 'utf8')).toContain('status="default" label="Xuất đơn"');
    });

    it('drops the second accent from operator screens', () => {
        for (const path of ['admin/AdminDoctors', 'admin/AdminLeaves', 'admin/AdminWorkSchedules', 'doctor/DoctorQueue', 'reception/ReceptionAppointments']) {
            expect(readFileSync(`src/pages/${path}.module.css`, 'utf8'), path).not.toMatch(/--cc-color-teal/);
        }
    });
});
