import { Alert, Tag } from 'antd';
import { prescriptionQuantityFeedback, type PrescriptionEditorItem } from './prescriptionQuantity';

export function PrescriptionQuantityFeedback({item}: {item: PrescriptionEditorItem}) {
    const {mismatch, exceedsStock} = prescriptionQuantityFeedback(item);
    return <>
        {mismatch && <Tag color="warning">{mismatch}</Tag>}
        {exceedsStock && <Tag color="error">{exceedsStock}</Tag>}
    </>;
}

export function PrescriptionCompletionSummary({items, hasDanger}: {
    items: PrescriptionEditorItem[];
    hasDanger: (id: number) => boolean;
}) {
    if (items.length === 0) return <p><strong>Đơn thuốc:</strong> Không kê đơn</p>;
    return <>
        <strong>Đơn thuốc:</strong> {items.length} loại thuốc
        <ul>{items.map(item => <li key={item.medicineId}>
            {item.medicineName} · {item.quantity} {item.unit}
            <div><PrescriptionQuantityFeedback item={item} /></div>
            {hasDanger(item.medicineId) && <Tag color="error">Cảnh báo an toàn kê đơn</Tag>}
        </li>)}</ul>
    </>;
}

export function PrescriptionStockNotice() {
    return <Alert type="info" title="Tồn khả dụng đã trừ thuốc hết hạn và thuốc đã giữ chỗ." />;
}
