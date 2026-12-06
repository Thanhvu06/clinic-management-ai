import { button, expect, login, mobile, test } from '../fixture.mjs';

test('mobile chat fits above bottom actions and leaves room for the patient profile form', async ({ page }) => {
    await page.setViewportSize(mobile);
    await login(page, 'patient', '/patient');

    const chat = button(page, 'Mở Trợ lý ClinicCare AI');
    const save = button(page, 'Lưu thay đổi');
    const content = page.getByRole('main');
    await expect(chat).toBeVisible();
    await expect(save).toBeEnabled();
    const launcher = await chat.boundingBox();
    expect(launcher.width).toBe(48);
    expect(launcher.height).toBe(48);
    expect(launcher.y + launcher.height).toBeLessThan(mobile.height - 64);

    await content.evaluate(main => window.scrollBy(0, main.getBoundingClientRect().bottom - window.innerHeight));
    const action = await save.boundingBox();
    expect(action.y + action.height).toBeLessThan(launcher.y);
    await save.click({ trial: true });

    const desktop = { width: 1440, height: 900 };
    await page.setViewportSize(desktop);
    await expect.poll(() => chat.boundingBox()).toEqual({ x: desktop.width - 84, y: desktop.height - 84, width: 60, height: 60 });
});
