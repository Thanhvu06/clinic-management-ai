import { AppointmentStatusBadge } from '../../components/common/AppointmentStatusBadge';
import { formatDateOnly } from '../../utils/formatters';

export function BookingPendingConfirmation({date, time, status}: {date: string; time: string; status: string}) {
    return <div>
        <AppointmentStatusBadge status={status} label={status === 'Pending' ? 'Chờ lễ tân xác nhận' : undefined} />
        {status === 'Pending' && <>
            <p>Lịch sẽ tự hủy lúc {time} {formatDateOnly(date).slice(0, 5)} nếu chưa được xác nhận.</p>
            <p>Bạn sẽ nhận được thông báo khi lễ tân xác nhận lịch.</p>
        </>}
    </div>;
}

export function reviewFee(fee?: number) {
    return fee == null ? 'Chưa cập nhật' : new Intl.NumberFormat('vi-VN', {style: 'currency', currency: 'VND'}).format(fee);
}

export function reviewFacility(name?: string, address?: string) {
    if (!name) return 'Chưa xác định';
    return address ? `${name} · ${address}` : name;
}
