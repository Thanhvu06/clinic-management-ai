import { useState } from 'react';
import { Button, Collapse } from 'antd';
import { Reveal } from '../../../components/public/motion/Reveal';
import shared from './LandingSections.module.css';
import styles from './LandingFaq.module.css';

export function LandingFaq() {
    const [openFaq, setOpenFaq] = useState<string | undefined>('0');

    return (
        <section className={`${shared.section} ${shared.bandTint}`} aria-labelledby="landing-faq-title">
            <div className={`${shared.container} ${styles.layout}`}>
                <Reveal direction="down" className={styles.introCol}>
                    <h2 id="landing-faq-title">Câu hỏi thường gặp</h2>
                    <p className={styles.introText}>
                        Những điều người bệnh thường hỏi trước khi đặt lịch, đến khám và xem lại kết quả.
                    </p>
                </Reveal>
                <Reveal direction="up" className={styles.faqContainer}>
                    <Collapse
                        accordion
                        collapsible="icon"
                        activeKey={openFaq ? [openFaq] : []}
                        onChange={keys => setOpenFaq(Array.isArray(keys) ? keys[0] : keys)}
                        items={faqItems.map((item, idx) => ({
                            key: String(idx),
                            label: (
                                <Button
                                    type="text"
                                    className={styles.faqQuestion}
                                    aria-expanded={openFaq === String(idx)}
                                    onClick={() => setOpenFaq(openFaq === String(idx) ? undefined : String(idx))}
                                >
                                    {item.question}
                                </Button>
                            ),
                            children: <p className={styles.faqAnswer}>{item.answer}</p>,
                        }))}
                    />
                </Reveal>
                <p className={styles.credit}><span>Ảnh minh họa: Unsplash</span>, Pexels. Người trong ảnh không phải bác sĩ của phòng khám.</p>
            </div>
        </section>
    );
}

const faqItems = [
    {
        question: 'Tôi cần chuẩn bị gì khi đến khám theo lịch hẹn?',
        answer: 'Bạn đến trước giờ hẹn 10–15 phút và đọc mã lịch hẹn (ví dụ LH0001) hoặc số điện thoại tại quầy lễ tân để làm thủ tục.'
    },
    {
        question: 'Trợ lý AI dùng để làm gì?',
        answer: 'Trợ lý AI đọc mô tả triệu chứng của bạn và gợi ý chuyên khoa có trong danh mục của phòng khám. Trợ lý không chẩn đoán và không kê đơn; bác sĩ là người khám và kết luận.'
    },
    {
        question: 'Tôi có thể đổi hoặc hủy lịch hẹn không?',
        answer: 'Có. Vào mục Lịch hẹn của tôi để gửi yêu cầu đổi giờ hoặc hủy lịch. Lễ tân sẽ duyệt yêu cầu và báo lại cho bạn.'
    },
    {
        question: 'Mỗi lượt khám kéo dài bao lâu?',
        answer: 'Mỗi khung giờ đặt lịch dài 30 phút.'
    },
    {
        question: 'Tôi xem đơn thuốc và kết quả khám ở đâu?',
        answer: 'Sau khi khám xong, đơn thuốc nằm ở mục Đơn thuốc của tôi, kết quả xét nghiệm nằm ở mục Kết quả cận lâm sàng. Bạn có thể in đơn thuốc từ trang này.'
    },
    {
        question: 'Khám gói sức khỏe cần chuẩn bị gì?',
        answer: 'Nếu gói có xét nghiệm đường huyết lúc đói, nhịn ăn ít nhất 8 giờ; có xét nghiệm mỡ máu, nhịn ăn 10–12 giờ trước khi lấy máu. Được uống nước lọc. Làm theo hướng dẫn cụ thể của phòng khám. Mang theo kết quả khám và đơn thuốc đang dùng nếu có.'
    }
];
