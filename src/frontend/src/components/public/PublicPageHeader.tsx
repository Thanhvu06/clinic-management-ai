import type { ReactNode } from 'react';
import { Breadcrumb, type BreadcrumbItem } from '../Breadcrumb';
import styles from './PublicPageHeader.module.css';

export function PublicPageHeader({
    crumbs,
    title,
    titleId,
    intro,
    meta,
    actions,
    imageSrc = '/images/co-so/quay-tiep-nhan.webp',
}: {
    crumbs: BreadcrumbItem[];
    title: string;
    titleId?: string;
    intro?: string;
    meta?: ReactNode;
    actions?: ReactNode;
    imageSrc?: string;
}) {
    return (
        <header className={styles.banner}>
            <img src={imageSrc} alt="" aria-hidden="true" width={1200} height={800} className={styles.bgImage} />
            <div className={styles.overlay} aria-hidden="true" />
            <div className={styles.inner}>
                <div className={styles.crumbWrap}>
                    <Breadcrumb items={crumbs} />
                </div>
                <div className={styles.row}>
                    <div className={styles.copy}>
                        <h1 id={titleId}>{title}</h1>
                        {intro && <p>{intro}</p>}
                        {meta && <div className={styles.metaSlot}>{meta}</div>}
                    </div>
                    {actions && <div className={styles.actions}>{actions}</div>}
                </div>
            </div>
        </header>
    );
}
