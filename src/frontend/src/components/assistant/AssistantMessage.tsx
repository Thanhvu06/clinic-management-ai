import { isPatientSafetyReply } from '../copilot/patientChatResponseTurn';
import type { Ref } from 'react';
import { Button } from 'antd';
import { Activity, ArrowRight, Calendar, CheckCircle2, Clock, CreditCard, FileText, Stethoscope } from 'lucide-react';
import { Link } from 'react-router-dom';
import { aiToolErrorMessage, isAiToolArgumentError } from '../../api/aiErrorMessages';
import type { AiAction, ChatMessage } from '../../types/ai';
import { BookingActionChoices } from '../BookingActionChoices';
import { BookingSuccessCard } from '../BookingSuccessCard';
import { BookingSummaryCard } from '../BookingSummaryCard';
import { MedicalChatWidgetSources } from '../MedicalChatWidgetSources';
import SafeMarkdown from '../SafeMarkdown';
import { copilotCardEmptyMessage, renderCopilotCardData } from '../copilot/copilotDataRenderers';
import { patientActionPreviewLabel } from '../copilot/patientActionConfirmation';
import { isAdditionalCopy } from '../copilot/patientPresentation';
import { AssistantAvatar } from './AssistantAvatar';
import type { ChatFlow } from './chatFlow';
import { EmergencyCall, EmergencyCard } from './EmergencyCard';
import { GroundedToolData, hasGroundedRows } from './GroundedToolData';
import { pageForCard, presentableReason, presentableReply, type PageLink } from './replyText';
import { SpecialtyQuickSlots } from './SpecialtyQuickSlots';
import styles from '../MedicalChatWidget.module.css';

export const NOT_UNDERSTOOD_MESSAGE = 'ClinicCare chưa hiểu câu này. Bạn thử diễn đạt lại hoặc chọn một gợi ý bên dưới.';
const EMERGENCY_NOTICE = 'Dấu hiệu bạn mô tả có thể là tình huống khẩn cấp. Hãy gọi 115 hoặc đến cơ sở y tế gần nhất ngay lập tức.';

export const isNotUnderstood = (message?: ChatMessage): boolean => Boolean(message?.toolResults?.length &&
    message.toolResults.every(result => result.status === 'failed' && isAiToolArgumentError(result.error?.code)));

const actionIcons: Partial<Record<AiAction['type'], typeof Clock>> = {
    ConfirmBooking: CheckCircle2, SelectSlot: Clock, SelectDoctor: Stethoscope, ViewMyAppointments: Calendar,
    ViewDiagnosticResults: Activity, ViewPrescriptions: FileText, ViewBills: CreditCard
};

interface Props {
    message: ChatMessage;
    latest: boolean;
    safety: boolean;
    arrived: boolean;
    grouped?: boolean;
    review?: boolean;
    reviewing?: boolean;
    flow: ChatFlow;
    executingActionId: string | null;
    runToolAction: (actionId: string, run: () => Promise<void>) => void;
    onAction: (action: AiAction) => void;
    isStale: (action: AiAction) => boolean;
    onNavigate: () => void;
    retry?: React.ReactNode;
    emergencyRef?: Ref<HTMLDivElement>;
}

