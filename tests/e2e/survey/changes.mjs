import { appointment, button, confirmed, date, expect, login, remember, state, test } from './fixture.mjs';

export async function requestChange(page) {
    const day = date(3);
    const time = '10:00 - 10:30';
    const reason = 'Khảo sát xin dời lịch sang ngày khác';
    await login(page, 'patient', '/patient/appointments');
    const card = appointment(page, confirmed);
    await test.step('Mở lịch đã xác nhận và chọn ca mới', async () => {
        await expect(card).toContainText('Đã xác nhận');
        await button(card, 'Đổi lịch').click();
        const dialog = page.getByRole('dialog', { name: /Đổi lịch khám/ });
        await expect(dialog).toBeVisible();
        await dialog.getByLabel('Chọn ngày khám mới').fill(day);
        await expect(dialog.getByLabel('Chọn ngày khám mới')).toHaveValue(day);
        await expect(button(dialog, time)).toBeVisible();
        await button(dialog, time).click();
        await dialog.getByLabel('Lý do đổi lịch').fill(reason);
        await button(dialog, 'Gửi yêu cầu dời lịch').click();
    });
    await test.step('Yêu cầu hiện ở trạng thái chờ lễ tân', async () => {
        await expect(card).toContainText(/đổi lịch chờ lễ tân duyệt/i);
        await expect(card).toContainText(reason);
        await expect(button(card, 'Rút yêu cầu')).toBeVisible();
    });
    const change = { code: confirmed, day, time, reason };
    remember({ change });
    return change;
}

export async function pendingChange(page) {
    return state().change ?? requestChange(page);
}
