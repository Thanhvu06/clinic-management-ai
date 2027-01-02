import { useEffect, useLayoutEffect, useRef, useState, type KeyboardEvent, type ReactNode, type RefObject } from 'react';
import { createPortal } from 'react-dom';
import { ArrowDown, Maximize2, MessageSquarePlus, Minimize2, Send, Stethoscope, X } from 'lucide-react';
import { DEFAULT_AI_MESSAGE, useOptionalChatContext } from '../../contexts/ChatContext';
import type { AiAction, ChatMessage } from '../../types/ai';
import { BookingWizard } from '../BookingWizard';
import { QUICK_PROMPTS } from '../MedicalChatWidgetQuickPrompts';
import { patientSuggestions } from '../copilot/patientPresentation';
import { ProviderStatus } from '../copilot/ProviderStatus';
import { SuggestionChips } from '../copilot/SuggestionChips';
import { useSuggestionMenu } from '../copilot/useSuggestionMenu';
import { AssistantAvatar } from './AssistantAvatar';
import { AssistantMessage, isNotUnderstood, NOT_UNDERSTOOD_MESSAGE } from './AssistantMessage';
import type { ChatFlow } from './chatFlow';
import { BOOKING_FORM_ACTION, isBookingFormMessage, isSafetyReply } from './usePatientChat';
import styles from '../MedicalChatWidget.module.css';

const REPLY_SUGGESTIONS = 3;
const NEAR_BOTTOM = 80;
const SMOOTH_SCROLL_MS = 450;

const scrollBehavior = (): ScrollBehavior =>
    window.matchMedia?.('(prefers-reduced-motion: no-preference)').matches ? 'smooth' : 'instant';

const isStaleAction = (action: AiAction, draft: ChatFlow['activeDraft']): boolean => {
    if (!['SelectDoctor', 'SelectSlot', 'ConfirmBooking', 'ReviewBooking', 'ChangePreferredDate'].includes(action.type)) return false;
    const payload = action.payload as Record<string, unknown>;
    const version = action.draftVersion ?? payload.draftVersion;
    return (['ConfirmBooking', 'ReviewBooking'].includes(action.type) && !draft) ||
        (action.type === 'ConfirmBooking' && Boolean(payload.confirmationId) && Boolean(draft?.confirmationId) && payload.confirmationId !== draft?.confirmationId) ||
        (typeof version === 'number' && typeof draft?.version === 'number' && version < draft.version) ||
        (version === undefined && (draft?.version ?? 1) > 1);
};

interface Props {
    flow: ChatFlow;
    user: { fullName?: string; role?: string; userId?: string; id?: string | number } | null;
    open: boolean;
    route: string;
    titleId: string;
    inputRef: RefObject<HTMLTextAreaElement | null>;
    autoFocus?: boolean;
    expanded?: boolean;
    onToggleSize?: () => void;
    onClose?: () => void;
    onNavigate: () => void;
    onContinueInSteps: () => void;
    /** Replaces the default welcome while the conversation is empty. */
    emptyState?: ReactNode;
}

