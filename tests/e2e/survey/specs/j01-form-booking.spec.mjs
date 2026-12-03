import { button, expect, mobile, remember, test } from '../fixture.mjs';
import { formBooking } from '../booking.mjs';

for (const viewport of ['desktop', 'mobile']) {
    test('J1 đặt lịch bằng form · ' + viewport, async ({ page }) => {
        if (viewport === 'mobile') await page.setViewportSize(mobile);
        const { code } = await formBooking(page, viewport === 'mobile' ? { actor: 'mobile', time: '10:30' } : {});
        if (viewport === 'mobile') remember({ mobileBooking: { code } });
        await test.step('Nhận thông báo chứa mã vừa đặt', async () => {
            await page.goto('/patient/notifications');
            const notification = button(page, 'Đặt lịch khám thành công');
            await expect(notification).toContainText(code);
            await expect(notification).toContainText('đang chờ xác nhận');
        });
    });
}