export function AssistantMessage({ message: msg, latest, safety, arrived, grouped = false, review = false, reviewing = false, flow, executingActionId, runToolAction, onAction, isStale, onNavigate, retry, emergencyRef }: Props) {
    const { loading, submittingBooking, handleSendMessage, formatVietnameseDate } = flow;
    const busy = loading || submittingBooking || executingActionId !== null;
    const notUnderstood = isNotUnderstood(msg);
    const emergency = msg.urgency === 'EMERGENCY';
    const support = !emergency && isPatientSafetyReply(msg);
    const actions = support ? msg.actions?.filter(action => action.type === 'StartBooking') : msg.actions;
    const hideBooking = safety || isPatientSafetyReply(msg) || (msg.isError && !notUnderstood);
    const pendingTool = msg.toolResults?.some(result => result.status === 'pending_confirmation');
    // One data card per reply: the typed card wins over the plain list of the same turn.
    const card = msg.copilotCards?.find(item => copilotCardEmptyMessage(item) === null) ?? msg.copilotCards?.[0];
    const cardIsEmpty = card ? copilotCardEmptyMessage(card) : null;
    const listed = card && cardIsEmpty === null ? undefined : msg.toolResults?.find(result => !patientActionPreviewLabel(result) && hasGroundedRows(result));
    const page: PageLink | undefined = emergency || cardIsEmpty !== null && !listed ? undefined : pageForCard(listed?.resultType ?? card?.type, msg);
    const safetyNotice = msg.safetyNotice || EMERGENCY_NOTICE;
    const isSafetyMsg = emergency || support || isPatientSafetyReply(msg);
    const showAvatarSlot = msg.role === 'model' && !isSafetyMsg;

    return <div className={`${styles.messageRow} ${msg.role === 'user' ? styles.rowUser : styles.rowModel} ${arrived ? 'cc-enter' : ''}`}
        data-review={reviewing && msg.bookingDraft?.isComplete || undefined}>
        {showAvatarSlot && (
            <span className={styles.msgAvatar} aria-hidden="true">
                {!grouped && <AssistantAvatar size={32} />}
            </span>
        )}
        <div data-chat-bubble className={`${styles.bubble} ${msg.role === 'user' ? styles.bubbleUser : isSafetyMsg ? styles.bubbleSafety : styles.bubbleModel}`}>
            {notUnderstood ? <p>{NOT_UNDERSTOOD_MESSAGE}</p> : !msg.bookingResult && <SafeMarkdown content={review ? '' : msg.role === 'model' ? presentableReply(msg) : msg.content} />}
            {msg.role === 'model' && <MedicalChatWidgetSources message={msg} />}
            {emergency && (!safety || latest) && <div className={styles.cardContainer}><EmergencyCard cardRef={emergencyRef}>{isAdditionalCopy(safetyNotice, msg.content) && safetyNotice}</EmergencyCard></div>}

            {support && (!safety || latest) && <div className={styles.actionChoices}><EmergencyCall /></div>}
            {listed && <GroundedToolData result={listed} />}
            {!notUnderstood && msg.toolResults?.map((result, index) => result.status === 'completed' || patientActionPreviewLabel(result) && result.status !== 'pending_confirmation' ? null
                : result.status === 'failed' ? <p key={index} className={styles.toolError}>{aiToolErrorMessage(result.error?.code, result.error?.message)}</p>
                    : result.displayText && isAdditionalCopy(result.displayText, msg.content) ? <p key={index}>{result.displayText}</p> : null)}
            {card && (cardIsEmpty !== null
                ? isAdditionalCopy(cardIsEmpty, msg.content) && <p className={styles.secondaryText}>{cardIsEmpty}</p>
                : <div className={styles.dataCard} data-condensed={Boolean(page) || undefined} aria-label="Dữ liệu từ hệ thống ClinicCare">
                    <h4 className={styles.cardTitle}>{card.title}</h4>
                    {isAdditionalCopy(card.description, msg.content) && <p className={styles.secondaryText}>{card.description}</p>}
                    {renderCopilotCardData(card)}
                </div>)}
            {!hideBooking && page && <Link className={styles.pageLink} to={page.to} onClick={onNavigate}>{page.label}<ArrowRight size={16} aria-hidden="true" /></Link>}

            {msg.suggestions && msg.suggestions.length > 0 && !hideBooking && <div className={styles.cardContainer}>
                {msg.suggestions.length === 1 ? (
                    <SpecialtyQuickSlots
                        suggestion={msg.suggestions[0]}
                        enabled={!emergency && !safety && !isSafetyMsg}
                        disabled={loading || submittingBooking}
                        onInspectSpecialty={() => void handleSendMessage(`Tìm lịch khám khoa ${msg.suggestions![0].specialtyName}`, { specialtyId: msg.suggestions![0].specialtyId })}
                    />
                ) : (
                    msg.suggestions.map(item => <button type="button" key={item.specialtyId} className={styles.specialtyChoice}
                        aria-label={`Xem lịch khám khoa ${item.specialtyName}`} disabled={loading || submittingBooking}
                        onClick={() => void handleSendMessage(`Tìm lịch khám khoa ${item.specialtyName}`, { specialtyId: item.specialtyId })}>
                        <span><strong>{item.specialtyName}</strong><small>{presentableReason(item.reason)}</small></span><ArrowRight size={18} aria-hidden="true" />
                    </button>)
                )}
                <p className={styles.secondaryText}>Chạm vào một khoa để xem lịch khám.</p>
            </div>}
            {!safety && msg.bookingResult && <BookingSuccessCard result={msg.bookingResult} onAction={onAction} busy={submittingBooking} />}
            {!pendingTool && msg.bookingDraft?.isComplete && !hideBooking && <BookingSummaryCard draft={msg.bookingDraft} formatVietnameseDate={formatVietnameseDate} />}

            {msg.toolResults?.map((result, index) => {
                const label = patientActionPreviewLabel(result);
                if (!label) return null;
                const pending = result.status === 'pending_confirmation' && label === 'Đang chờ xác nhận';
                const token = typeof result.data?.concurrencyToken === 'string' ? result.data.concurrencyToken : '';
                const running = executingActionId === result.actionId;
                return <div key={index} className={styles.dataCard} role="status" aria-label="Trạng thái thao tác AI">
                    <h4 className={styles.cardTitle}>{label}</h4>
                    {!pending && result.displayText && <p>{result.displayText}</p>}
                    {pending && <p className={styles.secondaryText}>Thao tác ghi chưa được thực hiện. Hãy kiểm tra thông tin và xác nhận trong luồng lịch hẹn.</p>}
                    {!hideBooking && pending && result.actionId && <div className={styles.actionChoices}>
                        <button type="button" className={`${styles.actionBtn} ${styles.btnPrimary}`} disabled={running || !token}
                            onClick={() => runToolAction(result.actionId!, () => flow.confirmToolAction(result.actionId!, token))}>
                            {running ? 'Đang xác nhận...' : token ? 'Xác nhận thực hiện' : 'Thiếu mã xác nhận'}
                        </button>
                        <button type="button" className={`${styles.actionBtn} ${styles.btnSecondary}`} disabled={running}
                            onClick={() => runToolAction(result.actionId!, () => flow.cancelToolAction(result.actionId!))}>{running ? 'Đang hủy...' : 'Hủy thao tác'}</button>
                    </div>}
                </div>;
            })}

            {!msg.bookingResult && !pendingTool && actions && actions.length > 0 && (!hideBooking || (support && latest)) && <BookingActionChoices actions={actions} latest={latest} isStale={isStale} renderAction={action => {
                const Icon = actionIcons[action.type];
                const stale = isStale(action);
                const tone = action.style === 'danger' ? styles.btnDanger : action.style === 'primary' ? styles.btnPrimary : styles.btnSecondary;
                return <button key={action.id} type="button" className={`${styles.actionBtn} ${tone}`} disabled={submittingBooking || executingActionId !== null}
                    data-stale={stale ? 'true' : undefined} aria-disabled={stale ? 'true' : undefined} title={stale ? 'Lựa chọn đã cũ' : undefined} onClick={() => onAction(action)}>
                    {Icon && <Icon size={16} aria-hidden="true" />}
                    {executingActionId === action.id || submittingBooking && action.type === 'ConfirmBooking' ? 'Đang xử lý...' : action.label}
                </button>;
            }}>
                {msg.dialogueOutcome === 'OutsideClinicPricing' && <Button disabled={busy} onClick={() => void handleSendMessage(
                    'Cho mình xem bảng giá phí khám theo từng chuyên khoa.', { intent: 'PricingInquiry' })}>{loading ? 'Đang tra phí khám…' : 'Hỏi phí khám'}</Button>}
            </BookingActionChoices>}
            {retry}
        </div>
    </div>;
}
