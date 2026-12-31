import { useEffect, useState } from 'react';
import { getAssistantDataUse, type AssistantDataUse } from '../../api/bookingApi';
import styles from './AssistantPage.module.css';

/** Says "inside the clinic" only when the server reports that no external AI provider is enabled. */
export function DataUseNote() {
    const [status, setStatus] = useState<AssistantDataUse | null>(null);
    useEffect(() => {
        let active = true;
        getAssistantDataUse().then(value => { if (active) setStatus(value); }).catch(() => { /* Unknown status keeps the cautious wording below. */ });
        return () => { active = false; };
    }, []);
    const provider = status?.externalProviderName || 'nhà cung cấp AI';
    return <details className={styles.dataUse}>
        <summary>Thông tin của bạn được dùng thế nào</summary>
        <ul>
            {status && !status.externalProviderEnabled && <li>Câu hỏi được xử lý trên máy chủ của phòng khám. Hiện không gửi nội dung cho dịch vụ AI bên ngoài.</li>}
            {status?.externalProviderEnabled && <li>Trợ lý có dùng {provider}, một dịch vụ ngoài phòng khám. Nội dung câu hỏi có thể được gửi tới dịch vụ này để hiểu và phân loại yêu cầu.</li>}
            {!status && <li>Chưa xác định được trợ lý có đang dùng dịch vụ AI bên ngoài hay không. Nội dung câu hỏi có thể được gửi ra ngoài phòng khám.</li>}
            <li>Không nhập số điện thoại, căn cước, địa chỉ hoặc mật khẩu vào ô chat.</li>
            <li>Đoạn chat được giữ trong phiên trình duyệt này và mất khi bạn mở cuộc trò chuyện mới hoặc đóng thẻ này.</li>
            <li>Câu trợ lý chưa trả lời được có thể được lưu ở dạng đã che thông tin cá nhân trong 90 ngày để cải thiện câu trả lời.</li>
        </ul>
    </details>;
}
