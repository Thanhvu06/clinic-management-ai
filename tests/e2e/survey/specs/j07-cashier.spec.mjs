import { checkout } from '../billing.mjs';
import { test } from '../fixture.mjs';

test('J7 thu ngân lập HD, thu TT và bệnh nhân xem hóa đơn', async ({ browser, page }) => {
    await checkout(page, browser);
});
