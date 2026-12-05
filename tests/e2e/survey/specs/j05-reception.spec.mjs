import { formBooking, mainBooking } from '../booking.mjs';
import { pendingChange } from '../changes.mjs';
import { intake } from '../intake.mjs';
import { acknowledge, button, confirm, displayDate, expect, heading, login, patient, remember, row, test, withPage } from '../fixture.mjs';

test('J5 việc cần làm và xác nhận lịch J1', async ({ browser, page }) => {
    const { code, time } = await withPage(browser, mainBooking);
    await login(page, 'desk', '/reception');
    await test.step('Thẻ việc cần làm hiển thị lịch chờ', async () => {
        const reminders = page.getByRole('region', { name: 'Việc cần làm' });
        await expect(reminders.getByText('Lịch chờ xác nhận', { exact: false })).toBeVisible();
        const detail = button(reminders, new RegExp(patient + '.*' + time));
        await expect(detail).toBeVisible();
        await detail.click();
        await expect(heading(page, 'Quản lý lịch hẹn')).toBeVisible();
    });
    await test.step('Xác nhận đúng lịch J1', async () => {
        const dialog = page.getByRole('dialog', { name: new RegExp(code) });
        await expect(dialog).toContainText('Chờ xác nhận');
        await button(dialog, 'Xác nhận lịch hẹn').click();
        await confirm(page, 'Xác nhận lịch hẹn này hợp lệ');
        await expect(page.getByText('Đã xác nhận lịch hẹn.', { exact: true })).toBeVisible();
        await expect(dialog).toContainText('Đã xác nhận');
        remember({ bookingConfirmed: true });
    });
});

test('J5 xác nhận lịch từ dòng chờ ở bàn làm việc', async ({ browser, page }) => {
    const booking = await withPage(browser,
        tab => formBooking(tab, { actor: 'walkIn', time: '11:00', reason: 'Đặt lịch kiểm tra xác nhận từ bàn làm việc' }));
    await login(page, 'desk', '/reception');
    await test.step('Xác nhận trực tiếp ở dòng và nhận thông báo', async () => {
        await button(page, /^Chờ xác nhận/).click();
        await page.getByPlaceholder(/Tìm nhanh theo mã bệnh án/).fill(booking.code);
        await button(page, 'Tra cứu').click();
        const waiting = row(page, booking.code);
        await expect(waiting).toContainText('Chờ xác nhận');
        await button(waiting, 'Xác nhận').click();
        await confirm(page, 'Xác nhận lịch hẹn này hợp lệ');
        await expect(page.getByText('Đã xác nhận lịch hẹn.', { exact: true })).toBeVisible();
        await expect(page.getByRole('dialog')).toHaveCount(0);
    });
});

test('J5 duyệt yêu cầu đổi lịch J3', async ({ browser, page }) => {
    const change = await withPage(browser, pendingChange);
    await login(page, 'desk', '/reception/change-requests');
    const requestRow = row(page, change.code);
    await test.step('Mở đúng yêu cầu của bệnh nhân', async () => {
        await expect(requestRow).toContainText('Chờ xử lý');
        await button(requestRow, 'Xử lý').click();
        const detail = page.getByRole('dialog', { name: /Chi tiết yêu cầu/ });
        await expect(detail).toContainText(change.reason);
        await expect(detail).toContainText(displayDate(change.day));
        await expect(detail).toContainText(change.time);
    });
    await test.step('Duyệt và kiểm tra ngày/giờ mới', async () => {
        await button(page, 'Duyệt đổi lịch').click();
        await confirm(page, 'Xác nhận đổi lịch?');
        await acknowledge(page, 'Xử lý yêu cầu thành công.');
        await expect(requestRow).toContainText('Đã duyệt');
        await expect(requestRow).toContainText(displayDate(change.day));
    });
});

test('J5 đăng ký khám vãng lai và tiếp nhận vào hàng đợi', async ({ page }) => {
    await intake(page);
});
