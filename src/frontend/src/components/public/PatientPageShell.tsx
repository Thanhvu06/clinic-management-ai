import type { ReactNode } from 'react';
import { PublicPageHeader } from './PublicPageHeader';
import styles from './PatientPageShell.module.css';

/** One frame for the pages a signed-in patient reads: same width, header, card and gaps. */
export function PatientPageShell({ crumb, title, actions, children }: { crumb: string; title: string; actions?: ReactNode; children: ReactNode }) {
    return <div className={styles.page}>
        <PublicPageHeader crumbs={[{ label: 'Trang chủ', path: '/patient' }, { label: crumb }]} title={title} actions={actions} />
        <div className={styles.content}>{children}</div>
    </div>;
}
