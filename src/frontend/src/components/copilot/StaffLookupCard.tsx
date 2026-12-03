import { Button } from 'antd';
import { useEffect, useRef, useState } from 'react';
import { sendRoleCopilotMessage } from '../../api/aiCopilotApi';
import { DataTable, InlineError, MetricStrip, type DataTableColumn } from '../common';
import { getApiErrorMessage } from '../../utils/apiError';
import { formatDateOnly } from '../../utils/formatters';
import styles from './StaffLookupCard.module.css';

type Action = { label: string; route: string };
type ResultRow = { cells: string[]; actions?: Action[] | null };
type ResultTable = { title?: string; columns: string[]; rows: ResultRow[] };
type Choice = { name: string; detail: string; query?: string };
type Metric = { label: string; value: string; hint?: string | null };
type LookupData = {
    summary: string;
    tables: ResultTable[];
    query?: string;
    nextPage?: number;
    actions?: Action[];
    suggestions?: string[];
    choices?: Choice[];
    metrics?: Metric[] | null;
};

function lookupData(value: unknown): LookupData | null {
    if (!value || typeof value !== 'object') return null;
    const data = value as Partial<LookupData>;
    return typeof data.summary === 'string' && Array.isArray(data.tables) ? data as LookupData : null;
}

const localAction = /^(?:\/doctor\/(?:visits|appointments)\/\d+\/examination(?:\?tab=(?:encounter|history|diagnostics))?|\/reception(?:\/appointments(?:\?appointmentId=\d+)?|\/change-requests\?requestId=\d+)?|\/admin\/(?:billing|ai-unanswered)\?fromDate=\d{4}-\d{2}-\d{2}&toDate=\d{4}-\d{2}-\d{2})$/;
const isoDate = /^\d{4}-\d{2}-\d{2}$/;

function LookupActions({ actions }: { actions?: Action[] | null }) {
    const links = (actions ?? []).filter(action => localAction.test(action.route));
    return links.length ? <div className={styles.actions}>{links.map(action =>
        <Button size="small" key={action.route} href={action.route}>{action.label}</Button>
    )}</div> : null;
}

function LookupTable({ table }: { table: ResultTable }) {
    const columns: DataTableColumn<ResultRow>[] = table.columns.map((header, index) => ({
        header,
        accessor: (row: ResultRow) => isoDate.test(row.cells[index] ?? '') ? formatDateOnly(row.cells[index]) : row.cells[index]
    }));
    if (table.rows.some(row => row.actions?.length)) {
        columns.push({ header: 'Thao tác', accessor: (row: ResultRow) => <LookupActions actions={row.actions} /> });
    }
    return <section className={styles.tableSection}>
        {table.title && <strong>{table.title}</strong>}
        {table.rows.length > 0 ? <div className={styles.tableViewport} tabIndex={0} aria-label={table.title ?? 'Kết quả tra cứu'}>
            <DataTable data={table.rows} columns={columns} keyExtractor={row => JSON.stringify(row)} ariaLabel={table.title} />
        </div> : <p className={styles.empty} role="status">Không có dữ liệu trong mục này.</p>}
    </section>;
}

export function StaffLookupCard({ data, onChoose, summaryAlreadyVisible = false }: {
    data: unknown;
    onChoose?: (query: string) => void;
    summaryAlreadyVisible?: boolean;
}) {
    const initial = lookupData(data);
    const [pages, setPages] = useState<LookupData[]>([]);
    const [loading, setLoading] = useState(false);
    const [error, setError] = useState('');
    const controller = useRef<AbortController | null>(null);

    useEffect(() => () => controller.current?.abort(), []);
    if (!initial) return null;

    const next = pages.at(-1) ?? initial;
    const loadMore = async () => {
        if (!next.query || !next.nextPage || controller.current) return;
        const attempt = new AbortController();
        controller.current = attempt;
        setError('');
        setLoading(true);
        try {
            const result = await sendRoleCopilotMessage({ message: next.query, lookupPage: next.nextPage }, attempt.signal);
            const page = lookupData(result.cards.find(card => card.type === 'staff_lookup')?.data);
            if (!attempt.signal.aborted) {
                if (!page) throw new Error(result.message);
                setPages(previous => [...previous, page]);
            }
        } catch (failure) {
            if (!attempt.signal.aborted) setError(getApiErrorMessage(failure, 'Không tải được thêm kết quả.'));
        } finally {
            if (!attempt.signal.aborted) {
                controller.current = null;
                setLoading(false);
            }
        }
    };

    return <div className={styles.card}>
        {!summaryAlreadyVisible && <strong>{initial.summary}</strong>}
        {!!initial.metrics?.length && <MetricStrip ariaLabel="Số liệu chính" className={styles.metrics}
            items={initial.metrics.map(metric => ({ label: metric.label, value: metric.value, hint: metric.hint ?? undefined }))} />}
        {[initial, ...pages].map((page, pageIndex) => <div className={styles.results} key={pageIndex}>
            {page.tables.filter(table => pageIndex === 0 || table.rows.length > 0).map((table, index) =>
                <LookupTable key={table.title ?? index} table={table} />)}
            {!!page.choices?.length && <div className={styles.actions}>
                {page.choices.map(choice => <Button key={choice.query ?? choice.detail} disabled={!choice.query || !onChoose}
                    onClick={() => choice.query && onChoose?.(choice.query)}>{choice.name} · {choice.detail}</Button>)}
            </div>}
        </div>)}
        {!!initial.suggestions?.length && <section>
            <strong>Gợi ý tham khảo</strong>
            <ul className={styles.suggestions}>{initial.suggestions.map(suggestion => <li key={suggestion}>{suggestion}</li>)}</ul>
        </section>}
        <LookupActions actions={initial.actions} />
        {error && <InlineError title="Không tải được thêm kết quả" message={error} onRetry={() => void loadMore()} />}
        {!error && next.nextPage && <Button disabled={loading} onClick={() => void loadMore()}>{loading ? 'Đang tải thêm…' : 'Xem thêm'}</Button>}
    </div>;
}
