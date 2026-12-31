import type { ReactNode } from 'react';
import { Breadcrumb, type BreadcrumbItem } from '../Breadcrumb';
import styles from './PublicPageHeader.module.css';

export function PublicPageHeader({ crumbs, title, titleId, intro, actions }: {
    crumbs: BreadcrumbItem[]; title: string; titleId?: string; intro?: string; actions?: ReactNode;
}) {
    return <header className={styles.header}>
        <Breadcrumb items={crumbs} />
        <div className={styles.row}>
            <div className={styles.copy}>
                <h1 id={titleId}>{title}</h1>
                {intro && <p>{intro}</p>}
            </div>
            {actions && <div className={styles.actions}>{actions}</div>}
        </div>
    </header>;
}
