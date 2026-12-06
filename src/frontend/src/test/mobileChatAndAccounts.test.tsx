import { readFileSync } from 'node:fs';
import type { ReactNode } from 'react';
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { render, screen, within, cleanup } from '@testing-library/react';
import { ConfigProvider } from 'antd';
import { MemoryRouter } from 'react-router-dom';
import axiosClient from '../api/axiosClient';
import { CopilotResourceProvider } from '../components/copilot/copilotResourceContext';
import { AdminUsers } from '../pages/admin/AdminUsers';
import adminStyles from '../pages/admin/AdminUsers.module.css';

vi.mock('../api/axiosClient', () => ({ default: { get: vi.fn(), post: vi.fn(), put: vi.fn(), patch: vi.fn(), delete: vi.fn() } }));
vi.mock('../contexts/DialogContext', () => ({
    useDialog: () => ({ showAlert: vi.fn(), showConfirm: vi.fn(), showToast: vi.fn() }),
    DialogProvider: ({ children }: { children: ReactNode }) => <>{children}</>,
}));

function mediaRules(path: string, maxWidth: string) {
    const sheet = new CSSStyleSheet();
    sheet.replaceSync(readFileSync(path, 'utf8'));
    return (Array.from(sheet.cssRules) as CSSMediaRule[])
        .filter(rule => rule instanceof CSSMediaRule && rule.conditionText.includes(`max-width: ${maxWidth}`))
        .flatMap(rule => Array.from(rule.cssRules) as CSSStyleRule[]);
}

const px = (value: string) => {
    const match = /calc\(var\(--cc-space-xl\) \* (\d+) \+ var\(--cc-space-md\)\)/.exec(value);
    return match ? Number(match[1]) * 32 + 16 : Number.NaN;
};

describe('Floating chat button on mobile', () => {
    it('reserves room under the public footer for the 60px button placed 24px from the bottom', () => {
        const footer = mediaRules('src/layouts/PublicLayout.module.css', '768px').find(rule => rule.selectorText === '.footer')!;
        expect(px(footer.style.paddingBottom)).toBeGreaterThanOrEqual(24 + 60);
    });

    it('moves the profile save action away from the bottom-right corner', () => {
        const actions = mediaRules('src/pages/patient/PatientProfile.module.css', '768px').find(rule => rule.selectorText === '.actions')!;
        expect(actions.style.justifyContent).toBe('flex-start');
    });
});

describe('AdminUsers on narrow screens', () => {
    beforeEach(() => {
        vi.mocked(axiosClient.get).mockResolvedValue({ success: true, message: '', data: { items: [
            { id: 'a1', fullName: 'Nguyễn Quản Trị', email: 'admin@cliniccare.local', phoneNumber: '0900000001', roles: ['Admin'], isActive: true, createdAt: '2026-10-01T00:00:00' },
        ], totalItems: 1 } } as never);
    });
    afterEach(cleanup);

    it('truncates emails with a full-text title instead of breaking inside the address', async () => {
        render(<ConfigProvider theme={{ token: { motion: false } }}><CopilotResourceProvider><MemoryRouter><AdminUsers /></MemoryRouter></CopilotResourceProvider></ConfigProvider>);
        const table = await screen.findByRole('table');
        const emails = within(table).getAllByText('admin@cliniccare.local');
        for (const email of emails) {
            expect(email).toHaveClass(adminStyles.userEmail);
            expect(email).toHaveAttribute('title', 'admin@cliniccare.local');
        }
        const css = readFileSync('src/pages/admin/AdminUsers.module.css', 'utf8');
        expect(css).not.toMatch(/overflow-wrap:\s*anywhere/);
        const sheet = new CSSStyleSheet();
        sheet.replaceSync(css);
        const emailRule = (Array.from(sheet.cssRules) as CSSStyleRule[]).find(rule => rule.selectorText === '.userEmail')!;
        expect(emailRule.style.whiteSpace).toBe('nowrap');
        expect(emailRule.style.textOverflow).toBe('ellipsis');
    });

    it('hides secondary columns on phones so the role column stays visible', async () => {
        render(<ConfigProvider theme={{ token: { motion: false } }}><CopilotResourceProvider><MemoryRouter><AdminUsers /></MemoryRouter></CopilotResourceProvider></ConfigProvider>);
        const table = await screen.findByRole('table');
        for (const name of ['Thông tin liên hệ', 'Trạng thái']) {
            expect(within(table).getByRole('columnheader', { name })).toHaveClass(adminStyles.userSecondaryCol);
        }
        for (const name of ['Họ và tên', 'Vai trò', 'Thao tác']) {
            expect(within(table).getByRole('columnheader', { name })).not.toHaveClass(adminStyles.userSecondaryCol);
        }
        const phone = mediaRules('src/pages/admin/AdminUsers.module.css', '600px');
        expect(phone.find(rule => rule.selectorText === '.userSecondaryCol')!.style.display).toBe('none');
        expect(phone.find(rule => rule.selectorText === '.userCompactInfo')!.style.display).toBe('flex');
        const row = within(table).getByText('Nguyễn Quản Trị').closest('tr')!;
        const nameCell = within(row).getAllByRole('cell')[0];
        expect(within(nameCell).getByText('Đang hoạt động')).toBeInTheDocument();
    });
});
