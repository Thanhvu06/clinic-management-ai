import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react';
import { useLocation } from 'react-router-dom';
import { notificationApi } from '../../api/notificationApi';
import type { WorkReminder } from '../../types/notification';
import { getApiErrorMessage } from '../../utils/apiError';
import { WorkRemindersContext } from './useWorkReminders';

const supportedRoles = ['Receptionist', 'Doctor', 'Admin'];

export function WorkRemindersProvider({ role, children }: { role?: string; children: ReactNode }) {
    const enabled = role !== undefined && supportedRoles.includes(role);
    const { pathname } = useLocation();
    const [items, setItems] = useState<WorkReminder[]>([]);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState('');
    const generation = useRef(0);
    const invalidate = useCallback(() => { ++generation.current; }, []);

    const refresh = useCallback(async () => {
        if (!enabled) return;
        const request = ++generation.current;
        try {
            const response = await notificationApi.getWorkReminders();
            if (request !== generation.current) return;
            if (!response.success || !response.data) throw response;
            setItems(response.data);
            setError('');
        } catch (error) {
            if (request === generation.current) setError(getApiErrorMessage(error, 'Không tải được việc cần làm.'));
        } finally {
            if (request === generation.current) setLoading(false);
        }
    }, [enabled]);

    useEffect(() => {
        if (!enabled) return;
        const reload = () => { void refresh(); };
        reload();
        const timer = window.setInterval(reload, 45000);
        window.addEventListener('focus', reload);
        window.addEventListener('cliniccare:copilot-action-completed', reload);
        return () => {
            invalidate();
            window.clearInterval(timer);
            window.removeEventListener('focus', reload);
            window.removeEventListener('cliniccare:copilot-action-completed', reload);
        };
    }, [enabled, refresh, pathname, invalidate]);

    return <WorkRemindersContext.Provider value={enabled ? { items, loading, error, refresh } : null}>{children}</WorkRemindersContext.Provider>;
}
