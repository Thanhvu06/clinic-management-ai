import { Suspense, createElement, lazy, type ComponentType } from 'react';
import { LoadingState } from '../components/common/LoadingState';
import { ChunkErrorBoundary } from './ChunkErrorBoundary';
import { loadWithReload } from './chunkReload';

export function lazyPage<P extends object>(load: () => Promise<ComponentType<P>>, fallbackHeight?: string): ComponentType<P> {
    const LazyComponent = lazy(() => loadWithReload(load).then(component => ({ default: component })));
    const fallback = createElement(LoadingState, { message: 'Đang tải trang...', height: fallbackHeight });
    function LazyPage(props: P) {
        return createElement(ChunkErrorBoundary, null, createElement(Suspense, { fallback }, createElement(LazyComponent, props)));
    }
    return LazyPage;
}
