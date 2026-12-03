import { ensureExamination } from './examination.mjs';
import { acknowledge, button, currency, date, expect, heading, login, remember, row, shortCode, signInAs, state, test, walkInPatient, withPage } from './fixture.mjs';

export function revenueRoute() {
    return '/admin/billing?fromDate=' + date().slice(0, 7) + '-01&toDate=' + date();
}

export async function revenue(page) {
    await expect(heading(page, 'Doanh thu & biểu phí')).toBeVisible();
    await expect(page.getByLabel('Từ ngày')).toHaveValue(date().slice(0, 7) + '-01');
    await expect(page.getByLabel('Đến ngày')).toHaveValue(date());
    const label = page.getByText('Tổng thực thu', { exact: true });
    await expect(label).toBeVisible();
    return currency(await label.locator('..').locator('[data-tone]').innerText());
}

export async function checkout(page, browser) {
    const { visitCode } = await ensureExamination(browser);
    const before = await signInAs(browser, 'admin', revenueRoute(), revenue);
    await login(page, 'desk', '/reception/billing');
    const receipt = page.locator('#printable-invoice-receipt');
    const { code, amount } = await test.step('Lượt J6 vào hàng đợi và lập hóa đơn HD', async () => {
        await expect(heading(page, 'Thu ngân & hóa đơn')).toBeVisible();
        await page.getByText(/^Hàng đợi chờ lập hóa đơn/).click();
        const visit = row(page, visitCode);
        await expect(visit).toContainText(walkInPatient);
        await button(visit, 'Lập hóa đơn').click();
        await acknowledge(page, 'Lập hóa đơn viện phí cho lượt khám thành công!');
        await expect(receipt).toContainText('Chờ thanh toán');
        const codeNode = receipt.getByText(shortCode('HD'), { exact: false });
        await expect(codeNode).toBeVisible();
        const total = receipt.getByText('TỔNG CỘNG THANH TOÁN:', { exact: true }).locator('..');
        const amount = currency(await total.innerText());
        expect(amount).toBeGreaterThan(0);
        return { code: await codeNode.innerText(), amount };
    });
    await test.step('Thu đúng số tiền và kiểm tra mã TT', async () => {
        const invoice = row(page, code);
        await page.getByRole('button', { name: 'Đóng', exact: true }).filter({ visible: true }).first().click();
        await expect(invoice).toContainText('Chờ thanh toán');
        await button(invoice, 'Thu tiền').click();
        const payment = page.getByRole('dialog', { name: new RegExp('Thu tiền hóa đơn ' + code) });
        await expect(payment).toBeVisible();
        await expect(payment.getByRole('spinbutton')).toHaveValue(String(amount));
        await button(payment, 'Xác nhận đã thu tiền').click();
        await acknowledge(page, 'Thu tiền và thanh toán hóa đơn thành công.');
        await expect(receipt).toContainText('Đã thanh toán');
        await expect(receipt.getByText(/^Mã giao dịch:\s*TT\d{4,}$/)).toBeVisible();
        remember({ payment: { code, amount, before } });
    });
    await test.step('Bệnh nhân xem đúng hóa đơn đã thanh toán', async () => {
        await signInAs(browser, 'walkIn', '/patient/invoices', async patientPage => {
            await expect(heading(patientPage, 'Hóa đơn của tôi')).toBeVisible();
            const invoice = row(patientPage, code);
            await expect(invoice).toContainText('Đã thanh toán');
            await expect(invoice).toContainText(new Intl.NumberFormat('vi-VN').format(amount));
        });
    });
    return { code, amount, before };
}

export async function ensurePayment(browser) {
    return state().payment ?? withPage(browser, page => checkout(page, browser));
}
