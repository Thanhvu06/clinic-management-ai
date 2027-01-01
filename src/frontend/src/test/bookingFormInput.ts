import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import { expect } from 'vitest';

/** Opens an antd Select by its row label and picks an option by its visible text. */
export async function pickOption(label: string, option: string | RegExp) {
    const select = await screen.findByRole('combobox', { name: label });
    await waitFor(() => expect(select).toBeEnabled());
    fireEvent.mouseDown(select);
    const items = await waitFor(() => {
        const found = [...document.querySelectorAll<HTMLElement>('.ant-select-dropdown:not(.ant-select-dropdown-hidden) .ant-select-item-option')]
            .filter(item => typeof option === 'string' ? item.textContent?.includes(option) : option.test(item.textContent ?? ''));
        expect(found.length).toBeGreaterThan(0);
        return found;
    });
    fireEvent.click(items[0]);
}

export const chooseSpecialty = (name: string | RegExp) => pickOption('Khoa', name);
export const chooseDoctor = (name: string | RegExp) => pickOption('Bác sĩ', name);

export const dayButton = (iso: string) => screen.findByRole('button', { name: new RegExp(iso.split('-').reverse().join('/')) });
export const chooseDay = async (iso: string) => { fireEvent.click(await dayButton(iso)); };
export const chooseTime = async (time: string) => { fireEvent.click(await screen.findByRole('button', { name: time })); };

export const reasonBox = () => screen.getByRole('textbox', { name: 'Lý do khám' });
export const typeReason = (value: string) => fireEvent.change(reasonBox(), { target: { value } });
export const confirmButton = () => screen.getByRole('button', { name: 'Xác nhận đặt lịch' });
export const confirmBooking = async () => {
    await waitFor(() => expect(confirmButton()).toBeEnabled());
    fireEvent.click(confirmButton());
};

/** What the reason-check endpoint answers for an ordinary reason. */
export const reasonAllowed = { success: true, message: '', data: { allowed: true } };

/** The booking chip opens the one-panel form; answering step by step is the option offered in the chat. */
export async function answerInSteps() {
    const link = await screen.findByRole('button', { name: 'Trả lời từng bước trong chat' });
    fireEvent.click(link);
    return link;
}

export const formPanel = () => within(screen.getByRole('dialog', { name: 'Đặt lịch khám' }));
