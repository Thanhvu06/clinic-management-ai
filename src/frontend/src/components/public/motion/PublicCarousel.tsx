import { useCallback, useEffect, useRef, useState, type KeyboardEvent, type ReactNode, type TouchEvent } from 'react';
import { ChevronLeft, ChevronRight, Pause, Play } from 'lucide-react';
import { usePrefersReducedMotion } from './usePrefersReducedMotion';
import styles from './PublicCarousel.module.css';

export interface CarouselItem {
    key: string | number;
    label: string;
    content: ReactNode;
}

interface PublicCarouselProps {
    ariaLabel: string;
    items: CarouselItem[];
    variant?: 'slide' | 'coverflow';
    initialIndex?: number;
    autoPlayMs?: number;
    className?: string;
}

const shiftClasses = [
    styles.shift0,
    styles.shift1,
    styles.shift2,
    styles.shift3,
    styles.shift4,
    styles.shift5,
    styles.shift6,
    styles.shift7,
    styles.shift8,
    styles.shift9,
] as const;

export function PublicCarousel({
    ariaLabel,
    items,
    variant = 'slide',
    initialIndex,
    autoPlayMs = 5000,
    className,
}: PublicCarouselProps) {
    const count = items.length;
    const reducedMotion = usePrefersReducedMotion();
    const defaultStart = initialIndex ?? (variant === 'coverflow' && count >= 3 ? 1 : 0);
    const [activeIndex, setActiveIndex] = useState(defaultStart);
    const [userPaused, setUserPaused] = useState(false);
    const [hovered, setHovered] = useState(false);
    const [focused, setFocused] = useState(false);
    const [tabHidden, setTabHidden] = useState(
        () => typeof document !== 'undefined' && document.visibilityState === 'hidden',
    );
    const touchStartX = useRef<number | null>(null);

    const safeIndex = count > 0 ? activeIndex % count : 0;

    const goNext = useCallback(() => {
        if (count <= 1) return;
        setActiveIndex(prev => (prev + 1) % count);
    }, [count]);

    const goPrev = useCallback(() => {
        if (count <= 1) return;
        setActiveIndex(prev => (prev - 1 + count) % count);
    }, [count]);

    useEffect(() => {
        if (typeof document === 'undefined') return;
        const onVisibility = () => setTabHidden(document.visibilityState === 'hidden');
        document.addEventListener('visibilitychange', onVisibility);
        return () => document.removeEventListener('visibilitychange', onVisibility);
    }, []);

    const autoRunning = !reducedMotion && !userPaused && !hovered && !focused && !tabHidden && count > 1 && autoPlayMs > 0;

    useEffect(() => {
        if (!autoRunning) return;
        const timer = window.setInterval(goNext, autoPlayMs);
        return () => window.clearInterval(timer);
    }, [autoPlayMs, autoRunning, goNext]);

    const handleKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
        if (event.key === 'ArrowRight') {
            event.preventDefault();
            goNext();
        } else if (event.key === 'ArrowLeft') {
            event.preventDefault();
            goPrev();
        }
    };

    const handleTouchStart = (event: TouchEvent<HTMLDivElement>) => {
        touchStartX.current = event.touches[0]?.clientX ?? null;
    };

    const handleTouchEnd = (event: TouchEvent<HTMLDivElement>) => {
        if (touchStartX.current === null) return;
        const endX = event.changedTouches[0]?.clientX ?? touchStartX.current;
        const delta = endX - touchStartX.current;
        touchStartX.current = null;
        if (Math.abs(delta) < 40) return;
        if (delta < 0) goNext();
        else goPrev();
    };

    if (count === 0) return null;

    const shiftClass = shiftClasses[Math.min(safeIndex, shiftClasses.length - 1)];

    return (
        <div
            className={`${styles.carousel} ${className ?? ''}`.trim()}
            role="region"
            aria-roledescription="băng trượt"
            aria-label={ariaLabel}
            data-auto-running={autoRunning ? 'true' : 'false'}
            onMouseEnter={() => setHovered(true)}
            onMouseLeave={() => setHovered(false)}
            onFocus={() => setFocused(true)}
            onBlur={event => {
                if (!event.currentTarget.contains(event.relatedTarget as Node | null)) {
                    setFocused(false);
                }
            }}
            onKeyDown={handleKeyDown}
        >
            <div
                className={`${styles.viewport} ${variant === 'coverflow' ? styles.coverflowViewport : ''}`.trim()}
                onTouchStart={handleTouchStart}
                onTouchEnd={handleTouchEnd}
            >
                {variant === 'coverflow' ? (
                    <div className={`${styles.coverflowTrack} ${shiftClass}`}>
                        {items.map((item, idx) => {
                            const isActive = idx === safeIndex;
                            const isSide = Math.abs(idx - safeIndex) === 1;
                            const slotClass = isActive
                                ? styles.coverflowActive
                                : isSide
                                    ? styles.coverflowSide
                                    : '';
                            return (
                                <div
                                    key={item.key}
                                    className={`${styles.coverflowSlot} ${slotClass}`.trim()}
                                    data-slide-position={isActive ? 'active' : isSide ? 'side' : 'far'}
                                    onFocus={() => setActiveIndex(idx)}
                                >
                                    {item.content}
                                </div>
                            );
                        })}
                    </div>
                ) : (
                    <div className={styles.slideStage}>
                        {items.map((item, idx) => (
                            <div
                                key={item.key}
                                className={`${styles.slideItem} ${idx === safeIndex ? styles.slideItemActive : ''}`}
                                aria-hidden={idx !== safeIndex || undefined}
                            >
                                {item.content}
                            </div>
                        ))}
                    </div>
                )}
            </div>

            {count > 1 && (
                <div className={styles.controls}>
                    <div className={styles.navGroup}>
                        <button type="button" className={styles.arrowBtn} onClick={goPrev} aria-label="Mục trước">
                            <ChevronLeft size={20} aria-hidden="true" />
                        </button>
                        <button type="button" className={styles.arrowBtn} onClick={goNext} aria-label="Mục tiếp theo">
                            <ChevronRight size={20} aria-hidden="true" />
                        </button>
                        <button
                            type="button"
                            className={styles.pauseBtn}
                            onClick={() => setUserPaused(prev => !prev)}
                        >
                            {userPaused || reducedMotion ? <Play size={15} aria-hidden="true" /> : <Pause size={15} aria-hidden="true" />}
                            <span>{userPaused || reducedMotion ? 'Tiếp tục' : 'Tạm dừng'}</span>
                        </button>
                    </div>
                    <div className={styles.dots} role="group" aria-label="Chọn mục hiển thị">
                        {items.map((item, idx) => (
                            <button
                                key={item.key}
                                type="button"
                                className={`${styles.dotBtn} ${idx === safeIndex ? styles.dotActive : ''}`}
                                aria-label={`Chuyển tới ${item.label}`}
                                aria-current={idx === safeIndex ? 'true' : undefined}
                                onClick={() => setActiveIndex(idx)}
                            >
                                <span className={styles.dotVisual} aria-hidden="true" />
                            </button>
                        ))}
                    </div>
                </div>
            )}
        </div>
    );
}
