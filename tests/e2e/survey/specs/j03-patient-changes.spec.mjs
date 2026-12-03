import { formBooking } from '../booking.mjs';
import { requestChange } from '../changes.mjs';
import { appointment, button, date, expect, test } from '../fixture.mjs';

test('J3 hủy ngay lịch chờ xác nhận', async ({ page }) => {
    const { code } = await formBooking(page, { actor: 'mobile', day: date(3), reason: 'Lịch khảo sát sẽ được hủy ngay' });
    const card = appointment(page, code);
    await test.step('Hủy và kiểm tra trạng thái cuối', async () => {
        await expect(card).toContainText('Chờ xác nhận');
        await button(card, 'Hủy lịch').click();
        const dialog = page.getByRole('dialog', { name: /Hủy lịch hẹn/ });
        await expect(dialog).toBeVisible();
        await dialog.getByLabel('Lý do hủy lịch').fill('Bận việc trong ngày khảo sát');
        await button(dialog, /Hủy lịch|Xác nhận hủy/).last().click();
        await expect(card).toContainText('Đã hủy');
        await expect(button(card, 'Rút yêu cầu')).toHaveCount(0);
    });
});

test('J3 gửi yêu cầu đổi lịch đã xác nhận', async ({ page }) => {
    await requestChange(page);
});
