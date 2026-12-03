import { createRequire } from 'node:module';
import { readFileSync, writeFileSync } from 'node:fs';

export const { test, expect } = createRequire(new URL('../../../src/frontend/package.json', import.meta.url))('@playwright/test');
export const mobile = { width: 390, height: 844 };
export const doctor = 'Nguyễn Minh Khải';
export const specialty = 'Nội tổng quát';
export const patient = 'Nguyễn Đình Thành';
export const patientPhone = '0900000004';
export const walkInPatient = 'Trần Văn Bình';
export const walkInPhone = '0983000002';
export const confirmed = 'LH0040';

export function date(offset = 0) {
    const day = new Date(process.env.SURVEY_NOW);
    day.setUTCDate(day.getUTCDate() + offset);
    return day.toISOString().slice(0, 10);
}

export const displayDate = day => day.split('-').reverse().join('/');
export const button = (page, name) => page.getByRole('button', { name, exact: typeof name === 'string' });
export const heading = (page, name) => page.getByRole('heading', { name });
export const row = (page, text) => page.getByRole('row').filter({ hasText: text });
export const appointment = (page, code) => page.locator('[id^="appointment-card-"]').filter({ hasText: code });
export const shortCode = prefix => new RegExp('^' + prefix + '\\d{4,}$');
export const currency = (text = '') => Number(text.replace(/[^\d]/g, ''));

const accounts = {
    patient: 'patient', mobile: 'patient.01', walkIn: 'patient.02', chat: 'patient.03', mobileChat: 'patient.04',
    desk: 'reception', doctor: 'doctor', admin: 'admin', technician: 'technician'
};

// Same login form and returnUrl contract as Browser Acceptance.
export async function login(page, actor, route) {
    await page.clock.setFixedTime(new Date(process.env.SURVEY_NOW));
    await page.goto('/login?returnUrl=' + encodeURIComponent(route));
    await page.getByLabel('Email hoặc Số điện thoại').fill(accounts[actor] + '@cliniccare.local');
    await page.getByRole('textbox', { name: /Mật khẩu/ }).fill('Demo@12345');
    await button(page, /Đăng nhập vào hệ thống/).click();
    await expect(page).toHaveURL(url => url.pathname + url.search === route);
}

export async function withPage(browser, action) {
    const context = await browser.newContext({ baseURL: 'http://127.0.0.1:' + process.env.SURVEY_WEB_PORT, timezoneId: 'Asia/Ho_Chi_Minh' });
    const page = await context.newPage();
    try {
        return await action(page);
    } finally {
        await context.close();
    }
}

export async function signInAs(browser, actor, route, action) {
    return withPage(browser, async page => {
        await login(page, actor, route);
        return action(page);
    });
}

export function state() {
    try { return JSON.parse(readFileSync(process.env.SURVEY_STATE, 'utf8')); }
    catch (error) { if (error.code === 'ENOENT') return {}; throw error; }
}

export function remember(values) {
    writeFileSync(process.env.SURVEY_STATE, JSON.stringify({ ...state(), ...values }));
}

export async function assertLoaded(page, url, action) {
    const [response] = await Promise.all([page.waitForResponse(url), action()]);
    expect(response.ok(), url.toString()).toBe(true);
}

export async function confirm(page, message) {
    const dialog = page.getByRole('dialog').filter({ hasText: message });
    await expect(dialog).toBeVisible();
    await button(dialog, 'Xác nhận').click();
}

export async function acknowledge(page, message) {
    const dialog = page.getByRole('dialog').filter({ hasText: message });
    await expect(dialog).toBeVisible();
    await button(dialog, 'Đóng').click();
}
