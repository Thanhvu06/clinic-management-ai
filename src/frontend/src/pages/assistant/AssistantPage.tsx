import { useEffect, useId, useRef, useState, type ReactNode } from 'react';
import { CalendarDays, FlaskConical, ListChecks, MessageCircleQuestion, Phone, Pill, Receipt, ShieldPlus } from 'lucide-react';
import { Link, Navigate } from 'react-router-dom';
import axiosClient from '../../api/axiosClient';
import { closedDaysApi } from '../../api/closedDaysApi';
import { useAuth } from '../../auth/AuthContext';
import { AssistantAvatar } from '../../components/assistant/AssistantAvatar';
import { AssistantChat } from '../../components/assistant/AssistantChat';
import { AssistantInvite } from '../../components/assistant/AssistantInvite';
import { ASSISTANT_PATH } from '../../components/assistant/assistantPath';
import { usePatientChat } from '../../components/assistant/usePatientChat';
import { useVisibleHeight } from '../../components/assistant/useVisibleHeight';
import type { BookingSpecialty } from '../../components/booking/useBookingForm';
import { useChatContext } from '../../contexts/ChatContext';
import chatStyles from '../../components/MedicalChatWidget.module.css';
import { vietnamDate } from '../public/landing/slotHelpers';
import type { ApiResponse } from '../../types';
import {
    getCalmGreeting,
    getVietnamGreeting,
    resolveUpcomingAppointmentNotice,
    type UpcomingAppointmentItem,
    type UpcomingAppointmentNotice,
} from './assistantGreeting';
import { ClinicContact } from './ClinicContact';
import { DataUseNote } from './DataUseNote';
import { SpecialtyPills } from './SpecialtyPills';
import styles from './AssistantPage.module.css';

const ASK_SPECIALTY = 'Tôi nên khám chuyên khoa nào?';
const FALLBACK_SUBTITLE = 'Mình giúp bạn đặt lịch và tra cứu hồ sơ';
const questions = [
    'Tôi bị ngứa và nổi mẩn, nên khám khoa nào?',
    'Phí khám từng chuyên khoa là bao nhiêu?',
    'Đi khám lần đầu cần mang theo gì?',
    'Phòng khám mở cửa lúc nào?'
];

const addDaysIso = (iso: string, days: number): string => {
    const [year, month, day] = iso.slice(0, 10).split('-').map(Number);
    return new Date(Date.UTC(year, month - 1, day + days)).toISOString().slice(0, 10);
};

interface TaskGridProps {
    onBook?: () => void;
    onAsk?: () => void;
    disabled?: boolean;
}

