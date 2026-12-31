import { appointment, button, date, displayDate, doctor, expect, heading, login, remember, shortCode, specialty, state, test } from './fixture.mjs';

const confirmName = 'Xác nhận đặt lịch';

export async function pick(page, field, option) {
    await page.getByRole('combobox', { name: field, exact: true }).click();
    await page.locator('.ant-select-dropdown:visible .ant-select-item-option').filter({ hasText: option }).first().click();
}

export const dayButton = (page, day) => page.getByRole('button', { name: new RegExp(displayDate(day)) });

export async function openSlotSelection(page) {
    await expect(heading(page, 'Đặt lịch khám')).toBeVisible();
    await expect(button(page, confirmName)).toBeDisabled();
    await pick(page, 'Khoa', specialty);
    await pick(page, 'Bác sĩ', doctor);
    await expect(page.getByRole('button', { name: /^\d{2}:\d{2}$/ }).first()).toBeVisible();
}

export async function showAllDays(page) {
    const more = page.getByRole('button', { name: /^Xem thêm \d+ ngày$/ });
    if (await more.count()) await more.click();
}

export async function showSlots(page, day) {
    if (!await dayButton(page, day).count()) await showAllDays(page);
    await dayButton(page, day).click();
    await expect(dayButton(page, day)).toHaveAttribute('aria-pressed', 'true');
}

export async function formBooking(page, { actor = 'patient', day = date(1), time = '10:00', reason = 'Đặt lịch khảo sát qua biểu mẫu' } = {}) {
    await test.step('Đăng nhập và chọn chuyên khoa, bác sĩ', async () => {
        await login(page, actor, '/patient/book');
        await openSlotSelection(page);
    });
    await test.step('Chọn ngày và kiểm tra giờ trong ca', async () => {
        await showSlots(page, day);
        await expect(button(page, time)).toBeVisible();
        const slots = page.getByRole('button', { name: /^\d{2}:\d{2}$/ });
        await expect(slots.first()).toBeVisible();
        for (const label of await slots.allTextContents()) {
            const hour = label.trim();
            expect(hour >= '08:00' && hour < '11:30' || hour >= '13:30' && hour < '17:00', hour).toBe(true);
        }
        await expect(button(page, '12:00')).toHaveCount(0);
        await button(page, time).click();
        await expect(button(page, time)).toHaveAttribute('aria-pressed', 'true');
    });
    return test.step('Xác nhận và xem lịch chờ với mã LH', async () => {
        await page.getByRole('textbox', { name: 'Lý do khám', exact: true }).fill(reason);
        const summary = page.getByRole('region', { name: 'Tóm tắt lịch khám' });
        await expect(summary).toContainText(displayDate(day));
        await expect(summary).toContainText(time);
        await button(page, confirmName).click();
        await expect(page.getByText('Đặt lịch khám thành công!', { exact: true })).toBeVisible();
        await test.step('Biên nhận hiển thị trạng thái chờ lễ tân', async () => {
            await expect(page.getByText('Chờ xác nhận', { exact: true })).toBeVisible();
            await expect(page.getByText(`Lịch sẽ tự hủy lúc ${time} ${displayDate(day).slice(0, 5)} nếu chưa được xác nhận.`)).toBeVisible();
        });
        const codeLabel = page.getByRole('region', { name: 'Kết quả đặt lịch' }).getByText(shortCode('LH'));
        await expect(codeLabel).toBeVisible();
        const code = await codeLabel.innerText();
        if (actor === 'patient' && reason === 'Đặt lịch khảo sát qua biểu mẫu') remember({ booking: { code, day, time } });
        await button(page, 'Xem lịch của tôi').click();
        const card = appointment(page, code);
        await expect(card).toContainText('Chờ xác nhận');
        await expect(card).toContainText(displayDate(day));
        await expect(card).toContainText(time);
        await expect(card).toContainText(reason);
        return { code, day, time };
    });
}

export async function mainBooking(page) {
    return state().booking ?? formBooking(page);
}
