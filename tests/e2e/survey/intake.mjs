import { acknowledge, button, doctor, expect, heading, login, remember, shortCode, state, test, walkInPatient, walkInPhone, withPage } from './fixture.mjs';

export async function intake(page, { name = walkInPatient, phone = walkInPhone } = {}) {
    await login(page, 'desk', '/reception/walk-in');
    await test.step('Tra cứu hồ sơ cho lượt vãng lai', async () => {
        await expect(heading(page, 'Tiếp nhận người bệnh')).toBeVisible();
        await page.getByPlaceholder(/Nhập mã bệnh án, số CCCD/).fill(phone);
        // The result list renders only after the MPI search returns; its first, uncached query on CI has taken longer than the expect timeout.
        const search = page.waitForResponse(response => response.request().method() === 'GET'
            && new URL(response.url()).pathname.endsWith('/api/v1/mpi/patients'));
        await button(page, 'Tìm hồ sơ').click();
        const found = await search;
        expect(found.ok(), 'Tra cứu MPI phải thành công').toBe(true);
        expect((await found.json()).data.items.some(item => item.phoneNumber === phone), 'MPI phải trả về hồ sơ ' + phone).toBe(true);
        const choose = button(page, 'Chọn hồ sơ này');
        await expect(choose).toBeVisible();
        await expect(page.getByText(name, { exact: false }).first()).toBeVisible();
        await choose.click();
        await expect(heading(page, name)).toBeVisible();
    });
    await test.step('Đăng ký lượt vãng lai theo khoa và bác sĩ', async () => {
        await button(page, /Tiếp tục: Chuẩn bị lượt khám/).click();
        await expect(heading(page, 'Thông tin phân luồng và phòng khám')).toBeVisible();
        await page.getByRole('combobox', { name: 'Khoa phòng tiếp nhận' }).click();
        await page.getByText('Khoa Khám bệnh Ngoại trú (KKB)', { exact: true }).filter({ visible: true }).last().click();
        const doctorField = page.getByLabel('Bác sĩ phụ trách');
        const doctorOption = doctorField.getByRole('option', { name: new RegExp(doctor) });
        await expect(doctorOption).toHaveCount(1);
        await doctorField.selectOption({ label: await doctorOption.innerText() });
        await page.getByPlaceholder(/Mô tả lý do đến khám/).fill('Lượt khám vãng lai khảo sát');
        await button(page, /Tiếp tục: Xác nhận thông tin/).click();
        await expect(heading(page, 'Kiểm tra & xác nhận thông tin lượt khám')).toBeVisible();
        await expect(page.getByText(new RegExp(doctor))).toBeVisible();
    });
    return test.step('Tiếp nhận và cấp số thứ tự', async () => {
        await button(page, 'Xác nhận tiếp nhận & cấp STT').click();
        await acknowledge(page, /Tiếp nhận & cấp STT thành công/);
        const ticket = page.locator('#printable-ticket');
        await expect(ticket).toBeVisible();
        await expect(ticket.getByText(name, { exact: true })).toBeVisible();
        const code = ticket.getByText(shortCode('LK'));
        await expect(code).toBeVisible();
        await expect(code.locator('xpath=../..').getByText(/^\d+$/)).toBeVisible();
        const visitCode = await code.innerText();
        if (phone === walkInPhone) remember({ intake: { visitCode } });
        return { visitCode };
    });
}

export async function ensureIntake(browser) {
    return state().intake ?? withPage(browser, intake);
}
