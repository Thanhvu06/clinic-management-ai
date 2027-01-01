import { locationImage } from './locationImages';
import styles from './LocationPhoto.module.css';

export function LocationPhoto({ locationId, className, lazy }: { locationId: number; className: string; lazy?: boolean }) {
    const image = locationImage(locationId);
    return <figure className={styles.figure}>
        <img className={className} src={image.src} alt={image.alt} width={1200} height={800} loading={lazy ? 'lazy' : undefined} />
        <figcaption className={styles.caption}>Ảnh minh họa</figcaption>
    </figure>;
}
