import { formBooking, mainBooking } from '../booking.mjs';
import { intake } from '../intake.mjs';
import { button, date, displayDate, expect, login, patient, patientPhone, state, test, withPage } from '../fixture.mjs';

const prompts = [
    ['doctor', '/doctor/queue', 'Bác sĩ', 'Hôm nay tôi khám ai?'],
    ['desk', '/reception/appointments', 'Lễ tân', 'Tuần này có bao nhiêu lịch chờ xác nhận?'],
    ['admin', '/admin/billing', 'Quản trị viên', 'Doanh thu tháng này so với tháng trước thế nào?']
];

async function pendingBooking(browser) {
    const day = state();
    if (day.mobileBooking) return day.mobileBooking;
    if (!day.bookingConfirmed) return withPage(browser, mainBooking);
    return withPage(browser, page => formBooking(page, {
        actor: 'mobile', day: date(2), time: '11:00', reason: 'Lịch chờ để đối chiếu Copilot'
    }));
}

for (const [actor, route, role, question] of prompts) {
    test('J9 Copilot ' + role + ' trả về thẻ dữ liệu', async ({ browser, page }) => {
        if (actor === 'doctor') await withPage(browser, desk => intake(desk, { name: patient, phone: patientPhone }));
        const booking = actor === 'desk' ? await pendingBooking(browser) : null;
        await test.step('Đăng nhập và mở Copilot của vai trò', async () => {
            await login(page, actor, route);
            await button(page, 'Mở Copilot ' + role).click();
            await expect(page.getByRole('dialog', { name: 'Copilot ' + role })).toBeVisible();
        });
        await test.step('Gửi câu hỏi và kiểm tra thẻ trả lời', async () => {
            const panel = page.getByRole('dialog', { name: 'Copilot ' + role });
            await panel.getByRole('textbox', { name: 'Nội dung Copilot' }).fill(question);
            await button(panel, 'Gửi yêu cầu Copilot').click();
            await expect(panel.locator('[data-role="user"]').getByText(question, { exact: true })).toBeVisible();
            const answer = panel.locator('[data-role="assistant"]').last();
            await expect(answer).toBeVisible();
            await expect(answer).not.toContainText(/chưa hỗ trợ|Không thể hoàn tất/i);
            const card = answer.getByRole('article').filter({ hasText: /Dữ liệu phòng khám|Danh mục phòng khám/ });
            await expect(card.first()).toBeVisible();
            if (actor === 'doctor') await expect(card.first()).toContainText(patient);
            if (actor === 'desk') {
                await expect(answer).toContainText('Từ ' + displayDate(date(-1)) + ' đến ' + displayDate(date(5)));
                await expect(answer).toContainText(/Có \d+ lịch chờ xác nhận/i);
                await expect(card.first()).toContainText(booking.code);
            }
            if (actor === 'admin') {
                const first = date().slice(0, 7) + '-01';
                const last = new Date(first + 'T00:00:00Z');
                last.setUTCDate(0);
                const lastDay = last.toISOString().slice(0, 10);
                const previous = lastDay.slice(0, 7) + '-01';
                const comparison = card.first().getByRole('table', { name: 'So sánh doanh thu' });
                await expect(comparison.getByRole('columnheader', { name: 'Từ ' + displayDate(first) + ' đến ' + displayDate(date()) })).toBeVisible();
                await expect(comparison.getByRole('columnheader', { name: 'Từ ' + displayDate(previous) + ' đến ' + displayDate(lastDay) })).toBeVisible();
            }
        });
    });
}
