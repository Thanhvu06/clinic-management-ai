import { act, cleanup, render, screen } from '@testing-library/react';
import type { ModalProps } from 'antd';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { BookingFormHost } from '../components/booking/BookingFormModal';

const modal = vi.hoisted(() => ({ opened: undefined as ((open: boolean) => void) | undefined }));
vi.mock('antd', async importOriginal => ({ ...await importOriginal<typeof import('antd')>(), Modal: ({ afterOpenChange, children }: ModalProps) => {
    modal.opened = afterOpenChange;
    return <div role="dialog">{children}</div>;
} }));
vi.mock('../contexts/ChatContext', () => ({ useOptionalChatContext: () => ({ bookingForm: {}, closeBookingForm: vi.fn(), addMessage: vi.fn() }) }));
vi.mock('../components/booking/useBookingForm', () => ({ useBookingForm: () => ({ booked: null, submitting: false }) }));
vi.mock('../components/booking/BookingForm', () => ({ BookingForm: () => <input aria-label="Khoa" /> }));
vi.mock('../components/booking/BookingSummary', () => ({ BookingSummary: () => null }));
vi.mock('../pages/patient/OnlineBookingNotice', () => ({ OnlineBookingNotice: ({ children }: { children: React.ReactNode }) => <>{children}</> }));

beforeEach(() => { render(<BookingFormHost />); });
afterEach(cleanup);

it('keeps the field the patient opened before the panel finished appearing', () => {
    const field = screen.getByRole('textbox', { name: 'Khoa' });
    field.focus();
    act(() => modal.opened?.(true));
    expect(field).toHaveFocus();
});

it('moves the focus into the panel when nothing inside it has focus yet', () => {
    act(() => modal.opened?.(true));
    expect(screen.getByRole('dialog')).toContainElement(document.activeElement as HTMLElement);
});
