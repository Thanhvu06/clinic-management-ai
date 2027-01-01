import type { ReactNode, Ref } from 'react';
import { AlertTriangle, Phone } from 'lucide-react';
import styles from './EmergencyCard.module.css';

export const EmergencyCall = () => <a href="tel:115" aria-label="Gọi cấp cứu 115" className={styles.call}><Phone size={18} aria-hidden="true" />Gọi Cấp cứu 115 ngay</a>;

export const EmergencyCard = ({ children, title = 'CẢNH BÁO NGUY HIỂM', cardRef }: { children?: ReactNode; title?: string | null; cardRef?: Ref<HTMLDivElement> }) => (
    <div ref={cardRef} className={styles.card} role="alert">
        {title && <div className={styles.title}><AlertTriangle size={20} aria-hidden="true" /><span>{title}</span></div>}
        {children && <div>{children}</div>}
        <EmergencyCall />
    </div>
);
