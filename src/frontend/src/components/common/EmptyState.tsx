import React from 'react';
import { Typography } from 'antd';
import styles from './common.module.css';

interface EmptyStateProps {
    /** Không còn hiển thị; giữ để các trang cũ truyền vào vẫn biên dịch được. */
    icon?: React.ReactNode;
    title: string;
    description?: string;
    action?: React.ReactNode;
    photo?: { src: string; alt: string };
}

export const EmptyState: React.FC<EmptyStateProps> = ({
    title,
    description,
    action,
    photo
}) => {
    return (
        <div className={photo ? `${styles.emptyState} ${styles.emptyWithPhoto}` : styles.emptyState} data-testid="empty-state">
            {photo && <img src={photo.src} alt={photo.alt} width={640} height={480} loading="lazy" className={styles.emptyPhoto} />}
            <Typography.Text type="secondary" className={styles.emptyTitle}>{title}</Typography.Text>
            {description && (
                <Typography.Text type="secondary" className={styles.emptyDescription}>
                    {description}
                </Typography.Text>
            )}
            {action && (
                <div className={styles.emptyAction}>
                    {action}
                </div>
            )}
        </div>
    );
};
