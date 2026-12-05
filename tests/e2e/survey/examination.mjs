import { ensureIntake } from './intake.mjs';
import { button, confirm, expect, heading, login, remember, row, shortCode, signInAs, state, test, walkInPatient, withPage } from './fixture.mjs';

const diagnosis = 'Khó chịu vùng bụng, ca mô phỏng';
const summary = 'Tóm tắt lượt khám dùng cho khảo sát';
const service = 'Siêu âm ổ bụng tổng quát';
const result = 'Kết quả mô phỏng chỉ dùng trong test khảo sát';

async function completeDiagnostic(browser, code) {
    await signInAs(browser, 'technician', '/diagnostics', async page => {
        const order = row(page, code);
        await expect(order).toBeVisible();
        await button(order, 'Tiếp nhận').click();
        await expect(page.getByText(service, { exact: true }).first()).toBeVisible();
        await button(page, 'Bắt đầu thực hiện phiếu chỉ định').click();
        await expect(page.getByText('Đang thực hiện', { exact: true }).first()).toBeVisible();
        await page.getByLabel(/Kết quả chi tiết/).fill(result);
        await page.getByLabel('Kết luận / Đánh giá').fill('Hoàn thành mô phỏng');
        await button(page, 'Lưu kết quả dịch vụ').click();
        await expect(button(page, 'Hoàn tất phiếu')).toBeEnabled();
        await button(page, 'Hoàn tất phiếu').click();
        await confirm(page, 'Xác nhận hoàn tất phiếu chỉ định');
        await expect(page.getByText('Phiếu chỉ định đã được hoàn tất')).toBeVisible();
    });
}

export async function examine(page, browser) {
    const intake = await ensureIntake(browser);
    await login(page, 'doctor', '/doctor/queue');
    const visitCode = await test.step('Thấy bệnh nhân đã tiếp nhận và vào khám', async () => {
        await expect(heading(page, 'Hàng đợi khám')).toBeVisible();
        const visit = row(page, intake.visitCode);
        await expect(visit).toContainText(walkInPatient);
        await expect(visit).toContainText('Đã tiếp nhận');
        const code = visit.getByText(shortCode('LK'));
        await expect(code).toBeVisible();
        const visitCode = await code.innerText();
        await button(visit, 'Vào khám').click();
        await expect(page).toHaveURL(/\/doctor\/visits\/\d+\/examination/);
        await expect(page.getByText(walkInPatient, { exact: true }).first()).toBeVisible();
        return visitCode;
    });
    await test.step('Ghi sinh hiệu', async () => {
        await button(page, 'Sinh hiệu').click();
        await expect(heading(page, 'Sinh hiệu lần này')).toBeVisible();
        for (const [field, value] of [['37.0', '36.7'], ['120', '118'], ['80', '76'], ['75', '74']]) {
            const input = page.getByPlaceholder(field, { exact: true });
            await input.fill(value);
            await expect(input).toHaveValue(value);
        }
        await button(page, 'Lưu sinh hiệu').click();
        await expect(page.getByText('Đã lưu dấu hiệu sinh tồn thành công.')).toBeVisible();
    });
    await test.step('Cảnh báo sinh hiệu bất thường và vẫn cho lưu', async () => {
        const temperature = page.getByLabel('Nhiệt độ (°C)');
        await temperature.fill('38.5');
        await expect(temperature).toHaveClass(/ant-input-status-warning/);
        await expect(page.getByText('Nhiệt độ cao', { exact: true })).toBeVisible();
        await button(page, 'Lưu sinh hiệu').click();
        await expect(page.getByText('Đã lưu dấu hiệu sinh tồn thành công.').last()).toBeVisible();
    });
    await test.step('Lưu chẩn đoán và tóm tắt', async () => {
        await button(page, 'Diễn tiến').click();
        const input = page.getByPlaceholder(/Ví dụ: Viêm họng cấp/);
        await input.fill(diagnosis);
        await page.getByPlaceholder(/Tóm tắt chẩn đoán và tình trạng chung/).fill(summary);
        await button(page, 'Lưu nháp diễn tiến').click();
        await expect(page.getByText('Đã lưu diễn tiến khám lâm sàng.')).toBeVisible();
        await expect(input).toHaveValue(diagnosis);
    });
    const diagnosticCode = await test.step('Tạo chỉ định cận lâm sàng', async () => {
        await button(page, /^Cận lâm sàng/).click();
        await page.getByText(service, { exact: true }).click();
        await expect(page.getByText(/Đã chọn:.*1.*dịch vụ/)).toBeVisible();
        await page.getByPlaceholder(/Ví dụ: Kiểm tra men gan/).fill('Chỉ định dùng cho khảo sát');
        await button(page, 'Tạo phiếu chỉ định').click();
        const code = page.getByText(shortCode('CL')).first();
        await expect(code).toBeVisible();
        await expect(page.getByText('Chờ thực hiện', { exact: true }).first()).toBeVisible();
        return code.innerText();
    });
    await test.step('Kê đơn và lưu nháp', async () => {
        await button(page, /^Kê đơn/).click();
        await page.getByPlaceholder(/Gõ tên thuốc hoặc mã thuốc/).fill('MED01');
        await page.getByText('Paracetamol 500mg', { exact: true }).click();
        const medicine = row(page, 'Paracetamol 500mg');
        await expect(medicine).toBeVisible();
        await medicine.getByPlaceholder('1 viên').fill('1 viên');
        await medicine.getByPlaceholder('Ngày 2 lần').fill('Theo đơn mô phỏng');
        await button(page, 'Lưu nháp đơn thuốc').click();
        await expect(page.getByText('Đã lưu nháp đơn thuốc thành công.')).toBeVisible();
    });
    await test.step('Nhận và xác nhận đã xem kết quả cận lâm sàng', async () => {
        await completeDiagnostic(browser, diagnosticCode);
        await page.reload();
        await button(page, /^Cận lâm sàng/).click();
        await expect(page.getByText(result, { exact: false }).first()).toBeVisible();
        await button(page, 'Xác nhận đã xem kết quả').click();
        await expect(page.getByText(/Bác sĩ đã xem|Đã xác nhận đã xem|Đã xem kết quả/).first()).toBeVisible();
    });
    await test.step('Hoàn tất và rời hàng đợi đang khám', async () => {
        await button(page, 'Hoàn tất khám').click();
        const dialog = page.getByRole('dialog', { name: /Xác nhận hoàn tất ca khám/ });
        await expect(dialog).toContainText(diagnosis);
        await expect(dialog).toContainText(summary);
        await expect(dialog).toContainText('1 loại thuốc');
        await expect(dialog).toContainText('Sinh hiệu bất thường');
        await expect(dialog).toContainText('Nhiệt độ cao: 38,5 °C');
        await button(dialog, 'Xác nhận hoàn tất').click();
        await expect(page.getByText(/Đã hoàn tất ca khám lâm sàng/)).toBeVisible();
        remember({ exam: { visitCode } });
        await page.goto('/doctor/queue');
        const inProgress = page.getByText(/^Đang khám \(\d+\)$/).filter({ visible: true });
        await inProgress.first().click();
        await expect(page.getByRole('radio', { name: 'Đang khám (0)' })).toBeChecked();
        await expect(page.getByText('Không tìm thấy bệnh nhân nào trong hàng đợi', { exact: true })).toBeVisible();
        await expect(row(page, visitCode)).toHaveCount(0);
    });
    return { visitCode };
}

export async function ensureExamination(browser) {
    return state().exam ?? withPage(browser, page => examine(page, browser));
}
