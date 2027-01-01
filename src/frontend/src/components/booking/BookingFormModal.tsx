import { useRef } from 'react';
import { Modal } from 'antd';
import { useOptionalChatContext } from '../../contexts/ChatContext';
import { OnlineBookingNotice } from '../../pages/patient/OnlineBookingNotice';
import { BookingForm } from './BookingForm';
import { BookingSuccess } from './BookingSuccess';
import { BookingSummary } from './BookingSummary';
import type { BookingFormRequest } from './bookingRequest';
import { useBookingForm } from './useBookingForm';
import styles from './BookingFormModal.module.css';

function BookingPanel({ request, onClose }: { request: BookingFormRequest; onClose: () => void }) {
    const chat = useOptionalChatContext();
    const form = useBookingForm({ request, onBooked: appointment => chat?.addMessage({
        role: 'model', content: 'Đặt lịch khám thành công.', bookingResult: { ...appointment }
    }) });
    const body = useRef<HTMLDivElement>(null);
    const close = () => { if (!form.submitting) onClose(); };
    return <Modal open centered destroyOnHidden footer={null} width={640} className={styles.modal} rootClassName={styles.root}
        // A quick patient may already have a list open here; taking the focus back would close it.
        afterOpenChange={open => { if (open && !body.current?.contains(document.activeElement)) body.current?.focus({ preventScroll: true }); }} title={form.booked ? null : 'Đặt lịch khám'} onCancel={close} mask={{ closable: false }} closable={{ disabled: form.submitting, 'aria-label': 'Đóng form đặt lịch' }}>
        <div ref={body} tabIndex={-1} className={styles.panel}><OnlineBookingNotice embedded>
            {form.booked ? <div className={styles.body}><BookingSuccess appointment={form.booked} onAnother={form.startAnother} onLeave={onClose} /></div> : <>
                <div className={styles.body}><BookingForm form={form} /></div>
                <BookingSummary form={form} variant="panel" />
            </>}
        </OnlineBookingNotice></div>
    </Modal>;
}

/** Opens for any booking request raised by the assistant page, the chat bubble or the floating button. */
export function BookingFormHost() {
    const chat = useOptionalChatContext();
    if (!chat?.bookingForm) return null;
    return <BookingPanel request={chat.bookingForm} onClose={chat.closeBookingForm} />;
}