function TaskGrid({ onBook, onAsk, disabled }: TaskGridProps) {
    const id = useId();
    return (
        <div className={styles.tasks}>
            {onBook && (
                <button
                    type="button"
                    className={`${styles.taskCard} ${styles.bookTask}`}
                    aria-labelledby={`${id}-book-t`}
                    aria-describedby={`${id}-book-d`}
                    onClick={onBook}
                    disabled={disabled}
                >
                    <span className={`${styles.taskIcon} ${styles.iconBook}`} aria-hidden="true">
                        <CalendarDays size={20} />
                    </span>
                    <span className={styles.taskBody}>
                        <span id={`${id}-book-t`} className={styles.taskTitle}>Đặt lịch khám</span>
                        <span id={`${id}-book-d`} className={styles.taskDesc}>Chọn khoa, ngày, giờ</span>
                    </span>
                </button>
            )}
            {onAsk && (
                <button
                    type="button"
                    className={styles.taskCard}
                    aria-labelledby={`${id}-ask-t`}
                    aria-describedby={`${id}-ask-d`}
                    onClick={onAsk}
                    disabled={disabled}
                >
                    <span className={`${styles.taskIcon} ${styles.iconAsk}`} aria-hidden="true">
                        <MessageCircleQuestion size={20} />
                    </span>
                    <span className={styles.taskBody}>
                        <span id={`${id}-ask-t`} className={styles.taskTitle}>Nên khám khoa nào</span>
                        <span id={`${id}-ask-d`} className={styles.taskDesc}>Kể triệu chứng của bạn</span>
                    </span>
                </button>
            )}
            <Link
                to="/patient/appointments"
                className={styles.taskCard}
                aria-labelledby={`${id}-appt-t`}
                aria-describedby={`${id}-appt-d`}
            >
                <span className={`${styles.taskIcon} ${styles.iconAppt}`} aria-hidden="true">
                    <ListChecks size={20} />
                </span>
                <span className={styles.taskBody}>
                    <span id={`${id}-appt-t`} className={styles.taskTitle}>Lịch hẹn của tôi</span>
                    <span id={`${id}-appt-d`} className={styles.taskDesc}>Xem, đổi, hủy lịch</span>
                </span>
            </Link>
            <Link
                to="/patient/diagnostic-results"
                className={styles.taskCard}
                aria-labelledby={`${id}-lab-t`}
                aria-describedby={`${id}-lab-d`}
            >
                <span className={`${styles.taskIcon} ${styles.iconLab}`} aria-hidden="true">
                    <FlaskConical size={20} />
                </span>
                <span className={styles.taskBody}>
                    <span id={`${id}-lab-t`} className={styles.taskTitle}>Kết quả xét nghiệm</span>
                    <span id={`${id}-lab-d`} className={styles.taskDesc}>Xét nghiệm, siêu âm</span>
                </span>
            </Link>
            <Link
                to="/patient/prescriptions"
                className={styles.taskCard}
                aria-labelledby={`${id}-rx-t`}
                aria-describedby={`${id}-rx-d`}
            >
                <span className={`${styles.taskIcon} ${styles.iconRx}`} aria-hidden="true">
                    <Pill size={20} />
                </span>
                <span className={styles.taskBody}>
                    <span id={`${id}-rx-t`} className={styles.taskTitle}>Đơn thuốc</span>
                    <span id={`${id}-rx-d`} className={styles.taskDesc}>Thuốc bác sĩ đã kê</span>
                </span>
            </Link>
            <Link
                to="/patient/invoices"
                className={styles.taskCard}
                aria-label="hóa đơn"
                aria-describedby={`${id}-inv-d`}
            >
                <span className={`${styles.taskIcon} ${styles.iconInv}`} aria-hidden="true">
                    <Receipt size={20} />
                </span>
                <span className={styles.taskBody}>
                    <span className={styles.taskTitle}>Hóa đơn</span>
                    <span id={`${id}-inv-d`} className={styles.taskDesc}>Chi phí, thanh toán</span>
                </span>
            </Link>
        </div>
    );
}

interface WorkspaceProps {
    greeting: string;
    subtitle: string;
    closedDayConflict?: boolean;
    safety?: boolean;
    disabled?: boolean;
    fillsPhone?: boolean;
    onBook?: () => void;
    onAsk?: () => void;
    onSelectSpecialty: (specialty: BookingSpecialty) => void;
    children: ReactNode;
}

