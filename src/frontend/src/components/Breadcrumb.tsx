import { Fragment } from 'react';
import { MedicineLink as CatalogLink } from './medicines/MedicineLink';
import styles from './Breadcrumb.module.css';

export interface BreadcrumbItem {
    label: string;
    path?: string;
}

export const Breadcrumb = ({ items }: { items: BreadcrumbItem[] }) => (
    <nav className={styles.breadcrumb} aria-label="Đường dẫn trang">
        {items.map((item, index) => {
            const isLast = index === items.length - 1;
            return <Fragment key={`${index}-${item.label}`}>
                {item.path && !isLast ? <CatalogLink to={item.path}>{item.label}</CatalogLink>
                    : <span className={isLast ? styles.current : undefined} aria-current={isLast ? 'page' : undefined}>{item.label}</span>}
                {!isLast && <span aria-hidden="true">/</span>}
            </Fragment>;
        })}
    </nav>
);
