import { useEffect, useRef, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Button, Select, Typography } from 'antd';
import { DateField } from '../../components/common/DateField';
import { Download } from 'lucide-react';
import { aiUnansweredApi, type UnansweredFilter, type UnansweredOutcome, type UnansweredReport } from '../../api/aiUnansweredApi';
import { DataTable, EmptyState, FilterBar, InlineError, LoadingState, MetricStrip, PageHeader } from '../../components/common';
import { getApiErrorMessage } from '../../utils/apiError';
import { formatDateOnly, formatDateTime } from '../../utils/formatters';
import styles from './AdminAiUnanswered.module.css';

const outcomeLabels: Record<UnansweredOutcome, string> = { Unclear: 'Không hiểu', Unsupported: 'Không hỗ trợ', MissingInfo: 'Thiếu thông tin', Error: 'Lỗi' };
const roleLabels: Record<string, string> = {
    Patient: 'Bệnh nhân', Doctor: 'Bác sĩ', Receptionist: 'Lễ tân', Admin: 'Quản trị', Pharmacist: 'Dược sĩ', DiagnosticTechnician: 'Kỹ thuật viên'
};
const isoDate = /^\d{4}-\d{2}-\d{2}$/;
const maxDays = 90;

function vietnamToday(): string {
    const parts = new Intl.DateTimeFormat('en-US', { timeZone: 'Asia/Ho_Chi_Minh', year: 'numeric', month: '2-digit', day: '2-digit' })
        .formatToParts(new Date());
    const part = (type: Intl.DateTimeFormatPartTypes) => parts.find(item => item.type === type)?.value ?? '';
    return `${part('year')}-${part('month')}-${part('day')}`;
}

function defaultRange(): Pick<UnansweredFilter, 'fromDate' | 'toDate'> {
    const toDate = vietnamToday();
    const from = new Date(`${toDate}T00:00:00Z`);
    from.setUTCDate(from.getUTCDate() - 6);
    return { fromDate: from.toISOString().slice(0, 10), toDate };
}

function validateRange(from: string, to: string): string | null {
    if (!isoDate.test(from) || !isoDate.test(to)) return 'Hãy chọn đủ từ ngày và đến ngày.';
    if (from > to) return 'Từ ngày phải trước hoặc bằng đến ngày.';
    const days = (Date.parse(`${to}T00:00:00Z`) - Date.parse(`${from}T00:00:00Z`)) / 86_400_000;
    return days > maxDays ? `Khoảng ngày tối đa ${maxDays} ngày vì dữ liệu tự xóa sau ${maxDays} ngày.` : null;
}

