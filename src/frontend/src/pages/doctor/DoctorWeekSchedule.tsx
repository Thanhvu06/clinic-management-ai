import React from 'react';
import { AppointmentStatusBadge } from '../../components/common';
import type { DoctorScheduleDayDto } from '../../types';
import { formatDateOnly } from '../../utils/formatters';
import styles from './DoctorWeekSchedule.module.css';
import { SLOT_STATE_LABEL, isSlotTaken, slotStateOf, type DoctorSlotState } from './doctorSlotState';

interface DoctorWeekScheduleProps {
    days: DoctorScheduleDayDto[];
    today?: string;
}

const hhmm = (time: string) => time.substring(0, 5);

const SLOT_CLASS: Record<DoctorSlotState, string> = {
    Booked: `${styles.slot} ${styles.slotBooked}`,
    NoShow: `${styles.slot} ${styles.slotNoShow}`,
    Past: `${styles.slot} ${styles.slotPast}`,
    Free: styles.slot,
};

const STATUS_CLASS: Record<Exclude<DoctorSlotState, 'NoShow'>, string> = {
    Booked: styles.slotStatusBooked,
    Past: styles.slotStatusFree,
    Free: styles.slotStatusFree,
};

export const DoctorWeekSchedule: React.FC<DoctorWeekScheduleProps> = ({ days, today }) => (
    <ol className={styles.week} aria-label="Lịch trực trong tuần">
        {days.map(day => {
            const shifts = today && day.date >= today ? day.shifts.filter(shift => shift.slots.length > 0) : day.shifts;
            return (
                <li key={day.date} className={styles.day} data-testid={`schedule-day-${day.date}`}>
                    <div className={styles.dayLabel}>
                        <span className={styles.dayName}>{day.dayOfWeekName}</span>
                        <span className={styles.dayDate}>{formatDateOnly(day.date).slice(0, 5)}</span>
                    </div>
                    {shifts.length === 0 ? (
                        <span className={styles.offDay}>Nghỉ</span>
                    ) : (
                        <div className={styles.shifts}>
                            {shifts.map(shift => (
                                <div key={shift.scheduleId} className={styles.shift}>
                                    <div className={styles.shiftHeading}>
                                        <span className={styles.shiftName}>{shift.shiftName}: {hhmm(shift.startTime)} - {hhmm(shift.endTime)}</span>
                                        <span className={styles.slotCount}>
                                            {shift.slots.filter(isSlotTaken).length}/{shift.slots.length} khung giờ đã được đặt
                                        </span>
                                    </div>
                                    <div className={styles.slots}>
                                        {shift.slots.map(slot => {
                                            const state = slotStateOf(slot);
                                            return (
                                                <div key={slot.slotId} className={SLOT_CLASS[state]} data-slot-state={state}>
                                                    <div className={styles.slotTime}>
                                                        <span>{hhmm(slot.startTime)} - {hhmm(slot.endTime)}</span>
                                                        {state === 'NoShow' ? <AppointmentStatusBadge status={state} size="sm" />
                                                            : <span className={STATUS_CLASS[state]}>{SLOT_STATE_LABEL[state]}</span>}
                                                    </div>
                                                    {isSlotTaken(slot) && (
                                                        <div className={styles.slotPatient}>
                                                            <div className={styles.slotPatientName}>{slot.patientName}</div>
                                                            {slot.appointmentCode && <div>{slot.appointmentCode}</div>}
                                                        </div>
                                                    )}
                                                </div>
                                            );
                                        })}
                                    </div>
                                </div>
                            ))}
                        </div>
                    )}
                </li>
            );
        })}
    </ol>
);