function Workspace({ greeting, subtitle, closedDayConflict, safety, disabled, fillsPhone, onBook, onAsk, onSelectSpecialty, children }: WorkspaceProps) {
    return (
        <div className={styles.page} data-assistant-page={fillsPhone || undefined}>
            <aside className={styles.side}>
                <div className={styles.sideInner}>
                    <nav className={styles.sideNav} aria-label="Việc thường làm">
                        <div className={styles.hero}>
                            <img
                                src="/images/co-so/quay-tiep-nhan.webp"
                                alt=""
                                aria-hidden="true"
                                className={styles.heroImage}
                            />
                            <div className={styles.heroOverlay} aria-hidden="true" />
                            <div className={styles.heroContent}>
                                <div className={styles.clinicBrand}>
                                    <ShieldPlus size={20} aria-hidden="true" />
                                    <span>Phòng khám ClinicCare</span>
                                </div>
                                {!safety && (
                                    <a href="tel:115" className={styles.heroEmergency}>
                                        <Phone size={16} aria-hidden="true" />
                                        <span>Cấp cứu 115</span>
                                    </a>
                                )}
                            </div>
                        </div>

                        <div className={styles.greetingCard}>
                            {!safety && <AssistantAvatar size={72} />}
                            <div className={styles.greetingText}>
                                <h1 className={styles.greetingTitle}>{greeting}</h1>
                                <p className={closedDayConflict ? styles.greetingConflict : styles.greetingSub}>
                                    <span>{subtitle}</span>
                                    {closedDayConflict && (
                                        <Link to="/patient/appointments" className={styles.greetingConflictLink}>Xem và đổi lịch</Link>
                                    )}
                                </p>
                            </div>
                        </div>

                        <TaskGrid onBook={safety ? undefined : onBook} onAsk={safety ? undefined : onAsk} disabled={disabled} />
                    </nav>

                    {!safety && <SpecialtyPills disabled={disabled} onSelect={onSelectSpecialty} />}

                    <div className={styles.contactCard}>
                        <ClinicContact />
                    </div>
                    <DataUseNote />
                    <p className={styles.disclaimer}>Thông tin tham khảo, không thay thế bác sĩ.</p>
                </div>
            </aside>
            {children}
        </div>
    );
}