export function AdminAiUnanswered() {
    const [searchParams] = useSearchParams();
    const [draft, setDraft] = useState<UnansweredFilter>(() => {
        const initial = { ...defaultRange(), role: '', outcome: '' };
        const from = searchParams.get('fromDate') ?? '';
        const to = searchParams.get('toDate') ?? '';
        return validateRange(from, to) ? initial : { ...initial, fromDate: from, toDate: to };
    });
    const [applied, setApplied] = useState<UnansweredFilter>(draft);
    const [report, setReport] = useState<UnansweredReport | null>(null);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState('');
    const [validation, setValidation] = useState('');
    const [exporting, setExporting] = useState(false);
    const [exportError, setExportError] = useState('');
    const latest = useRef(0);

    useEffect(() => {
        const request = ++latest.current;
        aiUnansweredApi.report(applied)
            .then(response => {
                if (!response.success || !response.data) throw new Error(response.message || 'Không tải được danh sách câu hỏi.');
                if (request === latest.current) setReport(response.data);
            })
            .catch(failure => {
                if (request === latest.current) setError(getApiErrorMessage(failure, 'Không tải được danh sách câu hỏi.'));
            })
            .finally(() => {
                if (request === latest.current) setLoading(false);
            });
    }, [applied]);

    const reload = (filter: UnansweredFilter) => {
        setLoading(true);
        setError('');
        setApplied({ ...filter });
    };

    const apply = () => {
        const message = validateRange(draft.fromDate, draft.toDate);
        setValidation(message ?? '');
        if (!message) reload(draft);
    };

    const reset = () => {
        const next = { ...defaultRange(), role: '', outcome: '' };
        setDraft(next);
        setValidation('');
        reload(next);
    };

    const exportCsv = async () => {
        setExporting(true);
        setExportError('');
        try {
            const blob = await aiUnansweredApi.exportCsv(applied);
            const url = URL.createObjectURL(blob);
            const link = document.createElement('a');
            link.href = url;
            link.download = `cau-hoi-chua-tra-loi-${applied.fromDate}-${applied.toDate}.csv`;
            link.click();
            URL.revokeObjectURL(url);
        } catch (failure) {
            setExportError(getApiErrorMessage(failure, 'Không xuất được tệp CSV.'));
        } finally {
            setExporting(false);
        }
    };

    const update = (patch: Partial<UnansweredFilter>) => setDraft(current => ({ ...current, ...patch }));

    return <div className={styles.page}>
        <PageHeader
            title="Câu hỏi chưa trả lời được"
            subtitle={`Từ ${formatDateOnly(applied.fromDate)} đến ${formatDateOnly(applied.toDate)} · Dữ liệu cá nhân đã được che, tự xóa sau ${maxDays} ngày`}
            actions={<Button disabled={exporting || loading || !report?.total} onClick={() => void exportCsv()}>
                <Download size={16} aria-hidden="true" />{exporting ? 'Đang xuất…' : 'Xuất CSV'}
            </Button>}
        />
        <FilterBar onReset={reset}>
            <label className={styles.field}>
                <span className={styles.fieldLabel}>Từ ngày</span>
                <DateField aria-label="Từ ngày" className={styles.dateInput} value={draft.fromDate} max={draft.toDate || undefined} allowOutOfRange
                    onChange={fromDate => update({ fromDate })} />
            </label>
            <label className={styles.field}>
                <span className={styles.fieldLabel}>Đến ngày</span>
                <DateField aria-label="Đến ngày" className={styles.dateInput} value={draft.toDate} min={draft.fromDate || undefined} allowOutOfRange
                    onChange={toDate => update({ toDate })} />
            </label>
            <div className={styles.field}>
                <span className={styles.fieldLabel} id="ai-unanswered-role">Vai trò</span>
                <Select aria-labelledby="ai-unanswered-role" className={styles.select} value={draft.role ?? ''}
                    onChange={role => update({ role })}
                    options={[{ value: '', label: 'Tất cả vai trò' }, ...Object.entries(roleLabels).map(([value, label]) => ({ value, label }))]} />
            </div>
            <div className={styles.field}>
                <span className={styles.fieldLabel} id="ai-unanswered-outcome">Loại</span>
                <Select aria-labelledby="ai-unanswered-outcome" className={styles.select} value={draft.outcome ?? ''}
                    onChange={outcome => update({ outcome })}
                    options={[{ value: '', label: 'Tất cả loại' }, ...Object.entries(outcomeLabels).map(([value, label]) => ({ value, label }))]} />
            </div>
            <Button type="primary" className={styles.applyButton} disabled={loading} onClick={apply}>Xem</Button>
        </FilterBar>
        {validation && <Typography.Text type="danger" role="alert" className={styles.validation}>{validation}</Typography.Text>}
        {exportError && <InlineError title="Không xuất được tệp CSV" message={exportError} onRetry={() => void exportCsv()} />}
        {loading ? <LoadingState message="Đang tải câu hỏi chưa trả lời được..." />
            : error ? <InlineError title="Không tải được danh sách" message={error} onRetry={() => reload(applied)} />
            : !report || report.total === 0 ? <EmptyState title="Không có câu hỏi nào chưa trả lời được trong kỳ này." />
            : <>
                <MetricStrip ariaLabel="Tổng hợp theo loại" items={[
                    { label: 'Tổng lượt', value: report.total },
                    { label: 'Nhóm câu', value: report.groups.length },
                    { label: outcomeLabels.Unclear, value: report.unclear },
                    { label: outcomeLabels.Unsupported, value: report.unsupported },
                    { label: outcomeLabels.MissingInfo, value: report.missingInfo ?? 0 },
                    { label: outcomeLabels.Error, value: report.error, tone: 'attention' },
                ]} />
                <div className={styles.table}>
                    <DataTable stackOnMobile data={report.groups} ariaLabel="Nhóm câu hỏi chưa trả lời được"
                        keyExtractor={group => `${group.question}-${group.lastSeenAtUtc}`}
                        columns={[
                            { header: 'Câu hỏi (đã che)', accessor: group => <span className={styles.question}>{group.question}</span> },
                            { header: 'Số lần', align: 'right', accessor: group => <span className={styles.count}>{group.count}</span> },
                            { header: 'Loại', accessor: group => group.outcomes.map(outcome => outcomeLabels[outcome] ?? outcome).join(', ') },
                            { header: 'Vai trò', accessor: group => group.roles.map(role => roleLabels[role] ?? role).join(', ') },
                            { header: 'Nhóm ý định', accessor: 'intentGroup' },
                            { header: 'Lần gần nhất', accessor: group => formatDateTime(group.lastSeenAtUtc) },
                        ]} />
                </div>
            </>}
    </div>;
}
