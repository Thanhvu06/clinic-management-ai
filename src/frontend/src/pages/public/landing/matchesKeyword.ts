const words = (text: string) => ` ${text.normalize('NFC').toLocaleLowerCase('vi-VN').split(/[^\p{L}\p{N}]+/u).filter(Boolean).join(' ')} `;

export function matchesKeyword(name: string, keywords: readonly string[]): boolean {
    const normalized = words(name);
    return keywords.some(keyword => normalized.includes(words(keyword)));
}
