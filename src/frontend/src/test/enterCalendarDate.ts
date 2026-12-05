import { fireEvent } from '@testing-library/react';

export function enterCalendarDate(input: Element, iso: string) {
    fireEvent.focus(input);
    fireEvent.change(input, {target: {value: iso.split('-').reverse().join('/')}});
    fireEvent.keyDown(input, {key: 'Enter', code: 'Enter'});
    fireEvent.blur(input);
}
