import '@testing-library/jest-dom/vitest';
import { configure } from '@testing-library/react';

// Data rendered after a mocked request can take over one second while the full jsdom suite saturates the CPU.
configure({ asyncUtilTimeout: 5000 });

if (typeof window !== 'undefined') {
    window.HTMLElement.prototype.scrollIntoView = () => {};

    if (typeof window.ResizeObserver === 'undefined') {
        class ResizeObserverStub {
            observe() {}
            unobserve() {}
            disconnect() {}
        }
        window.ResizeObserver = ResizeObserverStub as unknown as typeof ResizeObserver;
    }
}
