import { mainBooking } from '../booking.mjs';
import { button, expect, heading, mobile, patientPhone, test, withPage } from '../fixture.mjs';

for (const viewport of ['desktop', 'mobile']) {
    test('J4 tra cứu công khai với mã viết thường và khoảng trắng · ' + viewport, async ({ browser, page }) => {
        const { code, time } = await withPage(browser, mainBooking);
        expect(code).toBe('LH0056');
        if (viewport === 'mobile') await page.setViewportSize(mobile);
        await test.step('Mở tra cứu khi chưa đăng nhập', async () => {
            await page.goto('/');
            await button(page, 'Tra cứu lịch hẹn').filter({ visible: true }).first().click();
            await expect(heading(page, 'Tra cứu lịch hẹn khám bệnh')).toBeVisible();
        });
        await test.step('Tra lh 56 với đúng số điện thoại', async () => {
            await page.getByLabel('Mã lịch hẹn').fill('lh 56');
            await page.getByLabel('Số điện thoại chủ lịch hẹn').fill(patientPhone);
            await button(page, 'Tra cứu').click();
            await expect(page.getByText('Tìm thấy 1 lịch hẹn:')).toBeVisible();
            await expect(page.getByText(code, { exact: true })).toBeVisible();
            await expect(page.getByText(new RegExp('^' + time + ' - \\d{2}:\\d{2}$'))).toBeVisible();
        });
        await test.step('Đổi sang số sai và kiểm tra kết quả trống', async () => {
            await page.getByLabel('Số điện thoại chủ lịch hẹn').fill('0900000099');
            await button(page, 'Tra cứu').click();
            await expect(heading(page, 'Không tìm thấy lịch hẹn')).toBeVisible();
            await expect(page.getByText(code, { exact: true })).toHaveCount(0);
        });
    });
}
