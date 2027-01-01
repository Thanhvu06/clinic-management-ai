import { useEffect, useRef, useState, type ReactNode } from 'react';
import { createPortal } from 'react-dom';
import { Stethoscope, X } from 'lucide-react';
import { useLocation, useNavigate } from 'react-router-dom';
import { useAuth } from '../auth/AuthContext';
import { ChatProvider, useOptionalChatContext } from '../contexts/ChatContext';
import { getRoleDashboardPath } from '../utils/roleRoutes';
import { AssistantChat } from './assistant/AssistantChat';
import { AssistantInvite } from './assistant/AssistantInvite';
import { AssistantLauncher } from './assistant/AssistantLauncher';
import { ASSISTANT_PATH } from './assistant/assistantPath';
import { usePatientChat } from './assistant/usePatientChat';
import { useVisibleHeight } from './assistant/useVisibleHeight';
import { BookingFormHost } from './booking/BookingFormModal';
import styles from './MedicalChatWidget.module.css';

const FOCUSABLE = 'button:not([disabled]), textarea:not([disabled]), input:not([disabled]), a[href]:not([disabled]), [tabindex]:not([tabindex="-1"])';

const PatientMedicalChatWidget = () => {
    const chat = useOptionalChatContext()!;
    const { isChatOpen: isOpen, openChat, closeChat, bookingForm, openBookingForm } = chat;
    const [expanded, setExpanded] = useState(false);
    const launcherRef = useRef<HTMLButtonElement>(null);
    const windowRef = useRef<HTMLDivElement>(null);
    const inputRef = useRef<HTMLTextAreaElement>(null);
    const { pathname } = useLocation();
    const navigate = useNavigate();
    const { flow, continueInSteps, user } = usePatientChat(closeChat);
    useVisibleHeight(windowRef, isOpen);

    const close = () => {
        closeChat();
        setTimeout(() => launcherRef.current?.focus(), 50);
    };

    const formOpen = Boolean(bookingForm);
    useEffect(() => {
        // The booking form sits above the chat and handles its own Escape and Tab keys.
        if (!isOpen || formOpen) return;
        const onKeyDown = (event: KeyboardEvent) => {
            if (event.key === 'Escape') {
                closeChat();
                setTimeout(() => launcherRef.current?.focus(), 50);
                return;
            }
            const focusable = windowRef.current?.querySelectorAll<HTMLElement>(FOCUSABLE);
            if (event.key !== 'Tab' || !focusable?.length) return;
            const edge = event.shiftKey ? focusable[0] : focusable[focusable.length - 1];
            if (document.activeElement !== edge) return;
            event.preventDefault();
            (event.shiftKey ? focusable[focusable.length - 1] : focusable[0]).focus();
        };
        window.addEventListener('keydown', onKeyDown);
        return () => window.removeEventListener('keydown', onKeyDown);
    }, [isOpen, formOpen, closeChat]);

    return createPortal(<div className={styles.widgetContainer}>
        {!isOpen && !formOpen && <AssistantLauncher launcherRef={launcherRef} label="Mở Trợ lý ClinicCare AI" onOpen={openChat} greeting={{
            onBook: openBookingForm,
            onAskSpecialty: () => { openChat(); void flow.handleSendMessage('Tôi nên khám chuyên khoa nào?'); },
            onContact: () => navigate('/locations')
        }} />}
        {isOpen && <div ref={windowRef} className={`${styles.chatWindow} ${expanded ? styles.expanded : ''} cc-enter`} data-chat-panel role="dialog" aria-modal="true" aria-labelledby="cliniccare-chat-title">
            <AssistantChat flow={flow} user={user} open route={pathname} titleId="cliniccare-chat-title" inputRef={inputRef} expanded={expanded}
                onToggleSize={() => setExpanded(value => !value)} onClose={close} onNavigate={closeChat} onContinueInSteps={continueInSteps} />
        </div>}
    </div>, document.body);
};

