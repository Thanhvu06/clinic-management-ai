import { createContext, useContext } from 'react';
import type { WorkReminder } from '../../types/notification';

interface WorkRemindersState {
    items: WorkReminder[];
    loading: boolean;
    error: string;
    refresh: () => Promise<void>;
}

export const WorkRemindersContext = createContext<WorkRemindersState | null>(null);
export const useWorkReminders = () => useContext(WorkRemindersContext);