function PatientAssistant() {
    const { isChatOpen, closeChat, openBookingForm } = useChatContext();
    const panel = useRef<HTMLElement>(null);
    const input = useRef<HTMLTextAreaElement>(null);
    const { flow, continueInSteps, user, safety } = usePatientChat(closeChat);
    const [nextAppointment, setNextAppointment] = useState<UpcomingAppointmentNotice | null>(null);
    useVisibleHeight(panel, true);
    const busy = flow.loading || flow.submittingBooking;

    useEffect(() => {
        let active = true;
        const today = vietnamDate();
        Promise.allSettled([
            axiosClient.get<unknown, ApiResponse<{ items?: UpcomingAppointmentItem[] } | UpcomingAppointmentItem[]>>('/appointments/my?page=1&pageSize=20'),
            closedDaysApi.getPublicClosedDays({ fromDate: today, toDate: addDaysIso(today, 180) }),
        ]).then(([apptsResult, closedResult]) => {
            if (!active || apptsResult.status !== 'fulfilled') return;
            const res = apptsResult.value;
            if (!res?.success || !res.data) return;
            const items = Array.isArray(res.data) ? res.data : Array.isArray(res.data.items) ? res.data.items : [];
            const closedDates = new Set<string>();
            if (closedResult.status === 'fulfilled' && closedResult.value?.success && Array.isArray(closedResult.value.data)) {
                for (const item of closedResult.value.data) {
                    if (item?.closedDate) closedDates.add(item.closedDate.slice(0, 10));
                }
            }
            setNextAppointment(resolveUpcomingAppointmentNotice(items, closedDates));
        });
        return () => { active = false; };
    }, []);

    // Links that open the chat bubble elsewhere lead to this conversation while the page is open.
    useEffect(() => {
        if (!isChatOpen) return;
        input.current?.focus();
        closeChat();
    }, [closeChat, isChatOpen]);

    const ask = (question: string) => void flow.handleSendMessage(question);
    const book = () => openBookingForm();
    const selectSpecialty = (specialty: BookingSpecialty) =>
        openBookingForm({ specialtyId: specialty.id, specialtyName: specialty.specialtyName });
    const greeting = safety ? getCalmGreeting(user?.fullName) : getVietnamGreeting(user?.fullName);
    const subtitle = nextAppointment?.text ?? FALLBACK_SUBTITLE;
    const closedDayConflict = Boolean(nextAppointment?.isClosedDayConflict);

    const empty = (
        <div className={styles.empty}>
            <div className={styles.emptyHero}>
                {!safety && <AssistantAvatar size={96} />}
                <h2 className={styles.emptyHeading}>Bạn cần giúp gì hôm nay?</h2>
                {!safety && (
                    <button
                        type="button"
                        className={`${chatStyles.actionBtn} ${chatStyles.btnPrimary} ${styles.bookPrimary}`}
                        onClick={book}
                    >
                        Đặt lịch khám
                    </button>
                )}
                <ul className={styles.questions}>
                    {questions.map(question => (
                        <li key={question}>
                            <button type="button" disabled={busy} onClick={() => ask(question)}>
                                {question}
                            </button>
                        </li>
                    ))}
                </ul>
            </div>

            <div className={styles.mobileEmpty}>
                <div className={styles.mobileGreeting}>
                    {!safety && <AssistantAvatar size={48} />}
                    <div className={styles.mobileGreetingText}>
                        <p className={styles.mobileGreetingTitle}>{greeting}</p>
                        <p className={closedDayConflict ? styles.greetingConflict : styles.mobileGreetingSub}>
                            <span>{subtitle}</span>
                            {closedDayConflict && (
                                <Link to="/patient/appointments" className={styles.greetingConflictLink}>Xem và đổi lịch</Link>
                            )}
                        </p>
                    </div>
                </div>
                <nav className={styles.mobileTaskNav} aria-label="Việc thường làm">
                    <TaskGrid onBook={safety ? undefined : book} onAsk={safety ? undefined : () => ask(ASK_SPECIALTY)} disabled={busy} />
                    {!safety && (
                        <a href="tel:115" className={styles.mobileEmergency}>
                            <Phone size={18} aria-hidden="true" />
                            <span>Cấp cứu 115</span>
                        </a>
                    )}
                </nav>
                <DataUseNote />
            </div>
        </div>
    );

    return (
        <Workspace
            greeting={greeting}
            subtitle={subtitle}
            closedDayConflict={closedDayConflict}
            safety={safety}
            disabled={busy}
            fillsPhone
            onBook={book}
            onAsk={() => ask(ASK_SPECIALTY)}
            onSelectSpecialty={selectSpecialty}
        >
            <section ref={panel} className={`${chatStyles.assistantSurface} ${styles.chat}`} aria-labelledby="assistant-page-chat">
                <AssistantChat
                    flow={flow}
                    user={user}
                    open
                    route={ASSISTANT_PATH}
                    titleId="assistant-page-chat"
                    inputRef={input}
                    autoFocus={false}
                    onNavigate={() => {}}
                    onContinueInSteps={continueInSteps}
                    emptyState={empty}
                />
            </section>
        </Workspace>
    );
}

function GuestAssistant() {
    const invite = useRef<HTMLElement>(null);
    const focusInvite = () => invite.current?.querySelector('button')?.focus();
    const greeting = getVietnamGreeting();

    return (
        <Workspace
            greeting={greeting}
            subtitle={FALLBACK_SUBTITLE}
            onBook={focusInvite}
            onAsk={focusInvite}
            onSelectSpecialty={focusInvite}
        >
            <section ref={invite} className={`${chatStyles.assistantSurface} ${styles.chat} ${styles.invite}`} aria-label="Đăng nhập để dùng trợ lý">
                <AssistantInvite />
            </section>
        </Workspace>
    );
}

export function AssistantPage() {
    const { user, isAuthenticated, loading } = useAuth();
    if (loading) return <div className={styles.page} aria-busy="true"><span role="status">Đang tải trợ lý...</span></div>;
    if (isAuthenticated && user && user.role !== 'Patient') return <Navigate to="/forbidden" replace />;
    return user?.role === 'Patient' ? <PatientAssistant /> : <GuestAssistant />;
}
