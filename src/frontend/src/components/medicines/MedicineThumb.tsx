import { useState } from 'react';
import { Pill } from 'lucide-react';
import { medicineImageUrl } from '../../api/medicineApi';

interface MedicineThumbProps {
    name: string;
    imageUrl?: string | null;
}

export function MedicineThumb({ name, imageUrl }: MedicineThumbProps) {
    const [failedImage, setFailedImage] = useState<string | null>(null);
    const image = imageUrl ? medicineImageUrl(imageUrl) : null;
    if (!image || failedImage === image) {
        return <Pill size={36} strokeWidth={1} aria-hidden="true" data-testid="medicine-thumb-placeholder" />;
    }
    return <img src={image} alt={`Thuốc ${name}`} loading="lazy" width={240} height={240} onError={() => setFailedImage(image)} />;
}
