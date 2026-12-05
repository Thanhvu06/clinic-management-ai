import type { SaveVitalSignsRequest } from '../../types';

export const vitalFields = {
    temperature: {label: 'Nhiệt độ (°C)', min: 30, max: 44.9, step: 0.1, placeholder: '37.0'},
    bloodPressureSystolic: {label: 'Huyết áp tâm thu', min: 50, max: 260, step: 1, placeholder: '120'},
    bloodPressureDiastolic: {label: 'Huyết áp tâm trương', min: 30, max: 160, step: 1, placeholder: '80'},
    heartRate: {label: 'Nhịp tim / Mạch (nhịp/phút)', min: 20, max: 250, step: 1, placeholder: '75'},
    respiratoryRate: {label: 'Nhịp thở (lần/phút)', min: 4, max: 60, step: 1, placeholder: '18'},
    height: {label: 'Chiều cao (cm)', min: 30, max: 250, step: 0.5, placeholder: '170'},
    weight: {label: 'Cân nặng (kg)', min: 1, max: 300, step: 0.1, placeholder: '65.0'},
    spO2: {label: 'Nồng độ oxy SpO2 (%)', min: 50, max: 100, step: 1, placeholder: '98'},
};

export type VitalField = keyof typeof vitalFields;
export type VitalValues = Record<VitalField, string>;
export const vitalFieldNames = Object.keys(vitalFields) as VitalField[];
type VitalNumbers = Partial<Record<VitalField, number | null>>;

export function vitalValues(vitals?: VitalNumbers | null): VitalValues {
    return Object.fromEntries(vitalFieldNames.map(field => [field, vitals?.[field]?.toString() ?? ''])) as VitalValues;
}

export function vitalRequest(values: VitalValues, rowVersion: string | null): SaveVitalSignsRequest {
    return { ...Object.fromEntries(vitalFieldNames.map(field => [field, values[field] === '' ? null : Number(values[field])])), rowVersion };
}

export function vitalErrors(values: VitalValues) {
    const errors: Partial<Record<VitalField, string>> = {};
    for (const field of vitalFieldNames) {
        if (values[field] === '') continue;
        const {min, max, step} = vitalFields[field];
        const value = Number(values[field]);
        if (step === 1 && !Number.isInteger(value)) errors[field] = 'Vui lòng nhập số nguyên.';
        else if (!Number.isFinite(value) || value < min || value > max) {
            errors[field] = field === 'temperature' ? 'Nhập nhiệt độ từ 30 đến 44,9 °C.' : `Nhập giá trị từ ${min} đến ${max}.`;
        }
    }

    const systolic = values.bloodPressureSystolic;
    const diastolic = values.bloodPressureDiastolic;
    if (systolic && !diastolic) errors.bloodPressureDiastolic = 'Nhập huyết áp tâm trương.';
    if (diastolic && !systolic) errors.bloodPressureSystolic = 'Nhập huyết áp tâm thu.';
    if (systolic && diastolic && Number(systolic) <= Number(diastolic)) {
        errors.bloodPressureSystolic ??= 'Huyết áp tâm thu phải lớn hơn tâm trương.';
        errors.bloodPressureDiastolic ??= 'Huyết áp tâm trương phải nhỏ hơn tâm thu.';
    }
    return errors;
}

export function vitalWarnings(values: VitalNumbers) {
    const warnings: Partial<Record<VitalField, string>> = {};
    const {temperature, bloodPressureSystolic: systolic, bloodPressureDiastolic: diastolic, heartRate, spO2} = values;
    if (temperature != null && temperature >= 38.5) warnings.temperature = 'Nhiệt độ cao';
    if (systolic != null && diastolic != null) {
        const high = systolic >= 180 || diastolic >= 110;
        const low = systolic <= 90 || diastolic <= 60;
        const pressureWarning = high ? 'Huyết áp cao' : low ? 'Huyết áp thấp' : undefined;
        warnings.bloodPressureSystolic = pressureWarning;
        warnings.bloodPressureDiastolic = pressureWarning;
    }
    if (heartRate != null && (heartRate < 50 || heartRate > 120)) warnings.heartRate = heartRate < 50 ? 'Mạch chậm' : 'Mạch nhanh';
    if (spO2 != null && spO2 < 94) warnings.spO2 = 'SpO2 thấp';
    return warnings;
}
