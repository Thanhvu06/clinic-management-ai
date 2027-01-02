import { useEffect, useState } from 'react';
import { useInViewOnce } from './useInViewOnce';

interface AnimatedCounterProps {
    value: number;
    suffix?: string;
    durationMs?: number;
    className?: string;
}

export function AnimatedCounter({ value, suffix = '', durationMs = 1000, className }: AnimatedCounterProps) {
    const { ref, visible, reducedMotion } = useInViewOnce<HTMLSpanElement>(0.2);
    const [displayValue, setDisplayValue] = useState<number>(() => (reducedMotion ? value : 0));

    useEffect(() => {
        if (value <= 0 || reducedMotion || typeof window === 'undefined' || typeof window.requestAnimationFrame !== 'function') {
            setDisplayValue(value);
            return;
        }
        if (!visible) return;

        let frameId = 0;
        let startedAt: number | null = null;
        const step = (timestamp: number) => {
            if (startedAt === null) startedAt = timestamp;
            const progress = Math.min((timestamp - startedAt) / durationMs, 1);
            const eased = 1 - Math.pow(1 - progress, 3);
            setDisplayValue(Math.round(eased * value));
            if (progress < 1) {
                frameId = window.requestAnimationFrame(step);
            }
        };
        frameId = window.requestAnimationFrame(step);
        return () => window.cancelAnimationFrame(frameId);
    }, [durationMs, reducedMotion, value, visible]);

    const finalText = `${value}${suffix}`;
    const shownText = `${reducedMotion ? value : displayValue}${suffix}`;

    return (
        <span ref={ref} className={className}>
            <span className="visually-hidden">{finalText}</span>
            <span aria-hidden="true">{shownText}</span>
        </span>
    );
}