export function AssistantChat({ flow, user, open, route, titleId, inputRef, autoFocus = true, expanded, onToggleSize, onClose, onNavigate, onContinueInSteps, emptyState }: Props) {
    const chat = useOptionalChatContext();
    const { input, setInput, loading, submittingBooking, errorMsg, canRetry, retryAfterSeconds, cooldownSeconds, messages, activeDraft, wizard: currentWizard,
        handleSendMessage, handleSuggestion, handleActionClick, handleWizardStep } = flow;
    const [executingActionId, setExecutingActionId] = useState<string | null>(null);
    const [hasNewMessages, setHasNewMessages] = useState(false);
    const area = useRef<HTMLDivElement>(null);
    const end = useRef<HTMLDivElement>(null);
    const emergency = useRef<HTMLDivElement>(null);
    const nearBottom = useRef(true);
    const autoScrollUntil = useRef(0);
    const previousMessages = useRef<ChatMessage[]>([]);
    const latestIndex = messages.findLastIndex(message => message.role === 'model');
    const latest = messages[latestIndex];
    const safety = isSafetyReply(latest);
    const hidePrompts = safety || (errorMsg && !/quá nhiều|giới hạn lưu lượng/i.test(errorMsg)) || (latest?.isError && !isNotUnderstood(latest));
    const wizard = safety ? null : currentWizard;
    const previousWizard = useRef<typeof wizard>(null);
    const [firstNew, setFirstNew] = useState(messages.length);

    const menu = useSuggestionMenu({
        enabled: open, role: user?.role,
        identityKey: user?.userId ?? (user?.id !== undefined ? String(user.id) : 'anonymous'), currentRoute: route
    });
    const empty = messages.length <= 1;
    const pristine = messages.length === 0 || messages.length === 1 && messages[0].content === DEFAULT_AI_MESSAGE.content;
    const offered = patientSuggestions(latest, menu, empty);
    const booking = menu?.find(item => item.code === 'patient.start_booking');
    const suggestions = empty ? offered : offered && [
        ...(booking && offered.length && (errorMsg || !latest?.actions?.some(action => action.type === 'StartBooking')) ? [booking] : []),
        ...offered.filter(item => item.code !== 'patient.start_booking')
    ].slice(0, REPLY_SUGGESTIONS);
    const busy = loading || submittingBooking || executingActionId !== null;
    const showsOwnWelcome = Boolean(emptyState) && pristine && !wizard;

    const scrollToLatest = (behavior: ScrollBehavior = 'instant') => {
        if (behavior === 'smooth') autoScrollUntil.current = Date.now() + SMOOTH_SCROLL_MS;
        end.current?.scrollIntoView({ behavior, block: 'end' });
        nearBottom.current = true;
        setHasNewMessages(false);
    };
    const onScroll = () => {
        const element = area.current;
        if (!element || Date.now() < autoScrollUntil.current) return;
        nearBottom.current = element.scrollHeight - element.scrollTop - element.clientHeight <= NEAR_BOTTOM;
        if (nearBottom.current) setHasNewMessages(false);
    };

    useEffect(() => {
        if (!open) return;
        setFirstNew(previousMessages.current.length);
        if (!pristine) scrollToLatest();
        if (autoFocus) inputRef.current?.focus({ preventScroll: true });
        // Runs when the panel opens, not on every message.
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [open]);

    useEffect(() => {
        const before = previousMessages.current;
        const wizardBefore = previousWizard.current;
        const wizardChanged = wizard !== wizardBefore;
        previousMessages.current = messages;
        previousWizard.current = wizard;
        if (!open || (messages === before && !wizardChanged)) return;
        if (messages.length > before.length && messages.at(-1)?.urgency === 'EMERGENCY') {
            emergency.current?.scrollIntoView({ behavior: 'instant', block: 'nearest' });
            setHasNewMessages(false);
            return;
        }
        if (wizard && wizard.step !== wizardBefore?.step) {
            const element = area.current;
            if (element) nearBottom.current = element.scrollHeight - element.scrollTop - element.clientHeight <= NEAR_BOTTOM;
            setHasNewMessages(false);
            return;
        }
        const own = messages.slice(before.length).some(message => message.role === 'user');
        if (nearBottom.current || (own && !wizard)) scrollToLatest(scrollBehavior());
        else if (!own && (messages.length > before.length || (wizardChanged && wizard))) setHasNewMessages(true);
        if (own && !wizard) inputRef.current?.focus({ preventScroll: true });
    }, [messages, open, wizard, inputRef]);

    useLayoutEffect(() => {
        const el = inputRef.current;
        if (!el) return;
        const syncOverflow = () => {
            const maxHeight = parseFloat(getComputedStyle(el).maxHeight) || 120;
            if (el.scrollHeight > maxHeight + 1) el.dataset.scrollable = 'true';
            else delete el.dataset.scrollable;
        };
        syncOverflow();
        if (typeof ResizeObserver === 'undefined') return;
        const observer = new ResizeObserver(syncOverflow);
        observer.observe(el);
        return () => observer.disconnect();
    }, [input, open, inputRef]);

    const send = () => { if (!loading && !submittingBooking && !cooldownSeconds) void handleSendMessage(input); };
    const onKeyDown = (event: KeyboardEvent<HTMLTextAreaElement>) => {
        if (event.nativeEvent.isComposing || event.key !== 'Enter' || event.shiftKey) return;
        event.preventDefault();
        event.stopPropagation();
        send();
    };
    const onAction = async (action: AiAction) => {
        if (executingActionId || submittingBooking) return;
        if (action.id === BOOKING_FORM_ACTION && activeDraft?.specialtyId && chat) { chat.openBookingForm(); return; }
        setExecutingActionId(action.id);
        try { await handleActionClick(action); } finally { setExecutingActionId(null); }
    };
    const runToolAction = (actionId: string, run: () => Promise<void>) => {
        setExecutingActionId(actionId);
        void run().finally(() => setExecutingActionId(null));
    };
    const retryButton = () => canRetry && !isNotUnderstood(latest) && <button type="button" className={styles.textLink}
        disabled={loading || submittingBooking || retryAfterSeconds > 0} onClick={() => void flow.retryLastRequest()}>
        {retryAfterSeconds > 0 ? `Thử lại sau ${retryAfterSeconds} giây` : 'Thử lại'}</button>;

    const reviewIndex = wizard?.step === 'review' ? messages.findLastIndex(message => message.bookingDraft?.isComplete) : -1;
    const history = messages.map((message, index) => ({ message, index }))
        .filter(({ message, index }) => index !== reviewIndex && !(index === 0 && message.content === DEFAULT_AI_MESSAGE.content));
    const render = (message: ChatMessage, index: number, grouped = false) => <AssistantMessage key={index} message={message} latest={index === latestIndex}
        safety={safety} arrived={index >= firstNew} grouped={grouped} review={index === reviewIndex} reviewing={wizard?.step === 'review' && index === latestIndex}
        flow={flow} executingActionId={executingActionId} runToolAction={runToolAction} onAction={action => void onAction(action)}
        isStale={action => isStaleAction(action, activeDraft)} onNavigate={onNavigate}
        emergencyRef={index === latestIndex ? emergency : undefined}
        retry={message.isError && index === latestIndex ? retryButton() : undefined} />;
    const announcement = (isNotUnderstood(latest) ? NOT_UNDERSTOOD_MESSAGE : errorMsg || latest?.content || '')
        .replace(/\[([^\]]+)\]\([^)]*\)/g, '$1').replace(/[*_#`>]/g, '').slice(0, 200);
    const name = user?.fullName ? `, ${user.fullName}` : '';
    const beforeReview = history.filter(({ index }) => reviewIndex < 0 || index < reviewIndex);
    const afterReview = history.filter(({ index }) => index > reviewIndex);
    const isGrouped = (list: typeof history, pos: number) =>
        pos > 0 && list[pos].message.role === 'model' && list[pos - 1].message.role === 'model' &&
        !isSafetyReply(list[pos - 1].message) && list[pos - 1].message.urgency !== 'EMERGENCY';

    return <>
        <div className={styles.header}>
            {safety
                ? <span className={styles.avatar} aria-hidden="true"><Stethoscope size={20} /></span>
                : <AssistantAvatar size={32} />}
            <div className={styles.headerTitle}><strong id={titleId}>ClinicCare AI</strong><span>Trợ lý đặt lịch và tra cứu</span></div>
            <div className={styles.headerActions}>
                <button type="button" className={styles.iconBtn} onClick={flow.clearChat} title="Cuộc trò chuyện mới" aria-label="Làm mới cuộc trò chuyện"><MessageSquarePlus size={20} /></button>
                {onToggleSize && <button type="button" className={`${styles.iconBtn} ${styles.sizeBtn}`} onClick={onToggleSize} title={expanded ? 'Thu nhỏ' : 'Phóng to'} aria-label={expanded ? 'Thu nhỏ' : 'Phóng to'}>{expanded ? <Minimize2 size={18} /> : <Maximize2 size={18} />}</button>}
                {onClose && <button type="button" className={styles.iconBtn} onClick={onClose} title="Đóng" aria-label="Đóng"><X size={20} /></button>}
            </div>
        </div>
        {/* Internal mode stays readable for support and browser checks, never shown to patients. */}
        <div hidden><ProviderStatus state={wizard ? 'NotCalled' : latest?.providerState} error={errorMsg || (latest?.assistantStatus === 'Offline' ? latest.content : undefined)} detail={latest?.executionMode} /></div>

        <div ref={area} className={styles.messageArea} data-chat-messages onScroll={onScroll}>
            {showsOwnWelcome ? emptyState : !wizard && <div className={pristine ? styles.welcomeContainer : styles.welcomeLine} data-chat-disclaimer={!pristine || undefined}>
                {pristine ? <><p>Xin chào{name}! Mình có thể giúp bạn đặt lịch khám và tra cứu hồ sơ.</p>
                    <span>Thông tin chỉ mang tính tham khảo, không thay thế chẩn đoán y khoa.</span></> : <p>Thông tin chỉ mang tính tham khảo, không thay thế chẩn đoán y khoa.</p>}
                {!hidePrompts && empty && !suggestions?.length && <div className={styles.quickPrompts}>{QUICK_PROMPTS.map(prompt => <button key={prompt.label} type="button" className={styles.quickPromptChip} disabled={busy}
                    onClick={() => void (prompt.action ? handleActionClick(prompt.action) : handleSendMessage(prompt.label, { intent: prompt.intent }))}>{prompt.label}</button>)}</div>}
            </div>}
            {beforeReview.map(({ message, index }, pos) => render(message, index, isGrouped(beforeReview, pos)))}
            {!hidePrompts && !wizard && !loading && isBookingFormMessage(messages.at(-1)) && <button type="button" className={styles.textLink} onClick={onContinueInSteps}>Trả lời từng bước trong chat</button>}
            <BookingWizard state={wizard} busy={loading || submittingBooking} onStep={handleWizardStep} reviewContent={reviewIndex >= 0
                ? <>{render(messages[reviewIndex], reviewIndex)}{afterReview.map(({ message, index }, pos) => render(message, index, isGrouped(afterReview, pos)))}</> : undefined} />
            {loading && <div className={`${styles.messageRow} ${styles.rowModel}`}>
                {!safety && <span className={styles.msgAvatar}><AssistantAvatar size={32} /></span>}
                <div role="status" aria-label="Trợ lý đang trả lời" className={styles.typing}>
                    <span>Trợ lý đang trả lời…</span><i /><i /><i />
                </div>
            </div>}
            <div ref={end} />
        </div>

        <div className={styles.composer} data-chat-composer>
            {hasNewMessages && <button type="button" className={styles.newMessages} onClick={() => scrollToLatest(scrollBehavior())}>Có tin nhắn mới<ArrowDown size={16} aria-hidden="true" /></button>}
            {!hidePrompts && !showsOwnWelcome && <SuggestionChips variant={empty && !wizard ? 'grid' : 'compact'} suggestions={suggestions} disabled={busy}
                onSelect={suggestion => { if (!busy) void handleSuggestion(suggestion); }} ariaLabel={empty ? 'Tra cứu nhanh dữ liệu của bạn' : 'Gợi ý tiếp theo'} />}
            <div className={styles.inputArea}>
                <textarea ref={inputRef} className={styles.textarea} placeholder="Mô tả triệu chứng hoặc đặt câu hỏi..." value={input} onChange={event => setInput(event.target.value)}
                    onKeyDown={onKeyDown} rows={1} maxLength={500} aria-label="Nội dung tin nhắn gửi tới ClinicCare AI" />
                <button type="button" className={styles.sendBtn} onClick={() => void handleSendMessage(input)} disabled={!input.trim() || loading || submittingBooking || cooldownSeconds > 0} aria-label="Gửi tin nhắn"><Send size={20} /></button>
            </div>
            {cooldownSeconds > 0
                ? <div className={styles.errorText} role="status">Bạn đã gửi quá nhiều yêu cầu. Bạn có thể gửi lại sau {cooldownSeconds} giây; nội dung đã nhập vẫn được giữ.</div>
                : errorMsg && <div className={styles.errorText}><span>{errorMsg}</span>{retryButton()}</div>}
        </div>
        {open && createPortal(<div className={styles.visuallyHidden} aria-live="polite" aria-atomic="true" data-chat-announcement>{announcement}</div>, document.body)}
    </>;
}
