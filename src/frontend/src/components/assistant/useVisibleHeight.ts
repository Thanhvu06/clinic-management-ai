import { useEffect, type RefObject } from 'react';

/** iOS keeps the layout height when the keyboard opens; the visible height keeps the composer above it. */
export function useVisibleHeight(target: RefObject<HTMLElement | null>, active: boolean) {
    useEffect(() => {
        const viewport = window.visualViewport;
        const element = target.current;
        if (!active || !viewport || !element) return;
        const update = () => {
            element.style.setProperty('--chat-visible-height', `${Math.round(viewport.height)}px`);
            element.style.setProperty('--chat-visible-top', `${Math.round(viewport.offsetTop)}px`);
        };
        update();
        viewport.addEventListener('resize', update);
        viewport.addEventListener('scroll', update);
        return () => {
            viewport.removeEventListener('resize', update);
            viewport.removeEventListener('scroll', update);
        };
    }, [active, target]);
}
