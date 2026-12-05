import { useRef, useState } from 'react';
import axiosClient from '../../api/axiosClient';
import { useDialog } from '../../contexts/DialogContext';
import type { ApiResponse } from '../../types';
import { getApiErrorMessage } from '../../utils/apiError';

export function useConfirmReceptionAppointment() {
    const {showAlert, showConfirm, showToast} = useDialog();
    const [confirmingId, setConfirmingId] = useState<number | null>(null);
    const pending = useRef(false);

    function confirmAppointment(id: number, onConfirmed: () => void, onStale: () => void) {
        if (pending.current) return;
        showConfirm('Xác nhận lịch hẹn này hợp lệ?', async () => {
            if (pending.current) return;
            pending.current = true;
            setConfirmingId(id);
            try {
                const result = await axiosClient.post<unknown, ApiResponse<unknown>>(`/reception/appointments/${id}/confirm`, {});
                if (!result.success) throw result;
                showToast('Đã xác nhận lịch hẹn.', 'success');
                onConfirmed();
            } catch (error) {
                if (typeof error === 'object' && error != null && 'errorCode' in error && error.errorCode === 'INVALID_APPOINTMENT_STATUS') {
                    showAlert('Lịch hẹn đã thay đổi. Danh sách sẽ được cập nhật.', 'Thông báo', 'warning');
                    onStale();
                } else {
                    showAlert(getApiErrorMessage(error, 'Không thể xác nhận lịch hẹn.'), 'Lỗi', 'error');
                }
            } finally {
                pending.current = false;
                setConfirmingId(null);
            }
        }, 'Xác nhận lịch hẹn', {tone: 'primary'});
    }

    return {confirmAppointment, confirmingId};
}
