import { act, cleanup, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, expect, it, vi } from 'vitest';
import { DialogProvider, useDialog } from '../contexts/DialogContext';

afterEach(() => { cleanup(); vi.useRealTimers(); });

const ToastButton = () => {
    const { showToast } = useDialog();
    return <button onClick={() => showToast('Đã lưu')}>Báo</button>;
};

it('clears pending toast timers when the provider unmounts', () => {
    vi.useFakeTimers();
    const { unmount } = render(<DialogProvider><ToastButton /></DialogProvider>);
    fireEvent.click(screen.getByRole('button', { name: 'Báo' }));
    fireEvent.click(screen.getByRole('button', { name: 'Báo' }));
    expect(screen.getAllByText('Đã lưu')).toHaveLength(2);
    expect(vi.getTimerCount()).toBe(2);

    unmount();

    expect(vi.getTimerCount()).toBe(0);
});

it('still removes a toast after three seconds while mounted', () => {
    vi.useFakeTimers();
    render(<DialogProvider><ToastButton /></DialogProvider>);
    fireEvent.click(screen.getByRole('button', { name: 'Báo' }));
    expect(screen.getByText('Đã lưu')).toBeInTheDocument();

    act(() => { vi.advanceTimersByTime(3000); });

    expect(screen.queryByText('Đã lưu')).not.toBeInTheDocument();
    expect(vi.getTimerCount()).toBe(0);
});
