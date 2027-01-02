import type { ReactNode } from 'react';
import { useInViewOnce } from './useInViewOnce';
import styles from './PublicMotion.module.css';

export type RevealDirection = 'up' | 'down' | 'left' | 'right' | 'fade';

const delayClasses = [
    styles.delay0,
    styles.delay1,
    styles.delay2,
    styles.delay3,
    styles.delay4,
    styles.delay5,
] as const;

interface RevealProps {
    children: ReactNode;
    direction?: RevealDirection;
    staggerIndex?: number;
    badgeDelay?: boolean;
    className?: string;
}

export function Reveal({ children, direction = 'up', staggerIndex, badgeDelay = false, className }: RevealProps) {
    const { ref, visible, armed } = useInViewOnce<HTMLDivElement>();
    const state = armed ? (visible ? 'visible' : 'armed') : 'static';
    const delayClass = badgeDelay
        ? styles.badgeDelay
        : typeof staggerIndex === 'number'
            ? delayClasses[Math.min(Math.max(staggerIndex, 0), delayClasses.length - 1)]
            : '';

    return (
        <div
            ref={ref}
            className={`${styles.reveal} ${delayClass} ${className ?? ''}`.trim()}
            data-reveal={state}
            data-direction={direction}
        >
            {children}
        </div>
    );
}
