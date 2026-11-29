import { Button } from 'antd';
import { useNavigate } from 'react-router-dom';
import { InlineError } from '../common/InlineError';
import { useWorkReminders } from './useWorkReminders';
import styles from './WorkReminders.module.css';

export function WorkReminders({ compact = false, onOpen }: { compact?: boolean; onOpen?: () => void }) {
    const reminders = useWorkReminders();
    if (!reminders) return null;
    return <WorkRemindersContent compact={compact} onOpen={onOpen} reminders={reminders} />;
}

function WorkRemindersContent({ compact, onOpen, reminders }: {
    compact: boolean;
    onOpen?: () => void;
    reminders: NonNullable<ReturnType<typeof useWorkReminders>>;
}) {
    const navigate = useNavigate();
    const open = (route: string) => {
        onOpen?.();
        navigate(route);
    };

    return (
        <section aria-label="Việc cần làm" className={compact ? styles.card : styles.strip}>
            <h2>Việc cần làm</h2>
            {reminders.loading ? <p role="status">Đang tải việc cần làm…</p> :
                reminders.error ? <InlineError message={reminders.error} onRetry={reminders.refresh} /> :
                reminders.items.length === 0 ? <p>Không có việc cần làm</p> :
                <ul className={styles.items}>
                    {reminders.items.map(item => (
                        <li key={item.key}>
                            <div className={styles.item}>
                                <span><strong>{item.count}</strong> {item.label}</span>
                                <Button size="small" type="link" aria-label={`Mở ${item.label}`} onClick={() => open(item.route)}>Mở</Button>
                            </div>
                            {item.details && item.details.length > 0 && (
                                <ul className={styles.details}>
                                    {item.details.map(detail => (
                                        <li key={detail.route}>
                                            <Button type="link" onClick={() => open(detail.route)}>{detail.label}</Button>
                                            <span>{detail.note}</span>
                                        </li>
                                    ))}
                                </ul>
                            )}
                        </li>
                    ))}
                </ul>}
        </section>
    );
}
