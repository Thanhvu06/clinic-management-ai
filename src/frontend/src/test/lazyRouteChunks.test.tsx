import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { cleanup, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { lazyPage } from '../routes/lazyPage';
import { ChunkErrorBoundary } from '../routes/ChunkErrorBoundary';
import { CHUNK_RELOAD_WINDOW_MS, isChunkLoadError, loadWithReload } from '../routes/chunkReload';

const chunkError = () => new TypeError('Failed to fetch dynamically imported module: http://localhost/assets/AdminUsers-abc.js');
const reload = vi.fn();

beforeEach(() => {
    window.sessionStorage.clear();
    reload.mockReset();
    vi.stubGlobal('location', { ...window.location, reload, pathname: '/admin/accounts' });
});
afterEach(() => {
    cleanup();
    vi.unstubAllGlobals();
    vi.useRealTimers();
});

describe('chunk load error detection', () => {
    it.each([
        'Failed to fetch dynamically imported module: /assets/x.js',
        'error loading dynamically imported module',
        'Importing a module script failed.',
        'Unable to preload CSS for /assets/x.css',
    ])('recognises "%s"', message => {
        expect(isChunkLoadError(new TypeError(message))).toBe(true);
    });

    it('ignores ordinary errors', () => {
        expect(isChunkLoadError(new Error('Cannot read properties of undefined'))).toBe(false);
    });
});

describe('loadWithReload', () => {
    it('reloads once when a chunk is missing, then surfaces the error if it fails again', async () => {
        vi.useFakeTimers({ toFake: ['Date'] });
        vi.setSystemTime(new Date('2026-12-08T08:00:00Z'));
        const pending = loadWithReload(() => Promise.reject(chunkError()));
        await Promise.resolve();
        await Promise.resolve();
        expect(reload).toHaveBeenCalledTimes(1);
        void pending;

        vi.setSystemTime(new Date(Date.now() + CHUNK_RELOAD_WINDOW_MS / 2));
        await expect(loadWithReload(() => Promise.reject(chunkError()))).rejects.toThrow('dynamically imported module');
        expect(reload).toHaveBeenCalledTimes(1);
    });

    it('does not reload for non-chunk errors', async () => {
        await expect(loadWithReload(() => Promise.reject(new Error('boom')))).rejects.toThrow('boom');
        expect(reload).not.toHaveBeenCalled();
    });
});

describe('lazyPage', () => {
    it('shows the loading state, then the page', async () => {
        const Page = lazyPage(() => Promise.resolve(({ name }: { name: string }) => <h1>Trang {name}</h1>));
        render(<Page name="bệnh nhân" />);
        expect(screen.getByText('Đang tải trang...')).toBeInTheDocument();
        expect(await screen.findByRole('heading', { name: 'Trang bệnh nhân' })).toBeInTheDocument();
    });

    it('shows a retry error instead of a blank page when the chunk stays missing', async () => {
        window.sessionStorage.setItem('cc-chunk-reload-at', String(Date.now()));
        const consoleError = vi.spyOn(console, 'error').mockImplementation(() => {});
        const Page = lazyPage(() => Promise.reject(chunkError()));
        render(<Page />);
        expect(await screen.findByText('Không tải được trang')).toBeInTheDocument();
        await userEvent.click(screen.getByRole('button', { name: /Thử lại/ }));
        expect(reload).toHaveBeenCalledTimes(1);
        consoleError.mockRestore();
    });
});

describe('ChunkErrorBoundary silent mode', () => {
    it('hides a missing optional widget instead of showing a page error', () => {
        const consoleError = vi.spyOn(console, 'error').mockImplementation(() => {});
        const Broken = () => { throw chunkError(); };
        const { container } = render(<><p>Nội dung trang</p><ChunkErrorBoundary silent><Broken /></ChunkErrorBoundary></>);
        expect(screen.getByText('Nội dung trang')).toBeInTheDocument();
        expect(screen.queryByText('Không tải được trang')).not.toBeInTheDocument();
        expect(container.childElementCount).toBe(1);
        consoleError.mockRestore();
    });
});

describe('App route splitting', () => {
    const appSource = readFileSync(resolve(__dirname, '../App.tsx'), 'utf8');

    it('loads every page and the staff layout lazily', () => {
        const staticImports = [...appSource.matchAll(/^import .* from '(.+)';$/gm)].map(match => match[1]);
        expect(staticImports.filter(path => path.startsWith('./pages/'))).toEqual([]);
        expect(staticImports).not.toContain('./layouts/MainLayout');
        expect(appSource).toMatch(/lazyPage\(\(\) => import\('\.\/layouts\/MainLayout'\)/);
    });
});
