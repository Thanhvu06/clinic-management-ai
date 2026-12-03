import { mainBooking, openSlotSelection, showSlots } from '../booking.mjs';
import { ensurePayment, revenue, revenueRoute } from '../billing.mjs';
import { acknowledge, button, confirm, date, displayDate, doctor, expect, heading, login, row, signInAs, test, withPage } from '../fixture.mjs';

const leaveReason = 'Nghỉ phép cả ngày trong đợt khảo sát';

test('J8 duyệt nghỉ phép và gỡ giờ trống của ngày nghỉ', async ({ browser, page }) => {
    const day = date(9);
    const slot = '10:00';
    await test.step('Xác minh có giờ trống trước khi xin nghỉ', async () => {
        await signInAs(browser, 'patient', '/patient/book', async patient => {
            await openSlotSelection(patient);
            await showSlots(patient, day);
            await expect(button(patient, slot)).toBeVisible();
        });
    });
    await test.step('Bác sĩ gửi yêu cầu nghỉ cả ngày', async () => {
        await signInAs(browser, 'doctor', '/doctor/leave-requests', async doctorPage => {
            await expect(heading(doctorPage, 'Yêu cầu nghỉ phép')).toBeVisible();
            await button(doctorPage, 'Tạo yêu cầu mới').click();
            const dialog = doctorPage.getByRole('dialog', { name: 'Tạo yêu cầu nghỉ phép' });
            await expect(dialog).toBeVisible();
            for (const [name, time] of [['Từ thời gian', '08:00'], ['Đến thời gian', '17:00']]) {
                const field = dialog.getByRole('textbox', { name });
                await field.fill(displayDate(day) + ' ' + time);
                await field.press('Tab');
                await expect(field).toHaveValue(displayDate(day) + ' ' + time);
            }
            await dialog.getByPlaceholder('Nêu rõ lý do...').fill(leaveReason);
            await button(dialog, 'Gửi yêu cầu').click();
            const leave = row(doctorPage, leaveReason);
            await expect(leave).toContainText('Chờ duyệt');
            await expect(leave).toContainText(displayDate(day));
        });
    });
    await test.step('Admin duyệt đúng đơn của bác sĩ', async () => {
        await login(page, 'admin', '/admin/leaves');
        await expect(heading(page, 'Duyệt nghỉ phép')).toBeVisible();
        const leave = row(page, doctor).filter({ hasText: displayDate(day) });
        await expect(leave).toContainText('Chờ xử lý');
        await button(leave, 'Chi tiết').click();
        const dialog = page.getByRole('dialog', { name: 'Chi tiết yêu cầu nghỉ' });
        await expect(dialog).toContainText(leaveReason);
        await button(dialog, 'Duyệt yêu cầu').click();
        await confirm(page, 'Bạn có chắc chắn muốn duyệt yêu cầu này?');
        await acknowledge(page, 'Đã duyệt yêu cầu nghỉ.');
        await expect(leave).toContainText('Đã duyệt');
    });
    await test.step('Trang đặt lịch báo ngày nghỉ không có giờ trống', async () => {
        await signInAs(browser, 'patient', '/patient/book', async patient => {
            await openSlotSelection(patient);
            await showSlots(patient, day);
            await expect(patient.getByText(new RegExp('chưa có lịch trống ngày ' + displayDate(day)))).toBeVisible();
            await expect(patient.getByRole('button', { name: /^\d{2}:\d{2}$/ })).toHaveCount(0);
        });
    });
});

test('J8 doanh thu kỳ hiện tại tăng đúng số tiền J7', async ({ browser, page }) => {
    const payment = await ensurePayment(browser);
    await login(page, 'admin', revenueRoute());
    await test.step('So sánh thực thu trước và sau giao dịch', async () => {
        const after = await revenue(page);
        expect(after - payment.before).toBe(payment.amount);
    });
});

test('J8 tìm nhật ký hệ thống theo mã LH J1', async ({ browser, page }) => {
    const { code } = await withPage(browser, mainBooking);
    await login(page, 'admin', '/admin/audit-logs');
    await test.step('Tìm mã và xác minh bản ghi đặt lịch', async () => {
        await expect(heading(page, 'Nhật ký hệ thống')).toBeVisible();
        await page.getByLabel('Mã tham chiếu').fill(code);
        await button(page, 'Tìm').click();
        const entry = row(page, code).filter({ hasText: /Đặt lịch hẹn|Tạo lịch hẹn/ });
        await expect(entry).toBeVisible();
    });
});