const NoticeWindow = ({ label, launcherLabel, closeLabel, greeting, children }: {
    label: string; launcherLabel: string; closeLabel: string; children: ReactNode;
    greeting?: { onBook: () => void; onAskSpecialty: () => void; onContact: () => void };
}) => {
    const { isChatOpen: isOpen, openChat, closeChat } = useOptionalChatContext()!;
    const launcherRef = useRef<HTMLButtonElement>(null);
    return createPortal(<div className={styles.widgetContainer}>
        {!isOpen && <AssistantLauncher launcherRef={launcherRef} label={launcherLabel} onOpen={openChat} greeting={greeting} />}
        {isOpen && <div className={`${styles.chatWindow} cc-enter`} role="dialog" aria-modal="true" aria-label={label}>
            <div className={styles.header}>
                <span className={styles.avatar} aria-hidden="true"><Stethoscope size={20} /></span>
                <div className={styles.headerTitle}><strong>ClinicCare AI</strong><span>Trợ lý đặt lịch và tra cứu</span></div>
                <div className={styles.headerActions}><button type="button" className={styles.iconBtn} onClick={closeChat} aria-label={closeLabel}><X size={20} /></button></div>
            </div>
            {children}
        </div>}
    </div>, document.body);
};

const GuestMedicalChatNoticeWidget = () => {
    const { openChat } = useOptionalChatContext()!;
    const navigate = useNavigate();
    return <NoticeWindow label="Trợ lý ClinicCare AI" launcherLabel="Mở Trợ lý ClinicCare AI" closeLabel="Đóng cửa sổ chat"
        greeting={{ onBook: () => navigate('/patient/book'), onAskSpecialty: openChat, onContact: () => navigate('/locations') }}>
        <AssistantInvite />
    </NoticeWindow>;
};

const StaffMedicalChatNoticeWidget = ({ user }: { user: { fullName?: string; role: string } }) => {
    const { closeChat } = useOptionalChatContext()!;
    const navigate = useNavigate();
    return <NoticeWindow label="Thông tin Trợ lý ClinicCare AI" launcherLabel="Mở thông tin Trợ lý ClinicCare AI" closeLabel="Đóng cửa sổ">
        <div className={styles.noticeCard}>
            <span className={styles.avatar} aria-hidden="true"><Stethoscope size={24} /></span>
            <h3 className={styles.noticeTitle}>Trợ lý AI dành riêng cho Bệnh nhân</h3>
            <p className={styles.noticeText}>Bạn đang đăng nhập bằng tài khoản nhân viên y tế: <strong>{user.fullName || user.role}</strong> (Vai trò: {user.role}).</p>
            <p className={styles.noticeText}>Khu vực tư vấn và đặt lịch khám AI trực tuyến phục vụ người bệnh. Nhân viên y tế vui lòng thao tác trên Không gian làm việc chuyên môn.</p>
            <button type="button" className={styles.noticeBtnPrimary} onClick={() => navigate(getRoleDashboardPath(user.role))}>Về Không gian làm việc ({user.role})</button>
            <button type="button" className={styles.noticeBtnSecondary} onClick={closeChat}>Đóng thông báo</button>
        </div>
    </NoticeWindow>;
};

const STAFF_WORKSPACES = ['/doctor', '/reception', '/admin', '/pharmacy', '/diagnostics'];

const MedicalChatWidgetContent = () => {
    const { user, isAuthenticated } = useAuth();
    const { pathname } = useLocation();
    // "/doctors" is a public page although it starts with the doctor workspace path.
    if (STAFF_WORKSPACES.some(path => pathname === path || pathname.startsWith(`${path}/`))) return null;
    const isPatient = isAuthenticated && user?.role === 'Patient';
    // The assistant page holds the conversation itself; only the booking form is shared with it.
    if (pathname === ASSISTANT_PATH) return isPatient ? <BookingFormHost /> : null;
    if (isPatient) return <><PatientMedicalChatWidget />{pathname !== '/patient/book' && <BookingFormHost />}</>;
    if (isAuthenticated && user) return <StaffMedicalChatNoticeWidget user={user} />;
    return <GuestMedicalChatNoticeWidget />;
};

export const MedicalChatWidget = () => {
    const chatContext = useOptionalChatContext();
    return chatContext ? <MedicalChatWidgetContent /> : <ChatProvider><MedicalChatWidgetContent /></ChatProvider>;
};
