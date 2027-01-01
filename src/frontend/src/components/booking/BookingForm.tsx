import { useEffect, useId, useRef, useState, type ReactNode } from 'react';
import { Alert, Button, Empty, Input, Select, Skeleton } from 'antd';
import { MapPin } from 'lucide-react';
import { useNavigate } from 'react-router-dom';
import { InlineError } from '../common/InlineError';
import { DateField } from '../common/DateField';
import { specialtyIcon } from '../../pages/public/landing/specialtyIcons';
import { formatDoctorName } from '../../utils/doctorNameHelper';
import { formatDateOnly } from '../../utils/formatters';
import { normalizeTypedText } from '../copilot/typedIntentText';
import { EmergencyCard } from '../assistant/EmergencyCard';
import { distinctTimes, groupSlots } from './bookingAvailability';
import { dayPartLabel, dayPartOf } from './bookingRequest';
import type { BookingFormState } from './useBookingForm';
import styles from './BookingForm.module.css';

const VISIBLE_DAYS = 6;
const ANY_DOCTOR = 'any';
const reasonPresets = ['Khám tổng quát', 'Tái khám theo hẹn', 'Tư vấn kết quả xét nghiệm'];

const weekday = (day: string) => {
    const index = new Date(`${day}T00:00:00Z`).getUTCDay();
    return index === 0 ? 'Chủ nhật' : `Thứ ${index + 1}`;
};

const matchesOption = (input: string, option?: { label?: unknown }) =>
    normalizeTypedText(String(option?.label ?? '')).includes(normalizeTypedText(input));

const Row = ({ label, htmlFor, labelId, children }: { label: string; htmlFor?: string; labelId?: string; children: ReactNode }) => (
    <div className={styles.row}>
        {htmlFor ? <label className={styles.label} htmlFor={htmlFor}>{label}</label> : <span className={styles.label} id={labelId}>{label}</span>}
        <div className={styles.control}>{children}</div>
    </div>
);

