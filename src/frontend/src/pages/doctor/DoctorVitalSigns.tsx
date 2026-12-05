import { Alert, Button, Card, Input, Tag } from 'antd';
import { Save } from 'lucide-react';
import { useId } from 'react';
import { formatDecimalVi } from '../../utils/formatDecimalVi';
import type { VitalSignsDto } from '../../types';
import { vitalErrors, vitalFieldNames, vitalFields, vitalRequest, vitalWarnings, type VitalField, type VitalValues } from './vitalSigns';
import styles from './DoctorVitalSigns.module.css';
import tabStyles from './DoctorExaminationWorkspace.module.css';

const individualFields = ['heartRate', 'respiratoryRate', 'height', 'weight', 'spO2'] as const;

export function DoctorVitalSigns({values, previousHeight, saving, onChange, onSave}: {
    values: VitalValues;
    previousHeight: number | null;
    saving: boolean;
    onChange: (field: VitalField, value: string) => void;
    onSave: () => void;
}) {
    const id = useId();
    const errors = vitalErrors(values);
    const warnings = vitalWarnings(vitalRequest(values, null));
    const weight = Number(values.weight);
    const height = Number(values.height) / 100;
    const bmi = weight > 0 && height > 0 && !errors.weight && !errors.height ? Math.round(weight / (height * height) * 10) / 10 : null;
    const classification = bmi == null ? null : bmi < 18.5
        ? {className: tabStyles.bmiUnderweight, label: 'Thiếu cân (Gầy)'}
        : bmi < 25 ? {className: tabStyles.bmiNormal, label: 'Bình thường (Lý tưởng)'}
            : {className: tabStyles.bmiElevated, label: bmi < 30 ? 'Tiền béo phì' : 'Béo phì'};

    function fieldInput(field: VitalField) {
        const inputId = `${id}-${field}`;
        const {label, min, max, step, placeholder} = vitalFields[field];
        const error = errors[field];
        const warning = warnings[field];
        return <div className={styles.field}>
            <label htmlFor={inputId}>{label}</label>
            <Input id={inputId} type="number" min={min} max={max} step={step}
                placeholder={placeholder} value={values[field]} onChange={event => onChange(field, event.target.value)}
                status={error ? 'error' : warning ? 'warning' : undefined}
                aria-invalid={Boolean(error)} aria-describedby={error || warning ? `${inputId}-feedback` : undefined} />
            {(error || warning) && <small id={`${inputId}-feedback`} className={error ? styles.error : styles.warning}>{error || warning}</small>}
            {field === 'height' && previousHeight && !values.height && <Button onClick={() => onChange('height', String(previousHeight))}>
                Dùng chiều cao lần trước ({previousHeight} cm)
            </Button>}
        </div>;
    }

    return <Card className={tabStyles.workspaceCard}>
        <div className={tabStyles.sectionHeader}>
            <h3 className={tabStyles.sectionTitle}>Sinh hiệu lần này</h3>
            <Button onClick={onSave} disabled={saving || Object.keys(errors).length > 0} icon={<Save size={16} />}>
                {saving ? 'Đang lưu...' : 'Lưu sinh hiệu'}
            </Button>
        </div>
        <div className={styles.fields}>
            {fieldInput('temperature')}
            <fieldset className={styles.pressure}>
                <legend>Huyết áp (mmHg)</legend>
                <div className={styles.pressureInputs}>{fieldInput('bloodPressureSystolic')}{fieldInput('bloodPressureDiastolic')}</div>
            </fieldset>
            {individualFields.map(field => <div key={field}>{fieldInput(field)}</div>)}
        </div>
        <div className={tabStyles.bmiSummary}>
            <div>
                <div className={tabStyles.bmiHeading}>Chỉ số BMI</div>
                <div className={tabStyles.bmiValueRow}>
                    <span className={tabStyles.bmiValue}>{formatDecimalVi(bmi)}</span>
                    {classification && <span className={`${tabStyles.bmiBadge} ${classification.className}`}>{classification.label}</span>}
                </div>
            </div>
        </div>
    </Card>;
}

export function VitalSignAlerts({vitals}: {vitals?: VitalSignsDto | ReturnType<typeof vitalRequest> | null}) {
    if (!vitals) return null;
    const warnings = vitalWarnings(vitals);
    const {temperature, bloodPressureSystolic: systolic, bloodPressureDiastolic: diastolic, heartRate, spO2} = vitals;
    const values = [
        warnings.temperature && `${warnings.temperature}: ${formatDecimalVi(temperature)} °C`,
        warnings.bloodPressureSystolic && `${warnings.bloodPressureSystolic}: ${systolic}/${diastolic} mmHg`,
        warnings.heartRate && `${warnings.heartRate}: ${heartRate} nhịp/phút`,
        warnings.spO2 && `${warnings.spO2}: ${spO2}%`,
    ].filter((value): value is string => Boolean(value));
    return values.length > 0 && <Alert type="warning" showIcon title="Sinh hiệu bất thường"
        description={values.map(value => <Tag key={value} color="warning">{value}</Tag>)} />;
}

export function SavedVitalSigns({vitals}: {vitals?: VitalSignsDto | null}) {
    if (!vitals) return null;
    const warnings = vitalWarnings(vitals);
    return <Card className={tabStyles.workspaceCard} title="Sinh hiệu lần này">
        <VitalSignAlerts vitals={vitals} />
        <dl className={styles.fields}>
            {vitalFieldNames.filter(field => vitals[field] != null).map(field => <div key={field}>
                <dt>{vitalFields[field].label}</dt>
                <dd className={warnings[field] ? styles.warning : undefined}>{formatDecimalVi(vitals[field])}</dd>
            </div>)}
        </dl>
    </Card>;
}
