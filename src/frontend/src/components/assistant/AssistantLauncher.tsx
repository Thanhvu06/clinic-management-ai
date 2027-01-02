import { useEffect, useRef, useState, type RefObject } from 'react';
import { MessageCircle, X } from 'lucide-react';
import { useLocation } from 'react-router-dom';
import { AssistantAvatar } from './AssistantAvatar';
import { useLauncherPlacement } from './useLauncherPlacement';
import motionStyles from './AssistantLauncherMotion.module.css';
import styles from '../MedicalChatWidget.module.css';

const GREETED_KEY = 'cliniccare_assistant_greeted';
const GREETING_MS = 8000;
const QUIET_ROUTES = ['/login', '/register', '/patient/book'];

const greeted = () => { try { return sessionStorage.getItem(GREETED_KEY) === '1'; } catch { return true; } };

interface Props {
    launcherRef: RefObject<HTMLButtonElement | null>;
    label: string;
    onOpen: () => void;
    calm?: boolean;
    greeting?: { onBook: () => void; onAskSpecialty: () => void; onContact: () => void };
}

export function AssistantLauncher({ launcherRef, label, onOpen, calm = false, greeting }: Props) {
    const { pathname } = useLocation();
    const [greets, setGreets] = useState(() => Boolean(greeting) && !QUIET_ROUTES.includes(pathname) && !greeted() &&
        Boolean(window.matchMedia?.('(min-width: 1025px)').matches));
    // The greeting stays invisible until a spot that covers nothing is found, and is skipped when there is none.
    const [placed, setPlaced] = useState(false);
    const [scrollHidden, setScrollHidden] = useState(false);
    const scrollStart = useRef(0);
    const lastScrollY = useRef(0);
    const floating = useRef<HTMLDivElement>(null);
    useLauncherPlacement(floating, pathname, clear => { setPlaced(clear); if (!clear && placed) setGreets(false); });

    const isPatientOrStaffRoute = /^\/(?:patient|admin|doctor|reception|pharmacy|diagnostics|lab)(?:\/|$)/.test(pathname);

    useEffect(() => {
        if (typeof window === 'undefined' || isPatientOrStaffRoute) return;
        let idleTimer = 0;
        lastScrollY.current = window.scrollY;
        const onScroll = () => {
            const currentY = window.scrollY;
            const prevY = lastScrollY.current;
            lastScrollY.current = currentY;
            window.clearTimeout(idleTimer);
            const focused = document.activeElement === launcherRef.current;
            if (!focused && currentY > prevY + 6 && currentY > 40) {
                setScrollHidden(true);
                idleTimer = window.setTimeout(() => setScrollHidden(false), 480);
            } else if (currentY < prevY - 4 || currentY <= 40 || focused) {
                setScrollHidden(false);
            }
        };
        window.addEventListener('scroll', onScroll, { passive: true });
        return () => {
            window.clearTimeout(idleTimer);
            window.removeEventListener('scroll', onScroll);
        };
    }, [launcherRef, pathname, isPatientOrStaffRoute]);

    useEffect(() => {
        if (!greets || !placed) return;
        try { sessionStorage.setItem(GREETED_KEY, '1'); } catch { /* Without storage the greeting simply may return on reload. */ }
        scrollStart.current = window.scrollY;
        const close = () => setGreets(false);
        const onScroll = () => { if (Math.abs(window.scrollY - scrollStart.current) > 40) close(); };
        const timer = window.setTimeout(close, GREETING_MS);
        window.addEventListener('scroll', onScroll, { passive: true });
        return () => { window.clearTimeout(timer); window.removeEventListener('scroll', onScroll); };
    }, [greets, placed]);

    const choose = (run?: () => void) => () => { setGreets(false); run?.(); };
    const isPrescriptions = pathname === '/patient/prescriptions';
    const placement = pathname === '/patient/book' ? styles.bookingPage
        : isPrescriptions ? `${styles.prescriptions} ${placed ? '' : styles.obstructed}` : '';
    const mobileClass = !isPatientOrStaffRoute ? motionStyles.mobileFloating : '';
    const scrollHiddenClass = !isPatientOrStaffRoute && scrollHidden ? motionStyles.mobileScrollHidden : '';
    return <div
        ref={floating}
        className={`${styles.floating} ${placement} ${mobileClass} ${scrollHiddenClass}`.trim()}
        data-scroll-hidden={!isPatientOrStaffRoute && scrollHidden ? 'true' : undefined}
    >
        {!calm && greets && greeting && <section className={`${styles.greeting} ${placed ? 'cc-enter' : styles.unplaced}`} aria-label="Lời chào của trợ lý">
            <button type="button" className={styles.greetingClose} aria-label="Đóng lời chào" onClick={choose()}><X size={16} /></button>
            <p>Bạn cần đặt lịch hay hỏi gì không?</p>
            <div>
                <button type="button" className={styles.greetingPrimary} onClick={choose(greeting.onBook)}>Đặt lịch khám</button>
                <button type="button" onClick={choose(greeting.onAskSpecialty)}>Nên khám khoa nào</button>
                <button type="button" onClick={choose(greeting.onContact)}>Liên hệ</button>
            </div>
        </section>}
        <button
            ref={launcherRef}
            type="button"
            className={`${styles.launcher} ${!isPatientOrStaffRoute ? motionStyles.mobileLauncherBtn : ''} ${!calm && !QUIET_ROUTES.includes(pathname) ? motionStyles.nudgeOnce : ''}`.trim()}
            onClick={() => { setGreets(false); onOpen(); }}
            aria-label={label}
        >
            {calm
                ? <MessageCircle size={24} aria-hidden="true" />
                : <AssistantAvatar size={48} animate={!calm} className={`${styles.launcherAvatar} ${!isPatientOrStaffRoute ? motionStyles.mobileLauncherAvatar : ''}`.trim()} />}
        </button>
    </div>;
}
