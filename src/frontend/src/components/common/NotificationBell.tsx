import { useCallback, useEffect, useRef, useState, type KeyboardEvent } from 'react';
import { Button } from 'antd';
import { Link, useNavigate } from 'react-router-dom';
import { Bell, Inbox } from 'lucide-react';
import { useAuth } from '../../auth/AuthContext';
import { notificationApi } from '../../api/notificationApi';
import type { NotificationDto, NotificationGroup, UnreadNotificationCountDto } from '../../types/notification';
import { formatDateOnly } from '../../utils/formatters';
import { getApiErrorMessage } from '../../utils/apiError';
import { formatNotificationMessage, notificationTypeIcon, notificationTypeLabel, notificationTypeTone } from '../../utils/notificationLabels';
import { WorkReminders } from '../notifications/WorkReminders';
import { useWorkReminders } from '../notifications/useWorkReminders';
import { InlineError } from './InlineError';
import styles from './NotificationBell.module.css';

const groups = [
    { key: 'Tasks', label: 'Việc cần làm', count: 'tasks' },
    { key: 'Appointments', label: 'Lịch hẹn', count: 'appointments' },
    { key: 'System', label: 'Hệ thống', count: 'system' },
] as const;
const emptyCounts: UnreadNotificationCountDto = { unreadCount: 0, tasks: 0, appointments: 0, system: 0 };

