import { useEffect, useMemo, useState } from 'react';
import { useLocation, useNavigate } from 'react-router-dom';
import '../../theme/browserCompat';
import { useAuth } from '../../auth/AuthContext';
import { Breadcrumb } from '../../components/Breadcrumb';
import { BookingForm } from '../../components/booking/BookingForm';
import { BookingSuccess } from '../../components/booking/BookingSuccess';
import { BookingSummary } from '../../components/booking/BookingSummary';
import { bookingRequestFromSearch, type BookingFormRequest } from '../../components/booking/bookingRequest';
import { useBookingForm } from '../../components/booking/useBookingForm';
import { useChatContext } from '../../contexts/ChatContext';
import { BookingExpiryHeader } from './BookingExpiryHeader';
import { OnlineBookingNotice } from './OnlineBookingNotice';
import styles from './BookAppointment.module.css';

const revisitIdFrom = (search: string): number | null => {
    const id = Number(new URLSearchParams(search).get('revisitRequestId'));
    return Number.isSafeInteger(id) && id > 0 ? id : null;
};

export function BookAppointment() {
    const { search } = useLocation();
    const navigate = useNavigate();
    const { user } = useAuth();
    const { pendingSpecialtyId, setPendingSpecialtyId, bookingForm, closeBookingForm, closeChat } = useChatContext();
    const revisitRequestId = revisitIdFrom(search);
    const fromUrl = useMemo(() => bookingRequestFromSearch(search), [search]);
    const [fromAssistant, setFromAssistant] = useState<BookingFormRequest | null>(null);

    // The assistant fills this page's own form instead of opening a second one over it.
    useEffect(() => {
        if (!bookingForm && !pendingSpecialtyId) return;
        setFromAssistant(bookingForm ?? { specialtyId: pendingSpecialtyId ?? undefined });
        if (pendingSpecialtyId) setPendingSpecialtyId(null);
        if (bookingForm) {
            closeBookingForm();
            closeChat();
        }
    }, [bookingForm, closeBookingForm, closeChat, pendingSpecialtyId, setPendingSpecialtyId]);

    const form = useBookingForm({
        request: fromAssistant ?? fromUrl, revisitRequestId,
        onBooked: () => { if (revisitRequestId) navigate('/patient/book', { replace: true }); }
    });

    if (form.booked) return <div className={styles.pageWrapper}><div className={`${styles.formCard} ${styles.successPanel}`}>
        <BookingSuccess appointment={form.booked} onAnother={() => { setFromAssistant(null); form.startAnother(); if (search) navigate('/patient/book', { replace: true }); }} />
    </div></div>;

    return <OnlineBookingNotice key={user?.userId ?? user?.id}>
        <div className={styles.pageWrapper}>
            <div className={styles.crumbs}><Breadcrumb items={[{ label: 'Trang chủ', path: '/' }, { label: 'Đặt lịch khám' }]} /></div>
            <BookingExpiryHeader revisitRequestId={revisitRequestId} />
            <div className={styles.bookingLayout}>
                <div className={styles.formCard}><BookingForm form={form} /></div>
                <BookingSummary form={form} variant="page" />
            </div>
        </div>
    </OnlineBookingNotice>;
}
