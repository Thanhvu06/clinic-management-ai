import React from 'react';
import { X, Printer, CheckCircle, Clock, AlertCircle } from 'lucide-react';
import type { InvoiceDetailDto } from '../../types';
import { InvoiceStatus } from '../../types';
import styles from './InvoiceReceiptModal.module.css';
import { useScopedPrint } from '../../hooks/useScopedPrint';

interface InvoiceReceiptModalProps {
    isOpen: boolean;
    onClose: () => void;
    invoice: InvoiceDetailDto | null;
    loading?: boolean;
}

export const InvoiceReceiptModal: React.FC<InvoiceReceiptModalProps> = ({
    isOpen,
    onClose,
    invoice,
    loading = false,
}) => {
    const handlePrint = useScopedPrint('cc-receipt-printing', isOpen);
    if (!isOpen) return null;

    const formatCurrency = (amount: number) => {
        return new Intl.NumberFormat('vi-VN', { style: 'currency', currency: 'VND' }).format(amount);
    };

    const formatDateTime = (dateStr?: string | null) => {
        if (!dateStr) return '---';
        try {
            return new Intl.DateTimeFormat('vi-VN', {
                year: 'numeric',
                month: '2-digit',
                day: '2-digit',
                hour: '2-digit',
                minute: '2-digit',
            }).format(new Date(dateStr));
        } catch {
            return dateStr;
        }
    };

    const getStatusTag = (status: InvoiceStatus) => {
        switch (status) {
            case InvoiceStatus.Paid:
                return (
                    <span className="badge badge-success">
                        <CheckCircle size={13} /> Đã thanh toán
                    </span>
                );
            case InvoiceStatus.Unpaid:
                return (
                    <span className="badge badge-warning">
                        <Clock size={13} /> Chờ thanh toán
                    </span>
                );
            case InvoiceStatus.Cancelled:
                return (
                    <span className="badge badge-danger">
                        <AlertCircle size={13} /> Đã hủy
                    </span>
                );
            default:
                return null;
        }
    };

    const latestPayment = invoice?.payments && invoice.payments.length > 0
        ? invoice.payments[invoice.payments.length - 1]
        : null;

    return (
        <div className={styles.overlay} onClick={onClose}>
            <div className={styles.modal} onClick={(e) => e.stopPropagation()}>
                <div className={styles.header}>
                    <h3 className={styles.headerTitle}>
                        Chi tiết hóa đơn & Phiếu thu
                    </h3>
                    <button type="button" className={styles.closeBtn} onClick={onClose} aria-label="Đóng">
                        <X size={20} />
                    </button>
                </div>

                <div className={styles.body}>
                    {loading || !invoice ? (
                        <div className={styles.tone1}>
                            Đang tải chi tiết hóa đơn...
                        </div>
                    ) : (
                        <div className={styles.receiptContainer} id="printable-invoice-receipt">
                            {/* Clinic Header */}
                            <div className={styles.clinicHeader}>
                                <div className={styles.clinicName}>
                                    HỆ THỐNG PHÒNG KHÁM ĐA KHOA CLINICCARE AI
                                </div>
                            </div>

                            {/* Receipt Title */}
                            <div className={styles.receiptTitle}>
                                <h3>HÓA ĐƠN THU TIỀN DỊCH VỤ</h3>
                                <div className={styles.meta}>
                                    Mã số: <strong>{invoice.invoiceCode}</strong> | Ngày lập: {formatDateTime(invoice.createdAtUtc)}
                                </div>
                            </div>

                            {/* Info Grid */}
                            <div className={styles.infoGrid}>
                                <div className={styles.infoRow}>
                                    <span className={styles.infoLabel}>Bệnh nhân:</span>
                                    <span className={styles.infoValue}>{invoice.patientName}</span>
                                </div>
                                <div className={styles.infoRow}>
                                    <span className={styles.infoLabel}>Số điện thoại:</span>
                                    <span className={styles.infoValue}>{invoice.patientPhone}</span>
                                </div>
                                <div className={styles.infoRow}>
                                    <span className={styles.infoLabel}>Nguồn phát sinh:</span>
                                    <span className={styles.infoValue}>
                                        {invoice.sourceTypeName} ({invoice.visitCode || invoice.appointmentCode || invoice.registrationCode || (invoice.patientVisitId ? `#${invoice.patientVisitId}` : 'N/A')})
                                    </span>
                                </div>
                                <div className={styles.infoRow}>
                                    <span className={styles.infoLabel}>Trạng thái:</span>
                                    <span className={styles.infoValue}>
                                        {getStatusTag(invoice.status)}
                                    </span>
                                </div>
                            </div>

                            {/* Items Table */}
                            <div className={styles.tableScroll}>
                                <table className={styles.itemsTable}>
                                    <thead>
                                        <tr>
                                            <th className={styles.tableHeading1}>STT</th>
                                            <th>Mô tả khoản mục</th>
                                            <th className={styles.tableHeading2}>SL</th>
                                            <th className={styles.tableHeading3}>Đơn giá</th>
                                            <th className={styles.tableHeading4}>Thành tiền</th>
                                        </tr>
                                    </thead>
                                    <tbody>
                                        {invoice.items && invoice.items.length > 0 ? (
                                            invoice.items.map((item, idx) => (
                                                <tr key={item.id || idx}>
                                                    <td data-label="STT">{idx + 1}</td>
                                                    <td data-label="Mô tả khoản mục">
                                                        <div className={styles.itemDescription}>
                                                            <div className={styles.text1}>{item.description}</div>
                                                            <div className={styles.text2}>Mã: {item.itemCode}</div>
                                                        </div>
                                                    </td>
                                                    <td data-label="SL" className={styles.tableCell1}>{item.quantity}</td>
                                                    <td data-label="Đơn giá" className={styles.tableCell2}>{formatCurrency(item.unitPrice)}</td>
                                                    <td data-label="Thành tiền" className={styles.tableCell3}>{formatCurrency(item.lineTotal)}</td>
                                                </tr>
                                            ))
                                        ) : (
                                            <tr>
                                                <td colSpan={5} className={styles.tableCell4}>
                                                    Không có chi tiết khoản mục.
                                                </td>
                                            </tr>
                                        )}
                                    </tbody>
                                </table>
                            </div>

                            {/* Total Section */}
                            <div className={styles.totalSection}>
                                <div className={styles.totalRow}>
                                    <span className={styles.text3}>Tổng tiền dịch vụ:</span>
                                    <span>{formatCurrency(invoice.subtotal)}</span>
                                </div>
                                <div className={styles.totalRow}>
                                    <span className={styles.text4}>TỔNG CỘNG THANH TOÁN:</span>
                                    <span className={styles.grandTotal}>{formatCurrency(invoice.totalAmount)}</span>
                                </div>
                            </div>

                            {/* Payment details if Paid */}
                            {invoice.status === InvoiceStatus.Paid && latestPayment && (
                                <div className={styles.paymentBox}>
                                    <div className={styles.paymentTitle}>
                                        <CheckCircle size={16} /> Thông tin thanh toán xác nhận
                                    </div>
                                    <div className={styles.paymentGrid}>
                                        <div><strong>Mã giao dịch:</strong> {latestPayment.paymentCode}</div>
                                        <div><strong>Phương thức:</strong> {latestPayment.methodName}</div>
                                        <div><strong>Thời gian thu:</strong> {formatDateTime(latestPayment.receivedAtUtc)}</div>
                                        <div><strong>Thu ngân:</strong> {latestPayment.receivedByUserName || 'Lễ tân tiếp nhận'}</div>
                                        {latestPayment.referenceCode && (
                                            <div className={styles.spacing1}>
                                                <strong>Mã tham chiếu:</strong> {latestPayment.referenceCode}
                                            </div>
                                        )}
                                        {latestPayment.note && (
                                            <div className={styles.spacing1}>
                                                <strong>Ghi chú:</strong> {latestPayment.note}
                                            </div>
                                        )}
                                    </div>
                                </div>
                            )}

                            {/* Cancelled details if Cancelled */}
                            {invoice.status === InvoiceStatus.Cancelled && (
                                <div className={styles.cancelledBox}>
                                    <strong>Hóa đơn đã bị hủy:</strong> {invoice.cancellationReason || 'Không có lý do'}<br />
                                    <span className={styles.text5}>
                                        Thời điểm hủy: {formatDateTime(invoice.cancelledAtUtc)}
                                    </span>
                                </div>
                            )}

                            {/* Signatures for Print */}
                            <div className={styles.signatureSection}>
                                <div className={styles.signatureBox}>
                                    <div className={styles.signatureTitle}>Người nộp tiền</div>
                                    <div className={styles.signatureNote}>(Ký và ghi rõ họ tên)</div>
                                    <div className={styles.signatureName}>{invoice.patientName}</div>
                                </div>
                                <div className={styles.signatureBox}>
                                    <div className={styles.signatureTitle}>Thu ngân / Người lập phiếu</div>
                                    <div className={styles.signatureNote}>(Ký và ghi rõ họ tên)</div>
                                    <div className={styles.signatureName}>{invoice.paidByUserName || invoice.createdByUserName || 'Nhân viên lễ tân'}</div>
                                </div>
                            </div>
                        </div>
                    )}
                </div>

                <div className={styles.footer}>
                    {invoice && (
                        <button type="button" className="btn-secondary" onClick={handlePrint}>
                            <Printer size={16} /> In phiếu thu / hóa đơn
                        </button>
                    )}
                    <button type="button" className="btn-primary" onClick={onClose}>
                        Đóng
                    </button>
                </div>
            </div>
        </div>
    );
};