export function BookingForm({ form }: { form: BookingFormState }) {
    const id = useId();
    const navigate = useNavigate();
    const reasonRef = useRef<HTMLDivElement>(null);
    const emergencyRef = useRef<HTMLDivElement>(null);
    const [allDays, setAllDays] = useState(false);

    useEffect(() => {
        const focusReason = () => reasonRef.current?.querySelector('textarea')?.focus();
        window.addEventListener('cliniccare:focus-booking-reason', focusReason);
        return () => window.removeEventListener('cliniccare:focus-booking-reason', focusReason);
    }, []);
    useEffect(() => {
        if (form.blocked) emergencyRef.current?.scrollIntoView?.({ block: 'nearest' });
    }, [form.blocked]);

    const specialtyOptions = form.specialties.map(item => ({ value: item.id, label: item.specialtyName }));
    if (form.specialtyId && !specialtyOptions.some(option => option.value === form.specialtyId) && form.specialtyName)
        specialtyOptions.push({ value: Number(form.specialtyId), label: form.specialtyName });

    const selectedDayIndex = form.days.indexOf(form.slotDate);
    const shownDays = allDays || selectedDayIndex >= VISIBLE_DAYS ? form.days : form.days.slice(0, VISIBLE_DAYS);
    const daySlots = distinctTimes(form.slots.filter(slot => slot.slotDate === form.slotDate), form.slotId);
    const partSlots = form.dayPart ? daySlots.filter(slot => dayPartOf(slot.startTime) === form.dayPart) : daySlots;
    const timeGroups = groupSlots(partSlots.length ? partSlots : daySlots);
    const facilities = [...new Map(daySlots.filter(slot => slot.facilityName).map(slot => [slot.facilityName, slot])).values()];
    const reasonLength = form.reason.trim().length;
    const reasonProblem = reasonLength > 500 ? 'Lý do khám vượt quá 500 ký tự.' : reasonLength > 0 && reasonLength < 10 ? 'Lý do khám phải có tối thiểu 10 ký tự.' : undefined;

    const pending = <div className={styles.skeleton} role="status" aria-label="Đang tìm giờ trống"><Skeleton.Button active block /><Skeleton.Button active block /><Skeleton.Button active block /></div>;

    return <div className={styles.form}>
        {form.uncertainAttempt && <Alert role="status" type="warning" showIcon
            title="Lượt đặt lịch trước đó đang chưa rõ kết quả do gián đoạn kết nối"
            description={<>
                <p>Giữ nguyên thông tin và bấm xác nhận lại: hệ thống nhận đúng lượt cũ, không tạo lịch thứ hai. Bạn cũng có thể xem lại danh sách lịch hẹn trước.</p>
                <div className={styles.inlineActions}>
                    <Button onClick={() => navigate('/patient/appointments')}>Đối soát lịch hẹn đã tạo</Button>
                    <Button onClick={form.discardUncertain}>Hủy & bắt đầu lượt đặt lịch mới</Button>
                </div>
            </>} />}
        {form.earlierBooking && <Alert role="status" type="info" showIcon title={form.earlierBooking} />}
        {form.blocked && <EmergencyCard cardRef={emergencyRef} title={form.blocked.code === 'EMERGENCY' ? undefined : null}>
            <p>{form.blocked.message}</p><p>Lịch khám chưa được đặt.</p>
        </EmergencyCard>}

        <Row label="Khoa" htmlFor={`${id}-specialty`}>
            {form.specialtiesState === 'error' && <Alert type="warning" showIcon title="Không tải được danh sách chuyên khoa." action={<Button onClick={form.retrySpecialties}>Thử lại</Button>} />}
            {form.specialtiesState === 'ready' && form.specialties.length === 0 ? <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="Chưa có chuyên khoa để đặt lịch." />
                : <Select id={`${id}-specialty`} className={styles.select} size="large" showSearch={{ filterOption: matchesOption }} placeholder="Chọn khoa"
                    value={form.specialtyId || undefined} disabled={form.specialtiesState === 'loading'} options={specialtyOptions}
                    optionRender={option => { const Icon = specialtyIcon(String(option.label)); return <span className={styles.option}><Icon size={18} aria-hidden="true" />{option.label}</span>; }}
                    onChange={value => { setAllDays(false); form.selectSpecialty(Number(value)); }} />}
        </Row>

        <Row label="Bác sĩ" htmlFor={`${id}-doctor`}>
            {form.doctorsState === 'error' ? <InlineError title="Không tải được danh sách bác sĩ." message="Kiểm tra kết nối rồi thử lại." onRetry={form.retryDoctors} />
                : form.doctorsState === 'ready' && form.doctors.length === 0 ? <p className={styles.empty}>Chưa có bác sĩ thuộc chuyên khoa này. Bạn chọn khoa khác nhé.</p>
                    : <Select id={`${id}-doctor`} className={styles.select} size="large" showSearch={{ filterOption: matchesOption }}
                        disabled={form.doctorsState !== 'ready'} placeholder={form.specialtyId ? 'Đang tải danh sách bác sĩ' : 'Chọn khoa trước'}
                        value={form.doctorsState !== 'ready' ? undefined : form.anyDoctor ? ANY_DOCTOR : form.doctorId || undefined}
                        options={[{ value: ANY_DOCTOR as string | number, label: 'Bác sĩ nào cũng được' },
                            ...form.doctors.map(doctor => ({ value: doctor.id as string | number, label: formatDoctorName(doctor.academicTitle, doctor.fullName) }))]}
                        optionRender={option => {
                            const years = form.doctors.find(doctor => doctor.id === option.value)?.experienceYears;
                            return <span className={styles.option}>{option.label}{years ? <small>{years} năm kinh nghiệm</small> : null}</span>;
                        }}
                        onChange={value => { setAllDays(false); form.selectDoctor(value === ANY_DOCTOR ? null : Number(value)); }} />}
        </Row>

        <Row label="Ngày" labelId={`${id}-day`}>
            {form.closedDayNotice && <Alert type="warning" showIcon title={form.closedDayNotice} />}
            {form.notice && <p className={styles.notice} role="status">{form.notice}</p>}
            {form.slotsState === 'loading' ? pending
                : form.slotsState === 'error' ? <InlineError title="Không tải được khung giờ khám." message="Kiểm tra kết nối rồi thử lại." onRetry={form.retrySlots} />
                    : form.slotsState === 'idle' ? <p className={styles.hint}>Chọn khoa để xem ngày còn chỗ.</p>
                        : <>
                            {form.days.length === 0 ? <p className={styles.empty}>{form.anyDoctor ? 'Khoa này' : 'Bác sĩ'} chưa có lịch trống trong khoảng ngày này.</p>
                                : <div className={styles.dayGrid} role="group" aria-labelledby={`${id}-day`}>{shownDays.map(day => <Button key={day} className={styles.choice}
                                    type={day === form.slotDate ? 'primary' : 'default'} aria-pressed={day === form.slotDate} onClick={() => form.selectDay(day)}>
                                    <span className={styles.day}><small>{weekday(day)}</small>{' '}<span>{formatDateOnly(day)}</span></span>
                                </Button>)}</div>}
                            <div className={styles.specificDateRow}>
                                <label htmlFor={`${id}-specific-date`} className={styles.specificDateLabel}>Chọn ngày khác</label>
                                <DateField
                                    id={`${id}-specific-date`}
                                    className={styles.specificDateInput}
                                    value={form.pickedDate}
                                    min={form.today}
                                    allowOutOfRange
                                    onChange={value => void form.selectSpecificDate(value)}
                                />
                            </div>
                            <div className={styles.links}>
                                {shownDays.length < form.days.length && <Button type="link" onClick={() => setAllDays(true)}>Xem thêm {form.days.length - shownDays.length} ngày</Button>}
                                {form.windowIndex > 0 && <Button type="link" onClick={() => { setAllDays(false); form.showEarlierDays(); }}>Xem ngày gần hơn</Button>}
                                {shownDays.length === form.days.length && form.windowIndex < 2 && <Button type="link" onClick={() => { setAllDays(false); form.showLaterDays(); }}>Xem ngày xa hơn</Button>}
                            </div>
                        </>}
        </Row>

        <Row label="Giờ" labelId={`${id}-time`}>
            {form.slotsState === 'loading' ? pending : timeGroups.length === 0 ? <p className={styles.hint}>Chọn ngày để xem giờ còn trống.</p> : <>
                {timeGroups.map(group => <div key={group.key} className={styles.timeGroup} role="group" aria-label={`Giờ khám buổi ${dayPartLabel(group.part).toLowerCase()}`}>
                    <small>{dayPartLabel(group.part)}{facilities.length > 1 && group.facilityName ? ` · ${group.facilityName}` : ''}</small>
                    <div className={styles.slotGrid}>{group.slots.map(slot => <Button key={slot.slotId} className={styles.choice}
                        type={slot.slotId === form.slotId ? 'primary' : 'default'} aria-pressed={slot.slotId === form.slotId} onClick={() => form.selectSlot(slot)}>{slot.startTime.slice(0, 5)}</Button>)}</div>
                </div>)}
                {partSlots.length > 0 && partSlots.length < daySlots.length && <Button type="link" className={styles.more} onClick={form.showAllTimes}>Xem mọi giờ trong ngày</Button>}
                {facilities.length === 1 && <p className={styles.facility}><MapPin size={16} aria-hidden="true" /><span>{facilities[0].facilityName}{facilities[0].facilityAddress ? ` · ${facilities[0].facilityAddress}` : ''}</span></p>}
            </>}
        </Row>

        <Row label="Lý do khám" htmlFor="reason">
            <div ref={reasonRef} className={styles.reason}>
                <Input.TextArea id="reason" value={form.reason} rows={3} placeholder="Ví dụ: Đau đầu kéo dài 3 ngày, ho và sốt nhẹ"
                    status={reasonProblem ? 'error' : undefined} aria-invalid={Boolean(reasonProblem)} aria-describedby={`${id}-reason-help`}
                    onChange={event => form.changeReason(event.target.value)} />
                <p id={`${id}-reason-help`} className={reasonProblem ? styles.problem : styles.hint}>
                    <span>{reasonProblem ?? 'Từ 10 đến 500 ký tự.'}</span><span>{reasonLength}/500 ký tự</span>
                </p>
                {!form.reason.trim() && <div className={styles.presets}>{reasonPresets.map(preset => <Button key={preset} size="small" onClick={() => form.changeReason(preset)}>{preset}</Button>)}</div>}
            </div>
        </Row>
    </div>;
}
