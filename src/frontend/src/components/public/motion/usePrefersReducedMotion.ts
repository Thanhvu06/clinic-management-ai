import { useEffect, useState } from 'react';

const QUERY = '(prefers-reduced-motion: reduce)';

export function getPrefersReducedMotion(): boolean {
    if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') {
        return false;
    }
    return Boolean(window.matchMedia(QUERY)?.matches);
}

export function usePrefersReducedMotion(): boolean {
    const [reduced, setReduced] = useState<boolean>(getPrefersReducedMotion);

    useEffect(() => {
        if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') return;
        const media = window.matchMedia(QUERY);
        if (!media) return;
        const onChange = (event: MediaQueryListEvent) => setReduced(event.matches);
        setReduced(Boolean(media.matches));
        if (typeof media.addEventListener === 'function') {
            media.addEventListener('change', onChange);
            return () => media.removeEventListener('change', onChange);
        }
        if (typeof media.addListener === 'function') {
            media.addListener(onChange);
            return () => media.removeListener(onChange);
        }
    }, []);

    return reduced;
}
