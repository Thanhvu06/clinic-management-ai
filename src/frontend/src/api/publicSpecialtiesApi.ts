import axiosClient from './axiosClient';
import type { ApiResponse } from '../types';

export interface PublicSpecialtySummary {
    id: number;
    specialtyName?: string;
    name?: string;
    description?: string;
    consultationFee?: number;
}

type SpecialtiesResponse = ApiResponse<PublicSpecialtySummary[]>;
let pending: Promise<SpecialtiesResponse> | null = null;

export const getPublicSpecialties = () => {
    if (!pending) {
        pending = axiosClient.get<unknown, SpecialtiesResponse>('/specialties').finally(() => {
            pending = null;
        });
    }
    return pending;
};
