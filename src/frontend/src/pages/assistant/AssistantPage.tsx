import { useEffect, useRef, type ReactNode } from 'react';
import { CalendarDays, FileText, FlaskConical, ListChecks, MessageCircleQuestion, Phone } from 'lucide-react';
import { Link, Navigate } from 'react-router-dom';
import { useAuth } from '../../auth/AuthContext';
import { AssistantChat } from '../../components/assistant/AssistantChat';
import { AssistantInvite } from '../../components/assistant/AssistantInvite';
import { ASSISTANT_PATH } from '../../components/assistant/assistantPath';
import { usePatientChat } from '../../components/assistant/usePatientChat';
import { useVisibleHeight } from '../../components/assistant/useVisibleHeight';
import { useChatContext } from '../../contexts/ChatContext';
import chatStyles from '../../components/MedicalChatWidget.module.css';
import { ClinicContact } from './ClinicContact';
import { DataUseNote } from './DataUseNote';
import styles from './AssistantPage.module.css';

const ASK_SPECIALTY = 'Tôi nên khám chuyên khoa nào?';
const questions = [
    'Tôi bị ngứa và nổi mẩn, nên khám khoa nào?',
    'Phí khám từng chuyên khoa là bao nhiêu?',
    'Khám sức khỏe tổng quát cần chuẩn bị gì?',
    'Phòng khám mở cửa lúc nào?'
];

function AssistantTasks({ onBook, onAsk, disabled, safety }: { safety?: boolean; onBook?: () => void; onAsk: () => void; disabled?: boolean }) {
    return <nav className={styles.tasks} aria-label="Việc thường làm">
        {onBook && <button type="button" className={styles.bookTask} onClick={onBook} disabled={disabled}><CalendarDays size={22} aria-hidden="true" /><span>Đặt lịch khám</span></button>}
        <button type="button" onClick={onAsk} disabled={disabled}><MessageCircleQuestion size={22} aria-hidden="true" /><span>Nên khám khoa nào</span></button>
        <Link to="/patient/appointments"><ListChecks size={22} aria-hidden="true" /><span>Lịch hẹn của tôi</span></Link>
        <Link to="/patient/diagnostic-results"><FlaskConical size={22} aria-hidden="true" /><span>Kết quả xét nghiệm</span></Link>
        <div className={styles.pairTask}><FileText size={22} aria-hidden="true" /><span><Link to="/patient/prescriptions">Đơn thuốc</Link> và <Link to="/patient/invoices">hóa đơn</Link></span></div>
        {!safety && <a href="tel:115" className={styles.emergencyTask}><Phone size={22} aria-hidden="true" /><span>Cấp cứu 115</span></a>}
    </nav>;
}

function Workspace({ intro, tasks, fillsPhone, children }: { intro: string; tasks: ReactNode; fillsPhone?: boolean; children: ReactNode }) {
    return <div className={styles.page} data-assistant-page={fillsPhone || undefined}>
        <aside className={styles.side}>
            <div className={styles.intro}><h1>Trợ lý ClinicCare</h1><p>{intro}</p></div>
            {tasks}
            <ClinicContact />
            <DataUseNote />
            <p className={styles.disclaimer}>Thông tin tham khảo, không thay thế bác sĩ.</p>
        </aside>
        {children}
    </div>;
}

function PatientAssistant() {
    const { isChatOpen, closeChat, openBookingForm } = useChatContext();
    const panel = useRef<HTMLElement>(null);
    const input = useRef<HTMLTextAreaElement>(null);
    const { flow, continueInSteps, user, safety } = usePatientChat(closeChat);
    useVisibleHeight(panel, true);
    const busy = flow.loading || flow.submittingBooking;

    // Links that open the chat bubble elsewhere lead to this conversation while the page is open.
    useEffect(() => {
        if (!isChatOpen) return;
        input.current?.focus();
        closeChat();
    }, [closeChat, isChatOpen]);

    const ask = (question: string) => void flow.handleSendMessage(question);
    const book = () => openBookingForm();
    const tasks = <AssistantTasks safety={safety} onBook={safety ? undefined : book} onAsk={() => ask(ASK_SPECIALTY)} disabled={busy} />;
    const empty = <div className={styles.empty}>
        <h2>Bạn cần giúp gì hôm nay?</h2>
        <button type="button" className={`${chatStyles.actionBtn} ${chatStyles.btnPrimary} ${styles.bookPrimary}`} onClick={book}>Đặt lịch khám</button>
        <ul className={styles.questions}>{questions.map(question => <li key={question}><button type="button" disabled={busy} onClick={() => ask(question)}>{question}</button></li>)}</ul>
        <div className={styles.mobileTasks}>{tasks}<DataUseNote /></div>
    </div>;
    return <Workspace intro={`Chào ${user?.fullName ?? 'bạn'}, bạn đặt lịch, hỏi chuyên khoa hoặc tra cứu hồ sơ ngay tại đây.`} tasks={tasks} fillsPhone>
        <section ref={panel} className={`${chatStyles.assistantSurface} ${styles.chat}`} aria-labelledby="assistant-page-chat">
            <AssistantChat flow={flow} user={user} open route={ASSISTANT_PATH} titleId="assistant-page-chat" inputRef={input} autoFocus={false}
                onNavigate={() => {}} onContinueInSteps={continueInSteps} emptyState={empty} />
        </section>
    </Workspace>;
}

function GuestAssistant() {
    const invite = useRef<HTMLElement>(null);
    const focusInvite = () => invite.current?.querySelector('button')?.focus();
    return <Workspace intro="Hỏi nên khám khoa nào, đặt lịch và xem lại hồ sơ khám của bạn."
        tasks={<AssistantTasks onBook={focusInvite} onAsk={focusInvite} />}>
        <section ref={invite} className={`${chatStyles.assistantSurface} ${styles.chat} ${styles.invite}`} aria-label="Đăng nhập để dùng trợ lý"><AssistantInvite /></section>
    </Workspace>;
}

export function AssistantPage() {
    const { user, isAuthenticated, loading } = useAuth();
    if (loading) return <div className={styles.page} aria-busy="true"><span role="status">Đang tải trợ lý...</span></div>;
    if (isAuthenticated && user && user.role !== 'Patient') return <Navigate to="/forbidden" replace />;
    return user?.role === 'Patient' ? <PatientAssistant /> : <GuestAssistant />;
}
