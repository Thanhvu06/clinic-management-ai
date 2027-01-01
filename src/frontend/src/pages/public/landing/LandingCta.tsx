import { Button } from 'antd';
import { LinkButton } from '../../../components/common/LinkButton';
import shared from './LandingSections.module.css';
import styles from './LandingCta.module.css';

export function LandingCta({ onLookup }: { onLookup: () => void }) {
    return <section className={styles.strip} aria-labelledby="landing-cta-title">
        <div className={shared.container}>
            <div className={styles.panel}>
                <div>
                    <h2 id="landing-cta-title">Đặt lịch hoặc xem lại lịch đã đặt</h2>
                    <p>Chọn giờ khám còn trống, hoặc nhập mã lịch hẹn để xem trạng thái.</p>
                </div>
                <div className={styles.actions}>
                    <LinkButton type="primary" size="large" to="/patient/book">Đặt lịch khám</LinkButton>
                    <Button size="large" onClick={onLookup}>Tra cứu lịch hẹn</Button>
                </div>
            </div>
        </div>
    </section>;
}
