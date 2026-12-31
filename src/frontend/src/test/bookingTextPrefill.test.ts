import { describe, expect, it } from 'vitest';
import { doctorIn, namesDoctor, specialtyIn } from '../components/booking/bookingMention';
import { bookingRequestFromSearch } from '../components/booking/bookingRequest';
import { bookingPrefillFromText } from '../components/booking/bookingTextPrefill';

// Thursday
const today = '2026-12-31';

describe('Day and part of day named in a booking sentence', () => {
    it.each([
        ['đặt lịch khám da liễu sáng thứ 3', '2027-01-05', 'morning'],
        ['dat lich kham chieu mai', '2027-01-01', 'afternoon'],
        ['đặt khám hôm nay', '2026-12-31', undefined],
        ['đặt khám ngày kia buổi chiều', '2027-01-02', 'afternoon'],
        ['đặt lịch thứ năm', '2027-01-07', undefined],
        ['đặt lịch thứ hai tuần sau', '2027-01-04', undefined],
        ['đặt lịch cuối tuần', '2027-01-02', undefined],
        ['đặt lịch khám ngày 05/01', '2027-01-05', undefined],
        ['đặt lịch khám ngày 5 tháng 1 năm 2027', '2027-01-05', undefined],
        ['đặt lịch ngày 12/01/2027 lúc 9h', '2027-01-12', 'morning'],
        ['đặt lịch ngày 4', '2027-01-04', undefined],
        ['đặt lịch khám tối mai', '2027-01-01', 'evening'],
    ])('%s', (text, slotDate, dayPart) => {
        expect(bookingPrefillFromText(text, today)).toMatchObject({ slotDate, dayPart });
    });

    it.each([
        'tôi muốn đặt lịch khám', 'đặt khám với bác sĩ Mai', 'đặt lịch từ 8-10', 'đặt lịch ngày 31/02/2027', 'đặt lịch ngày 20/11/2026'
    ])('invents no day for "%s"', text => {
        expect(bookingPrefillFromText(text, today).slotDate).toBeUndefined();
    });

    it('reads unaccented "toi" as the speaker, not the evening', () => {
        expect(bookingPrefillFromText('toi muon dat lich', today).dayPart).toBeUndefined();
    });
});

describe('Specialty and doctor named in a booking sentence', () => {
    const specialties = ['Nội tổng quát', 'Nhi khoa', 'Da liễu', 'Tim mạch', 'Nội tiết'].map((specialtyName, id) => ({ id, specialtyName }));
    const doctors = [{ id: 1, fullName: 'Nguyễn Minh Khải' }, { id: 2, fullName: 'Trần Thu Hà' }, { id: 3, fullName: 'Lê Thị Hà' }];

    it.each([['đặt lịch khám da liễu sáng thứ 3', 'Da liễu'], ['dat kham nhi chieu mai', 'Nhi khoa'], ['đặt khám khoa nội tiết', 'Nội tiết']])('%s', (text, name) => {
        expect(specialtyIn(text, specialties)?.specialtyName).toBe(name);
    });
    it('does not guess when no or several specialties are named', () => {
        expect(specialtyIn('đặt lịch khám', specialties)).toBeUndefined();
        expect(specialtyIn('khám da liễu hay tim mạch', specialties)).toBeUndefined();
    });
    it('matches a doctor by full name or by a given name only one doctor has', () => {
        expect(doctorIn('đặt lịch bác sĩ Khải sáng thứ 3', doctors)?.id).toBe(1);
        expect(doctorIn('đặt lịch bs Trần Thu Hà', doctors)?.id).toBe(2);
        expect(doctorIn('đặt lịch bác sĩ Hà', doctors)).toBeUndefined();
        expect(namesDoctor('bác sĩ nào cũng được')).toBe(false);
    });
});

it('reads only well-formed identifiers and dates from a booking link', () => {
    expect(bookingRequestFromSearch('?specialtyId=4&doctorId=2&slotId=9&date=2027-01-05')).toEqual({ specialtyId: 4, doctorId: 2, slotId: 9, slotDate: '2027-01-05' });
    expect(bookingRequestFromSearch('?specialtyId=abc&doctorId=-1&slotId=1.5&date=05/01/2027')).toEqual({});
});
