import { readFileSync } from 'node:fs';
import { cleanup, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it } from 'vitest';
import { DataTable } from '../components/common/DataTable';
import { colors } from '../theme/tokens';
import '../theme/browserCompat';

afterEach(cleanup);

const channels = (color: string) => color.startsWith('#')
    ? [1, 3, 5].map(index => Number.parseInt(color.slice(index, index + 2), 16))
    : color.match(/\d+/g)!.map(Number);
const luminance = (color: string) => {
    const [r, g, b] = channels(color).map(value => {
        const unit = value / 255;
        return unit <= 0.03928 ? unit / 12.92 : ((unit + 0.055) / 1.055) ** 2.4;
    });
    return 0.2126 * r + 0.7152 * g + 0.0722 * b;
};
const contrast = (a: string, b: string) => {
    const [light, dark] = [luminance(a), luminance(b)].sort((x, y) => y - x);
    return (light + 0.05) / (dark + 0.05);
};

describe('Khung màn hình nhân viên', () => {
    it('keeps text colors readable on every surface they sit on', () => {
        for (const text of [colors.textSecondary, colors.textMuted, colors.success, colors.warning, colors.danger]) {
            expect(contrast(text, colors.bgContainer), text).toBeGreaterThanOrEqual(4.5);
        }
        expect(contrast(colors.textSecondary, colors.bgLayout)).toBeGreaterThanOrEqual(4.5);
        expect(contrast(colors.success, colors.successBg)).toBeGreaterThanOrEqual(4.5);
        expect(contrast(colors.warning, colors.warningBg)).toBeGreaterThanOrEqual(4.5);
    });

    it('uses the single accent without gradients in the staff shell', () => {
        const css = readFileSync('src/layouts/MainLayout.module.css', 'utf8');
        expect(css).not.toMatch(/gradient|--cc-color-teal/);
    });

    it('groups multi-part cells so a stacked row stays one label and one value', () => {
        render(<DataTable stackOnMobile data={[{ id: 1 }]} keyExtractor={item => item.id}
            columns={[{ header: 'Lịch khám', accessor: () => <><strong>LH0001</strong><span>08:00</span></> }]} />);
        const cell = screen.getByText('LH0001').closest('td')!;
        expect(cell.children).toHaveLength(1);
        expect(cell).toHaveAttribute('data-label', 'Lịch khám');
    });
});
