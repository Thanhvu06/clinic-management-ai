import { ensureExamination } from './examination.mjs';
import { acknowledge, button, currency, date, displayDate, expect, heading, login, remember, row, shortCode, signInAs, state, test, walkInPatient, withPage } from './fixture.mjs';

const service = 'Siêu âm ổ bụng tổng quát';
const medicine = 'Paracetamol 500mg';
const api = path => 'http://127.0.0.1:' + process.env.SURVEY_API_PORT + '/api/v1' + path;

// Expected prices come from the catalogue the billing service reads, not from the receipt under test.
async function catalogPrices(request) {
    const login = await request.post(api('/auth/login'), { data: { emailOrPhone: 'admin@cliniccare.local', password: 'Demo@12345' } });
    expect(login.ok(), 'admin login').toBe(true);
    const headers = { Authorization: 'Bearer ' + (await login.json()).data.accessToken };
    const get = async path => {
        const response = await request.get(api(path), { headers });
        expect(response.ok(), path).toBe(true);
        return (await response.json()).data;
    };
    const prices = new Map();
    for (const specialty of await get('/specialties')) prices.set(specialty.specialtyCode, specialty.consultationFee);
    for (const item of await get('/diagnostic-services')) prices.set(item.code, item.price);
    for (const item of (await get('/public/medicines?search=' + encodeURIComponent(medicine))).items) prices.set(item.code, item.unitPrice);
    return prices;
}

async function receiptLines(receipt) {
    const cells = await receipt.locator('tbody tr').evaluateAll(rows => rows.map(tr => [...tr.cells].map(cell => cell.innerText.trim())));
    return cells.map(([, description, quantity, unit, total]) => ({
        description, code: /Mã:\s*(\S+)/.exec(description)?.[1], quantity: Number(quantity), unit: currency(unit), total: currency(total)
    }));
}

async function expectPricedReceipt(receipt, prices, amount) {
    const lines = await receiptLines(receipt);
    expect(lines.map(line => line.description.split('\n')[0])).toEqual([
        expect.stringMatching(/^Khám bệnh: /), 'Chỉ định CLS: ' + service, 'Thuốc: ' + medicine
    ]);
    for (const line of lines) {
        expect(line.unit, line.description).toBe(prices.get(line.code));
        expect(line.total, line.description).toBe(line.quantity * line.unit);
    }
    expect(lines.reduce((sum, line) => sum + line.total, 0)).toBe(amount);
    expect(currency(await receipt.getByText('Tổng tiền dịch vụ:', { exact: true }).locator('..').innerText())).toBe(amount);
}

async function paymentCodeOf(receipt) {
    const label = receipt.getByText(/^Mã giao dịch:\s*TT\d{4,}$/);
    await expect(label).toBeVisible();
    return (await label.innerText()).replace(/^Mã giao dịch:\s*/, '');
}

export function revenueRoute() {
    return '/admin/billing?fromDate=' + date().slice(0, 7) + '-01&toDate=' + date();
}

export async function revenue(page) {
    await expect(heading(page, 'Doanh thu & biểu phí')).toBeVisible();
    await expect(page.getByLabel('Từ ngày')).toHaveValue(displayDate(date().slice(0, 7) + '-01'));
    await expect(page.getByLabel('Đến ngày')).toHaveValue(displayDate(date()));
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
        await expectPricedReceipt(receipt, await catalogPrices(page.request), amount);
        return { code: await codeNode.innerText(), amount };
    });
    const paymentCode = await test.step('Thu đúng số tiền và kiểm tra mã TT', async () => {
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
        const paymentCode = await paymentCodeOf(receipt);
        await page.getByRole('button', { name: 'Đóng', exact: true }).filter({ visible: true }).first().click();
        await expect(invoice).toContainText('Đã thanh toán');
        await expect(button(invoice, 'Thu tiền')).toHaveCount(0);
        remember({ payment: { code, amount, before } });
        return paymentCode;
    });
    await test.step('Bệnh nhân xem đúng hóa đơn đã thanh toán', async () => {
        await signInAs(browser, 'walkIn', '/patient/invoices', async patientPage => {
            await expect(heading(patientPage, 'Hóa đơn của tôi')).toBeVisible();
            const invoice = row(patientPage, code);
            await expect(invoice).toContainText('Đã thanh toán');
            await expect(invoice).toContainText(new Intl.NumberFormat('vi-VN').format(amount));
            await button(invoice, 'Xem phiếu').click();
            const receipt = patientPage.locator('#printable-invoice-receipt');
            await expect(receipt).toContainText(code);
            await expect(receipt).toContainText('Đã thanh toán');
            expect(await paymentCodeOf(receipt)).toBe(paymentCode);
            expect(currency(await receipt.getByText('TỔNG CỘNG THANH TOÁN:', { exact: true }).locator('..').innerText())).toBe(amount);
            await patientPage.goto('/patient/notifications');
            const notification = button(patientPage, 'Thanh toán thành công').filter({ hasText: code });
            await expect(notification).toContainText(new Intl.NumberFormat('vi-VN').format(amount));
        });
    });
    return { code, amount, before };
}

export async function ensurePayment(browser) {
    return state().payment ?? withPage(browser, page => checkout(page, browser));
}
