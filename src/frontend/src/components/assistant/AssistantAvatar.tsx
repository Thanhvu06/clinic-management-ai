import styles from './AssistantAvatar.module.css';

export type AssistantAvatarSize = 32 | 40 | 48 | 72 | 96;

const sizeClass: Record<AssistantAvatarSize, string> = {
    32: styles.size32,
    40: styles.size40,
    48: styles.size48,
    72: styles.size72,
    96: styles.size96,
};

interface Props {
    size?: AssistantAvatarSize;
    className?: string;
    animate?: boolean;
    wave?: boolean;
}

export function AssistantAvatar({ size = 40, className, animate = true, wave = false }: Props) {
    const motionClasses = [
        animate ? styles.animated : '',
        animate && wave ? styles.waveOnce : '',
    ].filter(Boolean).join(' ');
    return (
        <span className={`${styles.wrap} ${sizeClass[size]} ${motionClasses} ${className ?? ''}`.trim()} data-assistant-avatar aria-hidden="true">
            <svg viewBox="0 0 96 96" className={styles.svg} aria-hidden="true" focusable="false">
                <circle cx="48" cy="48" r="46" className={styles.backdrop} />
                <path d="M 22 86 C 26 74, 36 70, 48 70 C 60 70, 70 74, 74 86 A 46 46 0 0 1 22 86 Z" className={styles.collar} />
                <circle cx="48" cy="54" r="24" className={styles.face} />
                <path d="M 25 41 C 27 25, 36 18, 48 18 C 60 18, 69 25, 71 41 Z" className={styles.cap} />
                <rect x="23" y="38" width="50" height="7" rx="3.5" className={styles.capBrim} />
                <rect x="45.5" y="22.5" width="5" height="13" rx="1.5" className={styles.cross} />
                <rect x="41.5" y="26.5" width="13" height="5" rx="1.5" className={styles.cross} />
                <circle cx="39" cy="54" r="3.4" className={styles.eye} />
                <circle cx="57" cy="54" r="3.4" className={styles.eye} />
                <circle cx="40.2" cy="52.7" r="1.1" className={styles.eyeShine} />
                <circle cx="58.2" cy="52.7" r="1.1" className={styles.eyeShine} />
                <ellipse cx="32.5" cy="60.5" rx="4.4" ry="2.7" className={styles.blush} />
                <ellipse cx="63.5" cy="60.5" rx="4.4" ry="2.7" className={styles.blush} />
                <path d="M 41 62.5 Q 48 68.5 55 62.5" className={styles.smile} />
            </svg>
        </span>
    );
}
