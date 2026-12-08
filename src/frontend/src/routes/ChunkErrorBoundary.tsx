import { Component, type ErrorInfo, type ReactNode } from 'react';
import { InlineError } from '../components/common/InlineError';
import { isChunkLoadError } from './chunkReload';
import styles from './guards.module.css';

interface BoundaryState {
    error: unknown;
}

export class ChunkErrorBoundary extends Component<{ children: ReactNode; silent?: boolean }, BoundaryState> {
    state: BoundaryState = { error: null };

    static getDerivedStateFromError(error: unknown): BoundaryState {
        return { error };
    }

    componentDidCatch(error: unknown, info: ErrorInfo) {
        if (isChunkLoadError(error)) console.error('Route chunk failed to load', error, info.componentStack);
    }

    render() {
        const { error } = this.state;
        if (error === null) return this.props.children;
        // Only chunk failures are handled here; other render errors keep propagating as before.
        if (!isChunkLoadError(error)) throw error;
        // A missing optional widget must not cover the page it sits on.
        if (this.props.silent) return null;
        return (
            <div className={styles.chunkError}>
                <InlineError
                    title="Không tải được trang"
                    message="Ứng dụng có thể vừa được cập nhật hoặc kết nối mạng bị gián đoạn. Bấm Thử lại để tải lại trang."
                    onRetry={() => window.location.reload()}
                />
            </div>
        );
    }
}
