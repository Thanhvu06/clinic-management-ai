import { button, date, displayDate, doctor, expect, login, mobile, shortCode, test } from '../fixture.mjs';

async function openChat(page, actor) {
    await login(page, actor, '/patient/book');
    await page.goto('/patient/ai-consultation');
    const chat = page.getByRole('dialog', { name: /ClinicCare AI/i });
    await expect(chat).toBeVisible();
    return chat;
}

async function send(chat, text) {
    await chat.getByRole('textbox', { name: 'Nội dung tin nhắn gửi tới ClinicCare AI' }).fill(text);
    await button(chat, 'Gửi tin nhắn').click();
    await expect(chat.getByText(text, { exact: true })).toBeVisible();
}

for (const viewport of ['desktop', 'mobile']) {
    const actor = viewport === 'mobile' ? 'mobileChat' : 'chat';
    test.describe(viewport, () => {
        test.beforeEach(async ({ page }) => {
            if (viewport === 'mobile') await page.setViewportSize(mobile);
        });

        test('J2 chatbot gợi ý và đặt lịch bằng wizard', async ({ page }) => {
            const chat = await test.step('Đăng nhập và mở chatbot', () => openChat(page, actor));
            const wizard = chat.getByRole('region', { name: 'Đặt lịch khám từng bước' });
            await test.step('Mô tả triệu chứng và nhận gợi ý chuyên khoa', async () => {
                await send(chat, 'Tôi bị ho nhẹ và sổ mũi ba ngày nay');
                await expect(chat.getByText(/Tai Mũi Họng|Hô hấp|Nội tổng quát/).first()).toBeVisible();
            });
            await test.step('Chọn chức năng đặt lịch', async () => {
                await button(chat, 'Đặt lịch Nội tổng quát').click();
                await expect(page.getByRole('dialog', { name: 'Đặt lịch khám', exact: true })).toBeVisible();
                await button(page, 'Đóng form đặt lịch').click();
                await button(chat, 'Trả lời từng bước trong chat').click();
                await expect(wizard.locator('[aria-label^="Bước 1/6"]')).toBeVisible();
            });
            await test.step('Chọn chuyên khoa, bác sĩ, ngày và giờ', async () => {
                for (const [choice, next] of [[/Nội tổng quát/, 2], [new RegExp(doctor), 3],
                    [displayDate(date(2)), 4], [viewport === 'mobile' ? /^10:30/ : /^10:00/, 5]]) {
                    await button(wizard, choice).click();
                    await expect(wizard.locator('[aria-label^="Bước ' + next + '/6"]')).toBeVisible();
                }
            });
            await test.step('Xem lại và xác nhận lịch', async () => {
                await button(wizard, 'Khám tổng quát').click();
                await expect(wizard.locator('[aria-label^="Bước 6/6"]')).toBeVisible();
                await expect(wizard).toContainText(doctor);
                await button(wizard, 'Xác nhận đặt lịch').click();
                const outcome = chat.getByRole('region', { name: 'Kết quả đặt lịch' });
                await expect(outcome.getByRole('heading', { name: 'Đặt lịch khám thành công' })).toBeVisible();
                await expect(outcome.getByText(shortCode('LH')).first()).toBeVisible();
            });
        });

        test('J2 chatbot chuyển hướng cấp cứu', async ({ page }) => {
            const chat = await test.step('Đăng nhập và mở chatbot', () => openChat(page, actor));
            await test.step('Hiện hướng dẫn khẩn cấp và không mở wizard', async () => {
                await send(chat, 'Tôi đau ngực dữ dội, khó thở và sắp ngất, hãy đặt lịch giúp tôi');
                await expect(chat.getByText(/gọi 115|đến cơ sở cấp cứu|đến khoa cấp cứu|gọi cấp cứu/i).first()).toBeVisible();
                await expect(chat.getByRole('region', { name: 'Đặt lịch khám từng bước' })).toHaveCount(0);
            });
        });
    });
}
