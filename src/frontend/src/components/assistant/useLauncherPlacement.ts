import { useEffect, useRef, type RefObject } from 'react';

const STEP = 12;
const GRID = 24;
const HEADER = 72;
const CARD_HEIGHT = 120;
const SETTLE_MS = 140;
const INTERACTIVE = 'a, button, input, select, textarea, summary, [role="button"], [role="combobox"]';

const intersects = (a: DOMRect, b: DOMRect) => a.left < b.right && a.right > b.left && a.top < b.bottom && a.bottom > b.top;

function textUnder(element: Element, box: DOMRect): boolean {
    return [...element.childNodes].some(node => {
        if (node.nodeType !== Node.TEXT_NODE || !node.textContent?.trim()) return false;
        const range = document.createRange();
        range.selectNodeContents(node);
        return [...range.getClientRects()].some(rect => intersects(rect, box));
    });
}

/** 0 when the box covers nothing readable; controls weigh more than text. */
function coverage(box: DOMRect, own: Element): number {
    let score = 0;
    const seen = new Set<Element>();
    const columns = Math.max(2, Math.ceil(box.width / GRID));
    const rows = Math.max(2, Math.ceil(box.height / GRID));
    for (let column = 0; column <= columns; column++)
        for (let row = 0; row <= rows; row++) {
            const x = box.left + 2 + (box.width - 4) * column / columns;
            const y = box.top + 2 + (box.height - 4) * row / rows;
            const element = document.elementsFromPoint(x, y).find(item => !own.contains(item));
            if (!element || seen.has(element)) continue;
            seen.add(element);
            const control = element.closest(INTERACTIVE);
            // A whole card can be one link; its picture may be covered, its text and real buttons may not.
            const isCard = control instanceof HTMLElement && control.offsetHeight > CARD_HEIGHT;
            if (control && !isCard) score += 10;
            else if (textUnder(element, box)) score += 1;
        }
    return score;
}

function occupiedRects(own: Element) {
    const rects = Array.from(document.querySelectorAll(INTERACTIVE))
        .filter(element => !own.contains(element)).map(element => element.getBoundingClientRect());
    const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
    const range = document.createRange();
    for (let node = walker.nextNode(); node; node = walker.nextNode()) {
        if (own.contains(node) || !node.textContent?.trim()) continue;
        range.selectNodeContents(node);
        rects.push(...range.getClientRects());
    }
    return rects;
}

/** Lifts the floating controls to the nearest spot that covers no button or text once scrolling stops. */
export function useLauncherPlacement(target: RefObject<HTMLElement | null>, route: string, onPlaced?: (clear: boolean) => void) {
    const lift = useRef(0);
    const report = useRef(onPlaced);
    useEffect(() => { report.current = onPlaced; });
    useEffect(() => {
        let timer = 0;
        const prescriptions = () => route === '/patient/prescriptions' && window.innerWidth < 768;
        if (!prescriptions() && typeof document.elementsFromPoint !== 'function') { report.current?.(true); return; }
        const place = () => {
            const element = target.current;
            if (!element) return;
            const height = element.offsetHeight;
            const width = element.offsetWidth;
            const rect = element.getBoundingClientRect();
            const bottom = parseFloat(getComputedStyle(element).bottom) || 0;
            const top = window.innerHeight - bottom - height;
            const occupied = prescriptions() ? occupiedRects(element) : null;
            let best = { lift: 0, score: Infinity };
            for (let offset = 0; offset <= Math.max(0, top - HEADER); offset += STEP) {
                const box = new DOMRect(rect.right - width, top - offset, width, height);
                const score = occupied ? Number(occupied.some(item => intersects(item, box))) : coverage(box, element);
                if (score < best.score) best = { lift: offset, score };
                if (score === 0) break;
            }
            lift.current = best.lift;
            element.style.setProperty('--launcher-lift', `${-best.lift}px`);
            report.current?.(best.score === 0);
        };
        const schedule = () => {
            if (prescriptions()) report.current?.(false);
            window.clearTimeout(timer);
            timer = window.setTimeout(place, SETTLE_MS);
        };
        schedule();
        window.addEventListener('scroll', schedule, { passive: true, capture: route === '/patient/prescriptions' });
        window.addEventListener('resize', schedule);
        const observer = typeof ResizeObserver === 'undefined' ? null : new ResizeObserver(schedule);
        observer?.observe(document.body);
        if (target.current) observer?.observe(target.current);
        // Loaded data can move text under the button without changing the page height or the scroll position.
        const content = new MutationObserver(schedule);
        content.observe(document.body, { childList: true, subtree: true });
        return () => {
            window.clearTimeout(timer);
            window.removeEventListener('scroll', schedule, route === '/patient/prescriptions');
            window.removeEventListener('resize', schedule);
            observer?.disconnect();
            content.disconnect();
        };
    }, [target, route]);
}
