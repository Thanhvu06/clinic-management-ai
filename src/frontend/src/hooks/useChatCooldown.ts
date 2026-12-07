import { useEffect, useRef, useState } from 'react';

type RateLimitError = {
    status?: number;
    errorCode?: string;
    retryAfterSeconds?: number;
    response?: { status?: number; data?: { retryAfterSeconds?: number } };
    data?: { retryAfterSeconds?: number };
} | null | undefined;

export const isRateLimitError = (error: unknown): boolean => {
    const value = error as RateLimitError;
    return value?.status === 429 || value?.response?.status === 429 || value?.errorCode === 'TOO_MANY_REQUESTS';
};

export const readRetryAfterSeconds = (error: unknown): number => {
    const value = error as RateLimitError;
    const seconds = Number(value?.retryAfterSeconds ?? value?.response?.data?.retryAfterSeconds ?? value?.data?.retryAfterSeconds ?? 0);
    return Number.isFinite(seconds) ? Math.max(0, Math.ceil(seconds)) : 0;
};

/** Counts down the server's Retry-After for the chat box and reports when sending is allowed again. */
export function useChatCooldown(onEnd: () => void) {
    const [cooldownSeconds, setCooldownSeconds] = useState(0);
    const untilRef = useRef(0);
    const onEndRef = useRef(onEnd);
    useEffect(() => { onEndRef.current = onEnd; }, [onEnd]);

    const active = cooldownSeconds > 0;
    useEffect(() => {
        if (!active) return;
        const timer = window.setInterval(() => {
            const next = Math.max(0, Math.ceil((untilRef.current - Date.now()) / 1000));
            setCooldownSeconds(next);
            if (next === 0) onEndRef.current();
        }, 1000);
        return () => window.clearInterval(timer);
    }, [active]);

    const startCooldown = (error: unknown) => {
        const seconds = readRetryAfterSeconds(error);
        if (!isRateLimitError(error) || seconds <= 0) return;
        untilRef.current = Date.now() + seconds * 1000;
        setCooldownSeconds(seconds);
    };

    return { cooldownSeconds, startCooldown };
}
