export const MIN_PACKAGE_PRICE = 0.01;
export const MAX_PACKAGE_PRICE = 1_000_000_000;

export const getPackageFormError = (price: number | null | undefined, services: string[]): string => {
    if (price === null || price === undefined || !Number.isFinite(price) || price < MIN_PACKAGE_PRICE)
        return 'Giá gói khám phải lớn hơn 0 (tối thiểu 0,01 VNĐ).';
    if (price > MAX_PACKAGE_PRICE) return 'Giá gói khám tối đa 1.000.000.000 VNĐ.';
    if (!services.some(service => service.trim().length > 0)) return 'Gói khám phải có ít nhất 1 dịch vụ bao gồm.';
    return '';
};
