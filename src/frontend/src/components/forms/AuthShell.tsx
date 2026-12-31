import React from 'react';
import { Link } from 'react-router-dom';
import { ShieldPlus } from 'lucide-react';
import styles from './forms.module.css';

export interface AuthShellProps {
    title: string;
    subtitle?: string;
    children: React.ReactNode;
    footerLink?: React.ReactNode;
    scene?: 'login' | 'register';
}

export const AuthShell: React.FC<AuthShellProps> = ({ title, subtitle, children, footerLink, scene = 'login' }) => (
    <div className={styles.authContainer}>
        <div className={`${styles.authScene} ${scene === 'register' ? styles.authSceneRegister : ''}`} aria-hidden="true" />
        <div className={styles.authBox}>
            <Link to="/" className={styles.authLogo}>
                <ShieldPlus size={22} aria-hidden="true" />
                ClinicCare AI
            </Link>
            <div className={styles.authCard}>
                <h1 className={styles.authTitle}>{title}</h1>
                {subtitle && <p className={styles.authSubtitle}>{subtitle}</p>}
                {children}
            </div>
            {footerLink && <div className={styles.authFooter}>{footerLink}</div>}
        </div>
    </div>
);
