export interface PublicImage {
    src: string;
    alt: string;
}

const specialtyImages = [
    [['tim mạch'], 'tim-mach', 'Dây điện cực đặt trên giấy ghi điện tim'],
    [['mắt', 'nhãn'], 'nhan-khoa', 'Bác sĩ soi mắt cho một bé gái bằng đèn khe'],
    [['nhi'], 'nhi-khoa', 'Bác sĩ nghe phổi cho một bé gái'],
    [['thần kinh'], 'than-kinh', 'Bác sĩ đọc phim chụp sọ não'],
    [['xương', 'khớp'], 'co-xuong-khop', 'Bàn tay bác sĩ kiểm tra khớp gối'],
    [['tai', 'mũi', 'họng'], 'tai-mui-hong', 'Bác sĩ cầm đèn soi tai cho người bệnh'],
    [['da liễu'], 'da-lieu', 'Bác sĩ soi da bằng kính phóng đại'],
    [['tiêu hóa'], 'tieu-hoa', 'Bác sĩ thao tác trên máy siêu âm bụng'],
    [['sản', 'phụ khoa'], 'san-phu-khoa', 'Đầu dò siêu âm trên bụng thai phụ'],
    [['nội tiết'], 'noi-tiet', 'Lấy máu đầu ngón tay để đo đường huyết'],
    [['nội'], 'noi-tong-quat', 'Đo huyết áp cho người bệnh tại bàn khám'],
] as const;

const consultation: PublicImage = { src: '/images/quy-trinh/kham-benh.webp', alt: 'Bác sĩ trao đổi với người bệnh' };

export function specialtyImage(name: string): PublicImage {
    const normalized = name.toLocaleLowerCase('vi-VN');
    const match = specialtyImages.find(([keywords]) => keywords.some(keyword => normalized.includes(keyword)));
    return match ? { src: `/images/chuyen-khoa/${match[1]}.webp`, alt: match[2] } : consultation;
}
