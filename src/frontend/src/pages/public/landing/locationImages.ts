import type { PublicImage } from './specialtyImages';

const locationImages: PublicImage[] = [
    { src: '/images/co-so/quay-tiep-nhan.webp', alt: 'Quầy tiếp nhận' },
    { src: '/images/co-so/phong-cho.webp', alt: 'Phòng chờ sáng với quầy tiếp nhận và ghế ngồi' },
];

export const locationImage = (locationId: number): PublicImage => locationImages[Math.abs(locationId) % locationImages.length];
