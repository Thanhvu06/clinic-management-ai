/// <reference types="node" />
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react';
import { createRef } from 'react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, expect, it, vi } from 'vitest';
import { AssistantLauncher } from '../components/assistant/AssistantLauncher';
import styles from '../components/MedicalChatWidget.module.css';
import { readFileSync } from 'node:fs';

const css = readFileSync('src/components/MedicalChatWidget.module.css', 'utf8');

function mount(route: string) {
    render(<MemoryRouter initialEntries={[route]}><span>1.000.000 đồng</span>
        <AssistantLauncher launcherRef={createRef()} label="Trợ lý" onOpen={vi.fn()} />
    </MemoryRouter>);
    return screen.getByRole('button', { name: 'Trợ lý' }).parentElement!;
}

afterEach(() => {
    cleanup();
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
    vi.useRealTimers();
});

it('hides the launcher on the booking page only below 768px', () => {
    expect(mount('/patient/book')).toHaveClass(styles.bookingPage);
    expect(css).toMatch(/@media \(width < 768px\)\s*\{\s*\.floating\.bookingPage\s*\{\s*display: none/);
});

it('hides while prescription text covers every position and returns when clear', () => {
    vi.useFakeTimers();
    vi.stubGlobal('innerWidth', 390);
    vi.stubGlobal('innerHeight', 844);
    const range = document.createRange();
    const rects = vi.fn().mockReturnValue([new DOMRect(330, 0, 50, 844)]);
    vi.spyOn(document, 'createRange').mockReturnValue(Object.assign(range, { getClientRects: rects }));
    const floating = mount('/patient/prescriptions');
    Object.defineProperties(floating, { offsetWidth: { value: 52 }, offsetHeight: { value: 52 } });
    vi.spyOn(floating, 'getBoundingClientRect').mockReturnValue(new DOMRect(320, 770, 52, 52));
    act(() => vi.advanceTimersByTime(200));
    expect(floating).toHaveClass(styles.obstructed);
    rects.mockReturnValue([new DOMRect(330, 790, 50, 30)]);
    fireEvent.scroll(window);
    act(() => vi.advanceTimersByTime(200));
    expect(floating).not.toHaveClass(styles.obstructed);
    expect(parseFloat(floating.style.getPropertyValue('--launcher-lift'))).toBeLessThanOrEqual(-54);
    fireEvent.scroll(window);
    expect(floating).toHaveClass(styles.obstructed);
});
