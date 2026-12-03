import axiosClient from './axiosClient';
import type { ApiResponse } from '../types';

export type UnansweredOutcome = 'Unclear' | 'Unsupported' | 'MissingInfo' | 'Error';

export interface UnansweredGroup {
    question: string;
    count: number;
    roles: string[];
    outcomes: UnansweredOutcome[];
    intentGroup: string;
    lastSeenAtUtc: string;
}

export interface UnansweredReport {
    fromDate: string;
    toDate: string;
    total: number;
    unclear: number;
    unsupported: number;
    error: number;
    missingInfo?: number;
    groups: UnansweredGroup[];
}

export interface UnansweredFilter {
    fromDate: string;
    toDate: string;
    role?: string;
    outcome?: string;
}

const params = (filter: UnansweredFilter) => Object.fromEntries(Object.entries(filter).filter(([, value]) => value));

export const aiUnansweredApi = {
    report: (filter: UnansweredFilter) =>
        axiosClient.get<unknown, ApiResponse<UnansweredReport>>('/admin/ai-unanswered', { params: params(filter) }),
    exportCsv: (filter: UnansweredFilter) =>
        axiosClient.get<unknown, Blob>('/admin/ai-unanswered/export', { params: params(filter), responseType: 'blob' })
};
