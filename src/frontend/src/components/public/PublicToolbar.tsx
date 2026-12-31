import type { ReactNode } from 'react';
import { Input } from 'antd';
import { Search } from 'lucide-react';
import styles from './PublicToolbar.module.css';

interface SearchField {
    label: string;
    placeholder: string;
    value: string;
    onChange: (value: string) => void;
    onSubmit?: () => void;
}

export function PublicToolbar({ search, count, children }: { search?: SearchField; count?: string; children?: ReactNode }) {
    const field = search && <Input size="large" allowClear className={styles.search} prefix={<Search size={18} aria-hidden="true" />}
        aria-label={search.label} placeholder={search.placeholder} value={search.value} onChange={event => search.onChange(event.target.value)} />;
    return <div className={styles.toolbar}>
        {search?.onSubmit ? <form role="search" className={styles.form} onSubmit={event => { event.preventDefault(); search.onSubmit?.(); }}>{field}</form> : field}
        {children && <div className={styles.filters}>{children}</div>}
        {count && <p className={styles.count} aria-live="polite">{count}</p>}
    </div>;
}