export function NotificationBell() {
    const { isAuthenticated, user } = useAuth();
    const navigate = useNavigate();
    const reminders = useWorkReminders();
    const [isOpen, setIsOpen] = useState(false);
    const [group, setGroup] = useState<NotificationGroup>('Appointments');
    const [counts, setCounts] = useState(emptyCounts);
    const [notifications, setNotifications] = useState<NotificationDto[]>([]);
    const [isLoading, setIsLoading] = useState(true);
    const [error, setError] = useState('');
    const [markError, setMarkError] = useState('');
    const [isMarkingAll, setIsMarkingAll] = useState(false);
    const panel = useRef<HTMLDivElement>(null);
    const generation = useRef(0);
    const invalidate = useCallback(() => { ++generation.current; }, []);
    const isPatient = user?.role === 'Patient';
    const taskCount = reminders?.items.reduce((total, item) => total + item.count, 0) ?? 0;
    const badge = counts.unreadCount + taskCount;

    const refreshCounts = useCallback(async () => {
        if (!isAuthenticated) return;
        try {
            const response = await notificationApi.getUnreadCount();
            if (response.data) setCounts(response.data);
        } catch {
            // A failed poll should leave the last unread count visible.
        }
    }, [isAuthenticated]);

    const refreshNotifications = useCallback(async () => {
        const request = ++generation.current;
        setIsLoading(true);
        setError('');
        try {
            const response = isPatient ? await notificationApi.getMyNotifications(1, 5)
                : await notificationApi.getMyNotifications(1, 5, undefined, undefined, group);
            if (request !== generation.current) return;
            if (!response.success || !response.data) throw response;
            setNotifications(response.data.items);
        } catch (failure) {
            if (request === generation.current) setError(getApiErrorMessage(failure, 'Không tải được thông báo.'));
        } finally {
            if (request === generation.current) setIsLoading(false);
        }
    }, [group, isPatient]);

    useEffect(() => {
        if (!isAuthenticated) return;
        const refresh = () => { void refreshCounts(); };
        refresh();
        const timer = window.setInterval(refresh, 45000);
        window.addEventListener('focus', refresh);
        return () => {
            window.clearInterval(timer);
            window.removeEventListener('focus', refresh);
        };
    }, [isAuthenticated, refreshCounts, user?.userId]);

    useEffect(() => {
        if (!isOpen) return;
        const refresh = () => { void refreshNotifications(); };
        refresh();
        window.addEventListener('focus', refresh);
        return () => {
            invalidate();
            window.removeEventListener('focus', refresh);
        };
    }, [isOpen, refreshNotifications, invalidate]);

    useEffect(() => {
        if (!isOpen) return;
        const outside = (event: MouseEvent) => {
            if (!panel.current?.contains(event.target as Node)) setIsOpen(false);
        };
        const escape = (event: globalThis.KeyboardEvent) => {
            if (event.key === 'Escape') setIsOpen(false);
        };
        document.addEventListener('mousedown', outside);
        document.addEventListener('keydown', escape);
        return () => {
            document.removeEventListener('mousedown', outside);
            document.removeEventListener('keydown', escape);
        };
    }, [isOpen]);

    const toggle = () => {
        if (!isOpen) {
            void refreshCounts();
            void reminders?.refresh();
        }
        setIsOpen(!isOpen);
    };

    const openNotification = async (notification: NotificationDto) => {
        if (!notification.isRead) {
            try {
                await notificationApi.markAsRead(notification.id);
                void refreshCounts();
            } catch (failure) {
                setMarkError(getApiErrorMessage(failure, 'Không đánh dấu được thông báo.'));
                if (!notification.route) return;
            }
        }
        setIsOpen(false);
        if (notification.route) navigate(notification.route);
    };

    const markAll = async () => {
        if (!counts.unreadCount || isMarkingAll) return;
        setIsMarkingAll(true);
        setMarkError('');
        try {
            const response = await notificationApi.markAllAsRead();
            if (!response.success) throw response;
            setCounts(emptyCounts);
            setNotifications(items => items.map(item => ({ ...item, isRead: true })));
        } catch (failure) {
            setMarkError(getApiErrorMessage(failure, 'Không đánh dấu được thông báo.'));
        } finally {
            setIsMarkingAll(false);
        }
    };

    const navigateTabs = (event: KeyboardEvent, index: number) => {
        const next = { ArrowLeft: (index + groups.length - 1) % groups.length, ArrowRight: (index + 1) % groups.length, Home: 0, End: groups.length - 1 }[event.key];
        if (next === undefined) return;
        event.preventDefault();
        setGroup(groups[next].key);
        panel.current?.querySelectorAll<HTMLButtonElement>('[role="tab"]')[next]?.focus();
    };

    if (!isAuthenticated) return null;
    return (
        <div className={styles.bellContainer} ref={panel}>
            <button type="button" className={styles.bellButton} onClick={toggle}
                aria-label={badge > 0 ? `Thông báo (${counts.unreadCount} chưa đọc${taskCount ? `, ${taskCount} việc cần làm` : ''})` : 'Thông báo'}
                aria-expanded={isOpen} title="Thông báo">
                <Bell size={20} />
                {badge > 0 && <span className={styles.badge} aria-hidden="true">{badge > 99 ? '99+' : badge}</span>}
            </button>
            {isOpen && (
                <div className={styles.dropdown}>
                    <div className={styles.header}>
                        <span className={styles.headerTitle}>Thông báo</span>
                        <Button type="link" size="small" onClick={markAll} disabled={!counts.unreadCount || isMarkingAll}>
                            {isMarkingAll ? 'Đang đánh dấu…' : isPatient ? 'Đã đọc tất cả' : 'Đánh dấu đã đọc tất cả'}
                        </Button>
                    </div>
                    <div className={styles.scrollArea}>
                        <WorkReminders compact onOpen={() => setIsOpen(false)} />
                        {!isPatient && (
                            <div role="tablist" aria-label="Nhóm thông báo" className={styles.groups}>
                                {groups.map(({ key, label, count }, index) => (
                                    <Button type={key === group ? 'primary' : 'text'} size="small" role="tab" key={key}
                                        aria-selected={key === group} tabIndex={key === group ? 0 : -1}
                                        onClick={() => setGroup(key)} onKeyDown={event => navigateTabs(event, index)}>
                                        {label} ({key === 'Tasks' && user?.role === 'Doctor' && reminders ? taskCount : counts[count] ?? 0})
                                    </Button>
                                ))}
                            </div>
                        )}
                        {markError && <InlineError message={markError} onRetry={markAll} />}
                        <div className={styles.list} role={isPatient ? undefined : 'tabpanel'}
                            aria-label={isPatient ? undefined : groups.find(item => item.key === group)?.label}>
                            {group === 'Tasks' && user?.role === 'Doctor' && <WorkReminders compact onOpen={() => setIsOpen(false)} />}
                            {isLoading ? <p className={styles.emptyState} role="status">Đang tải thông báo…</p> :
                                error ? <InlineError message={error} onRetry={refreshNotifications} /> :
                                notifications.length === 0 ? (
                                    group === 'Tasks' && user?.role === 'Doctor' && taskCount > 0 ? null :
                                        <div className={styles.emptyState}><Inbox size={24} /><span>Không có thông báo</span></div>
                                ) : notifications.map(item => {
                                    const TypeIcon = notificationTypeIcon(item.type);
                                    const displayMessage = formatNotificationMessage(item.title, item.message);
                                    return (
                                        <button type="button" className={`${styles.item} ${item.isRead ? '' : styles.unread}`}
                                            key={item.id} onClick={() => openNotification(item)}>
                                            <div className={`${styles.iconWrapper} ${styles[notificationTypeTone(item.type)]}`}><TypeIcon size={16} /></div>
                                            <div className={styles.content}>
                                                <div className={styles.itemHeader}>
                                                    <span className={styles.title}>{item.title}
                                                        <span className={styles.typeBadge}>{notificationTypeLabel(item.type)}</span>
                                                    </span>
                                                    <span className={styles.time}>{formatDateOnly(item.createdAtUtc)}</span>
                                                </div>
                                                {displayMessage && <p className={styles.message}>{displayMessage}</p>}
                                            </div>
                                            {!item.isRead && <span className={styles.unreadDot} />}
                                        </button>
                                    );
                                })}
                        </div>
                    </div>
                    <div className={styles.footer}>
                        <Link to={isPatient ? '/patient/notifications' : '/notifications'} className={styles.viewAllLink}
                            onClick={() => setIsOpen(false)}>Xem tất cả thông báo</Link>
                    </div>
                </div>
            )}
        </div>
    );
}
