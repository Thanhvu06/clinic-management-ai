import { useEffect, useRef, useState } from 'react';
import { usePrefersReducedMotion } from './usePrefersReducedMotion';

export function useInViewOnce<T extends HTMLElement = HTMLDivElement>(threshold = 0.12) {
    const ref = useRef<T | null>(null);
    const reducedMotion = usePrefersReducedMotion();
    const supportsObserver = typeof window !== 'undefined' && typeof window.IntersectionObserver === 'function';
    const [visible, setVisible] = useState<boolean>(() => reducedMotion || !supportsObserver);
    const [armed, setArmed] = useState<boolean>(false);

    useEffect(() => {
        if (reducedMotion || !supportsObserver) {
            setVisible(true);
            setArmed(false);
            return;
        }
        const element = ref.current;
        if (!element) {
            setVisible(true);
            return;
        }
        const rect = element.getBoundingClientRect();
        const inViewportNow = rect.top < (window.innerHeight || 900) && rect.bottom > 0;
        if (inViewportNow) {
            setVisible(true);
            setArmed(false);
            return;
        }

        setArmed(true);
        const observer = new window.IntersectionObserver(
            entries => {
                if (entries.some(entry => entry.isIntersecting)) {
                    setVisible(true);
                    observer.disconnect();
                }
            },
            { threshold, rootMargin: '0px 0px -40px 0px' },
        );
        observer.observe(element);
        return () => observer.disconnect();
    }, [reducedMotion, supportsObserver, threshold]);

    return { ref, visible, armed, reducedMotion };
}
