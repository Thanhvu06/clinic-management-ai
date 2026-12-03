import { examine } from '../examination.mjs';
import { test } from '../fixture.mjs';

test('J6 bác sĩ khám và hoàn tất lượt đã tiếp nhận', async ({ browser, page }) => {
    await examine(page, browser);
});
