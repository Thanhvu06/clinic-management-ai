import { appointment, assertLoaded, button, date, displayDate, doctor, expect, heading, login, remember, shortCode, specialty, state, test } from './fixture.mjs';

export async function openSlotSelection(page) {
    await expect(heading(page, /Bước 1: Chọn chuyên khoa/)).toBeVisible();
    const specialtyCard = button(page, /Nội tổng quát/);
    await specialtyCard.click();
    await expect(specialtyCard).toHaveAttribute('aria-pressed', 'true');
    await button(page, /Tiếp tục: Chọn bác sĩ/).click();
    await expect(heading(page, new RegExp(specialty))).toBeVisible();
    const doctorCard = button(page, new RegExp(doctor));
    await doctorCard.click();
    await expect(doctorCard).toHaveAttribute('aria-pressed', 'true');
    await button(page, /Tiếp tục: Chọn giờ khám/).click();
    await expect(heading(page, /Bước 3: Chọn ngày & giờ khám/)).toBeVisible();
    await expect(page.getByRole('button', { name: /^\d{2}:\d{2}$/ }).first()).toBeVisible();
}

export async function showSlots(page, day) {
    const field = page.getByLabel('Chọn ngày khám');
    if (await field.inputValue() !== displayDate(day)) {
        await assertLoaded(page, response => response.url().includes('/available-slots') && response.url().includes(day), async () => {
            await field.fill(displayDate(day));
            await field.press('Enter');
        });
    }
    await expect(field).toHaveValue(displayDate(day));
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
        await expect(page.getByLabel('Chọn ngày khám')).toHaveValue(displayDate(day));
    });
    return test.step('Xác nhận và xem lịch chờ với mã LH', async () => {
        await page.getByLabel('Triệu chứng hoặc lý do thăm khám').fill(reason);
        await button(page, /Tiếp tục: Xác nhận/).click();
        await expect(heading(page, /Kiểm tra và xác nhận/)).toBeVisible();
        await expect(page.locator('.ant-descriptions-item-content').getByText(displayDate(day), { exact: true })).toBeVisible();
        await expect(page.getByText(new RegExp(time))).not.toHaveCount(0);
        await button(page, 'Xác nhận & đặt lịch').click();
        await expect(page.getByText('Đặt lịch khám thành công!', { exact: true })).toBeVisible();
        await test.step('Biên nhận hiển thị trạng thái chờ lễ tân', async () => {
            await expect(page.getByText('Chờ lễ tân xác nhận', { exact: true })).toBeVisible();
            await expect(page.getByText(`Lịch sẽ tự hủy lúc ${time} ${displayDate(day).slice(0, 5)} nếu chưa được xác nhận.`)).toBeVisible();
        });
        const codeLabel = page.locator('.ant-descriptions-item-content').getByText(shortCode('LH'));
        await expect(codeLabel).toBeVisible();
        const code = await codeLabel.innerText();
        if (actor === 'patient' && reason === 'Đặt lịch khảo sát qua biểu mẫu') remember({ booking: { code, day, time } });
        await button(page, 'Xem lịch hẹn của tôi').click();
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
