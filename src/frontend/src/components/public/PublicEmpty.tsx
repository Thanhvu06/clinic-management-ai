import type { ReactNode } from 'react';
import styles from './PublicEmpty.module.css';

export const PublicEmpty = ({ title, description, action }: { title: string; description?: string; action?: ReactNode }) => (
    <div className={styles.empty} role="status">
        <strong>{title}</strong>
        {description && <p>{description}</p>}
        {action && <div className={styles.action}>{action}</div>}
    </div>
);
