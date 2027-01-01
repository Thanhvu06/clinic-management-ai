import { normalizeTypedText } from '../copilot/typedIntentText';

export const sameName = (a?: string, b?: string): boolean => Boolean(a && b) && normalizeTypedText(a!) === normalizeTypedText(b!);

const holds = (text: string, phrase: string) => phrase.length > 0 && ` ${text} `.includes(` ${phrase} `);
const DOCTOR_TITLE = /\b(?:bac si|bac sy|bs|bsi)\b/;

export const namesDoctor = (text?: string): boolean => DOCTOR_TITLE.test(normalizeTypedText(text ?? '')) && !/\bbac si nao\b/.test(normalizeTypedText(text ?? ''));

/** The one specialty named in the sentence; none when two are named. */
export function specialtyIn<T extends { specialtyName: string }>(text: string | undefined, specialties: T[]): T | undefined {
    if (!text) return undefined;
    const sentence = normalizeTypedText(text);
    const found = specialties.filter(item => {
        const name = normalizeTypedText(item.specialtyName);
        const core = name.replace(/^khoa /, '').replace(/ khoa$/, '');
        return holds(sentence, name) || holds(sentence, `khoa ${core}`) || core.includes(' ') && holds(sentence, core) || holds(sentence, `kham ${core}`);
    });
    return found.length === 1 ? found[0] : undefined;
}

/** A doctor named in full, or by given name right after the title when only one doctor has it. */
export function doctorIn<T extends { fullName: string }>(text: string | undefined, doctors: T[]): T | undefined {
    if (!text || !namesDoctor(text)) return undefined;
    const sentence = normalizeTypedText(text);
    const nameOf = (doctor: T) => normalizeTypedText(doctor.fullName);
    const full = doctors.filter(doctor => holds(sentence, nameOf(doctor)));
    if (full.length === 1) return full[0];
    const after = sentence.split(DOCTOR_TITLE).at(-1)?.trim() ?? '';
    const given = doctors.filter(doctor => after === nameOf(doctor).split(' ').at(-1) || after.startsWith(`${nameOf(doctor).split(' ').at(-1)} `));
    return given.length === 1 ? given[0] : undefined;
}
