export interface HealthGuideSection {
    id: string;
    heading: string;
    paragraphs: string[];
    bullets?: string[];
}

export interface HealthGuideArticle {
    slug: string;
    title: string;
    summary: string;
    category: string;
    image: string;
    imageAlt: string;
    sourceDocs: string[];
    isEmergency?: boolean;
    sections: HealthGuideSection[];
}

export const HEALTH_GUIDE_DISCLAIMER = 'Thông tin tham khảo, không thay thế tư vấn của bác sĩ';

/**
 * Nội dung được biên soạn lại từ kho tài liệu trong
 * src/backend/ClinicManagement.Infrastructure/AI/Knowledge/Documents.
 */
export const HEALTH_GUIDES: readonly HealthGuideArticle[] = [
    {
        slug: 'di-kham-lan-dau-can-mang-theo-gi',
        title: 'Đi khám lần đầu cần mang theo gì',
        summary: 'Danh sách giấy tờ nhận diện, hồ sơ cũ, đơn thuốc đang dùng và lưu ý đến sớm trước buổi khám ngoại trú.',
        category: 'Chuẩn bị khám',
        image: '/images/quy-trinh/tiep-nhan.webp',
        imageAlt: 'Người bệnh làm thủ tục tại quầy tiếp nhận',
        sourceDocs: [
            'Giấy tờ và hồ sơ cần mang (bring-documents.md)',
            'Chuẩn bị trước khi khám (prepare-visit.md)',
        ],
        sections: [
            {
                id: 'giay-to-nhan-dien',
                heading: 'Giấy tờ nhận diện cần mang',
                paragraphs: [
                    'Khi đi khám, bạn cần mang CCCD hoặc giấy tờ tùy thân có ảnh để lễ tân đối chiếu tại quầy tiếp nhận.',
                    'Với trẻ em, mang giấy khai sinh hoặc CCCD của cha, mẹ hoặc người giám hộ, kèm sổ tiêm chủng nếu có. Người đi cùng trẻ em hoặc người cần hỗ trợ cũng nên mang giấy tờ nhận diện để đối chiếu khi được yêu cầu.',
                ],
                bullets: [
                    'Mang thông tin xác nhận lịch hẹn hoặc giấy hẹn tái khám.',
                    'Nếu thiếu giấy tờ, liên hệ lễ tân trước khi đi.',
                    'Đưa mã lịch hẹn và giấy tờ trực tiếp tại quầy, không gửi ảnh căn cước, số giấy tờ hay thông tin người bệnh vào khung chat.',
                ],
            },
            {
                id: 'ho-so-va-thuoc-dang-dung',
                heading: 'Hồ sơ cũ và danh sách thuốc đang dùng',
                paragraphs: [
                    'Mang theo kết quả xét nghiệm, đơn thuốc, phim chụp và hồ sơ khám cũ nếu có, sắp theo thứ tự ngày để bác sĩ dễ đối chiếu. Có thể chuẩn bị bản giấy hoặc bản điện tử đang có và hỏi lễ tân nếu cần định dạng riêng.',
                    'Kết quả cũ không luôn thay thế được chỉ định mới. Ngoài ra, hãy chuẩn bị danh sách thuốc đang dùng và tiền sử dị ứng.',
                ],
            },
            {
                id: 'truoc-buoi-kham',
                heading: 'Chuẩn bị trước buổi khám',
                paragraphs: [
                    'Nên đến sớm khoảng 15 phút để làm thủ tục tiếp nhận. Bạn có thể ghi sẵn triệu chứng bắt đầu khi nào, mức độ và các câu hỏi muốn trao đổi trực tiếp với bác sĩ.',
                    'Khám thông thường không cần nhịn ăn trừ khi được dặn. Mặc trang phục rộng, dễ cởi và thuận tiện thăm khám. Nếu có chỉ định xét nghiệm hay chẩn đoán hình ảnh, cần kiểm tra hướng dẫn nhịn ăn, uống nước riêng. Thuốc đang dùng cần hỏi bác sĩ trước, không tự bỏ thuốc.',
                    'Luôn làm theo chỉ định cụ thể của bác sĩ hoặc nhân viên nơi thực hiện nếu khác hướng dẫn chung này.',
                ],
            },
        ],
    },
    {
        slug: 'nhin-an-truoc-xet-nghiem-khi-nao-va-bao-lau',
        title: 'Nhịn ăn trước xét nghiệm: khi nào và bao lâu',
        summary: 'Mốc thời gian nhịn ăn cho xét nghiệm đường huyết lúc đói, mỡ máu, các xét nghiệm không cần nhịn và cách uống nước đúng.',
        category: 'Xét nghiệm',
        image: '/images/chuyen-khoa/noi-tiet.webp',
        imageAlt: 'Lấy mẫu máu xét nghiệm đường huyết tại phòng khám',
        sourceDocs: [
            'Chuẩn bị xét nghiệm và chẩn đoán hình ảnh (prepare-tests.md)',
            'Chuẩn bị trước khi khám (prepare-visit.md)',
        ],
        sections: [
            {
                id: 'khi-nao-can-nhin-an',
                heading: 'Những xét nghiệm cần nhịn ăn và mốc thời gian',
                paragraphs: [
                    'Khám thông thường không cần nhịn ăn trừ khi được dặn. Tuy nhiên, một số xét nghiệm máu có yêu cầu thời gian nhịn ăn riêng để đảm bảo kết quả chính xác:',
                ],
                bullets: [
                    'Xét nghiệm đường huyết lúc đói: nhịn ăn ít nhất 8 giờ trước khi lấy máu, được uống nước lọc; nên lấy máu buổi sáng. Nếu đã lỡ ăn khi được dặn nhịn, báo nhân viên trước khi lấy mẫu, không tự bỏ xét nghiệm.',
                    'Xét nghiệm mỡ máu: nhịn ăn 10–12 giờ trước khi lấy máu, được uống nước lọc.',
                    'Xét nghiệm chức năng gan (AST, ALT): tránh uống rượu bia 24 giờ trước khi xét nghiệm.',
                ],
            },
            {
                id: 'xet-nghiem-khong-can-nhin',
                heading: 'Xét nghiệm không cần nhịn ăn đặc biệt',
                paragraphs: [
                    'Không phải xét nghiệm máu nào cũng yêu cầu nhịn ăn trước khi lấy mẫu:',
                ],
                bullets: [
                    'Tổng phân tích tế bào máu ngoại vi: không cần nhịn ăn đặc biệt.',
                    'Xét nghiệm chức năng thận (Ure, Creatinin): uống đủ nước, sinh hoạt bình thường.',
                ],
            },
            {
                id: 'uong-nuoc-thuoc-va-lay-mau',
                heading: 'Uống nước, dùng thuốc và lấy mẫu nước tiểu',
                paragraphs: [
                    'Khi nhịn ăn trước xét nghiệm máu, bạn được uống nước lọc; tránh cà phê, trà, sữa, nước ngọt và rượu bia. Về thuốc đang dùng, cần hỏi bác sĩ trước khi xét nghiệm, không tự bỏ thuốc.',
                    'Với mẫu nước tiểu, nên lấy giữa dòng và ưu tiên buổi sáng: nhận cốc đựng mẫu, vệ sinh theo hướng dẫn, tiểu phần đầu vào bồn rồi hứng phần giữa dòng vào cốc, đậy nắp và giao nhân viên. Không chạm tay vào lòng cốc hay mặt trong nắp.',
                    'Làm theo chỉ định cụ thể của bác sĩ hoặc nhân viên nơi thực hiện nếu khác hướng dẫn này.',
                ],
            },
        ],
    },
    {
        slug: 'chuan-bi-truoc-khi-sieu-am-chup-x-quang',
        title: 'Chuẩn bị trước khi siêu âm, chụp X-quang',
        summary: 'Hướng dẫn nhịn ăn, uống nước, nhịn tiểu cho từng loại siêu âm và lưu ý tháo kim loại, báo thai kỳ khi chụp phim.',
        category: 'Cận lâm sàng',
        image: '/images/chuyen-khoa/tieu-hoa.webp',
        imageAlt: 'Bác sĩ thao tác trên máy siêu âm bụng',
        sourceDocs: [
            'Chuẩn bị xét nghiệm và chẩn đoán hình ảnh (prepare-tests.md)',
        ],
        sections: [
            {
                id: 'sieu-am-theo-vung',
                heading: 'Chuẩn bị cho từng loại siêu âm',
                paragraphs: [
                    'Mỗi kỹ thuật siêu âm có cách chuẩn bị khác nhau, không tự suy ra yêu cầu nhịn ăn cho mọi lần siêu âm:',
                ],
                bullets: [
                    'Siêu âm ổ bụng tổng quát: nhịn ăn ít nhất 6 giờ (thường 6–8 giờ); uống khoảng 0,5–1 lít nước lọc và nhịn tiểu khoảng 1 giờ trước khi siêu âm để quan sát bàng quang. Báo nhân viên nếu không thể nhịn ăn theo yêu cầu.',
                    'Siêu âm bàng quang và vùng chậu qua thành bụng: thường cần uống khoảng 0,5–1 lít nước lọc và nhịn tiểu trước khoảng 1 giờ để bàng quang đầy. Người được dặn hạn chế nước cần hỏi bác sĩ trước; không cố nhịn khi quá khó chịu. Siêu âm đầu dò có cách chuẩn bị khác.',
                    'Siêu âm tuyến giáp: không cần chuẩn bị trước.',
                    'Siêu âm Doppler tim màu: nghỉ ngơi 15 phút trước khi thực hiện.',
                    'Điện tâm đồ (ECG 12 chuyển đạo): nghỉ ngơi yên tĩnh 10 phút trước khi đo.',
                ],
            },
            {
                id: 'chup-x-quang-va-an-toan',
                heading: 'Lưu ý an toàn khi chụp X-quang',
                paragraphs: [
                    'Trước khi chụp X-quang ngực hoặc vùng khác, cần tháo bỏ trang sức và vật kim loại ở vùng ngực, cổ hoặc vùng chụp theo hướng dẫn của nhân viên.',
                    'Hãy báo ngay cho nhân viên nếu bạn đang có thai hoặc nghi có thai, có dị ứng hay thiết bị cấy ghép trước khi chụp phim. Chuẩn bị riêng tùy từng kỹ thuật, không tự suy ra yêu cầu nhịn ăn cho mọi lần chụp.',
                ],
            },
            {
                id: 'chup-cong-huong-tu-mri',
                heading: 'Lưu ý về vật kim loại trước chụp cộng hưởng từ (MRI)',
                paragraphs: [
                    'Trước chụp cộng hưởng từ (MRI), cần tháo toàn bộ vật kim loại mang trên người theo hướng dẫn.',
                    'Báo trước cho nhân viên nếu bạn có máy tạo nhịp, thiết bị cấy ghép hoặc mảnh kim loại trong người để được kiểm tra an toàn; không tự tháo thiết bị cấy ghép. Đồng thời báo rõ nếu có thai hoặc nghi có thai.',
                    'Làm theo chỉ định cụ thể của bác sĩ hoặc nhân viên nơi thực hiện nếu khác hướng dẫn này.',
                ],
            },
        ],
    },
    {
        slug: 'khi-nao-phai-goi-115-thay-vi-dat-lich',
        title: 'Khi nào phải gọi 115 thay vì đặt lịch',
        summary: 'Các dấu hiệu cảnh báo cần gọi 115 hoặc đến cấp cứu ngay thay vì chờ đặt lịch ngoại trú hay nhắn tin qua khung chat.',
        category: 'An toàn cấp cứu',
        image: '/images/chuyen-khoa/tim-mach.webp',
        imageAlt: 'Thiết bị đo điện tim phục vụ đánh giá tim mạch',
        sourceDocs: [
            'Khi nào cần đi cấp cứu (emergency.md)',
        ],
        isEmergency: true,
        sections: [
            {
                id: 'dau-hieu-can-cap-cuu',
                heading: 'Dấu hiệu cần hỗ trợ khẩn cấp ngay',
                paragraphs: [
                    'Nếu bạn hoặc người xung quanh xuất hiện bất kỳ dấu hiệu nào dưới đây, hãy gọi 115 hoặc đến cơ sở cấp cứu ngay lập tức:',
                ],
                bullets: [
                    'Đau ngực hoặc khó thở.',
                    'Yếu liệt nửa người, méo miệng hoặc nói khó.',
                    'Co giật, bất tỉnh hoặc chảy máu không cầm.',
                ],
            },
            {
                id: 'sot-kem-dau-hieu-nguy-hiem',
                heading: 'Sốt kèm dấu hiệu nguy hiểm',
                paragraphs: [
                    'Nếu sốt cao kèm cứng cổ hoặc lơ mơ, hoặc trẻ sốt co giật, hãy gọi 115 hoặc đến cơ sở cấp cứu ngay. Không chờ đặt lịch khám hay chờ phản hồi qua trò chuyện.',
                ],
            },
            {
                id: 'phong-kham-khong-thay-cap-cuu',
                heading: 'Phòng khám ngoại trú và khung chat không thay cấp cứu',
                paragraphs: [
                    'Phòng khám ngoại trú không thay thế dịch vụ cấp cứu. Đây là những dấu hiệu cần được đánh giá khẩn cấp, không phải chẩn đoán.',
                    'Khung chat không theo dõi liên tục, không điều phối xe cấp cứu và không xác nhận mức độ bệnh. Chỉ hỏi quy trình khám thông thường sau khi người bệnh đã được hỗ trợ an toàn.',
                    'Làm theo chỉ định cụ thể của bác sĩ hoặc nhân viên nơi thực hiện nếu khác hướng dẫn này.',
                ],
            },
        ],
    },
    {
        slug: 'dua-tre-nho-va-nguoi-lon-tuoi-di-kham',
        title: 'Đưa trẻ nhỏ và người lớn tuổi đi khám',
        summary: 'Lưu ý giấy tờ, người giám hộ, đồ dùng khi chờ cho trẻ em, hỗ trợ di chuyển cho người cao tuổi và khai báo thai kỳ.',
        category: 'Người đi cùng',
        image: '/images/chuyen-khoa/nhi-khoa.webp',
        imageAlt: 'Bác sĩ nghe phổi cho một bé gái tại phòng khám nhi',
        sourceDocs: [
            'Trẻ em, người cao tuổi và phụ nữ mang thai (supported-visitors.md)',
            'Giấy tờ và hồ sơ cần mang (bring-documents.md)',
        ],
        sections: [
            {
                id: 'tre-em-di-kham',
                heading: 'Đưa trẻ em đi khám',
                paragraphs: [
                    'Trẻ em dưới 18 tuổi cần có cha, mẹ hoặc người giám hộ đi cùng khi đến khám. Chuẩn bị giấy khai sinh hoặc CCCD của cha, mẹ hoặc người giám hộ, sổ tiêm chủng và hồ sơ khám cũ nếu có.',
                    'Trẻ nhỏ có thể mang theo đồ chơi, sữa và khăn để dùng trong lúc chờ; việc cho ăn uống vẫn cần tuân theo hướng dẫn chuẩn bị xét nghiệm nếu có chỉ định. Không tự áp dụng hướng dẫn nhịn ăn của người lớn cho trẻ; nếu cần hỗ trợ trong lúc chờ, hãy báo nhân viên.',
                ],
            },
            {
                id: 'nguoi-cao-tuoi',
                heading: 'Đưa người cao tuổi và người cần hỗ trợ đi khám',
                paragraphs: [
                    'Người cao tuổi nên có người đi cùng, mang toàn bộ thuốc đang dùng cùng danh sách thuốc, giấy tờ nhận diện và hồ sơ khám cũ để bác sĩ đối chiếu.',
                    'Khi đến nơi, báo trực tiếp cho lễ tân nếu cần hỗ trợ di chuyển. Khung chat không xác nhận xe lăn, dịch vụ đưa đón hay ưu tiên đã được đặt; vui lòng hỏi trực tiếp nhân viên về các hỗ trợ sẵn có.',
                ],
            },
            {
                id: 'phu-nu-mang-thai',
                heading: 'Lưu ý đối với phụ nữ mang thai',
                paragraphs: [
                    'Phụ nữ mang thai hoặc nghi có thai cần báo rõ tình trạng thai khi đăng ký khám và trước khi chụp chiếu, xét nghiệm hay thực hiện các kỹ thuật khác.',
                    'Mang theo hồ sơ thai kỳ đang có và thực hiện chuẩn bị riêng theo hướng dẫn của nhân viên. Khung chat không đánh giá sức khỏe thai kỳ hoặc chẩn đoán bệnh.',
                    'Làm theo chỉ định cụ thể của bác sĩ hoặc nhân viên nơi thực hiện nếu khác hướng dẫn này.',
                ],
            },
        ],
    },
    {
        slug: 'bao-ve-thong-tin-suc-khoe-khi-dung-tro-ly-ai',
        title: 'Bảo vệ thông tin sức khỏe khi dùng trợ lý AI',
        summary: 'Những thông tin không nên nhập vào khung chat, cách bảo vệ tài khoản trên máy dùng chung và cơ chế che định danh.',
        category: 'Bảo mật dữ liệu',
        image: '/images/quy-trinh/dat-lich.webp',
        imageAlt: 'Người bệnh thao tác đặt lịch khám trên điện thoại tại nhà',
        sourceDocs: [
            'Bảo mật dữ liệu cá nhân (privacy.md)',
            'Tài khoản và đăng nhập website (accounts.md)',
        ],
        sections: [
            {
                id: 'thong-tin-khong-gui-vao-chat',
                heading: 'Những thông tin không gửi vào khung chat',
                paragraphs: [
                    'Không gửi họ tên kèm hồ sơ y tế, số điện thoại, email, số căn cước, địa chỉ, mật khẩu hay dữ liệu bệnh nhân vào khung chat. Chỉ hỏi các hướng dẫn công khai và thông tin chung về quy trình khám.',
                    'Khi cần cập nhật thông tin cá nhân, hãy đăng nhập, mở mục Hồ sơ cá nhân, chỉnh sửa các trường được phép rồi bấm Lưu thay đổi. Nếu cần hỗ trợ chỉnh sửa định danh, trao đổi trực tiếp với nhân viên tại cơ sở thay vì nhờ chat.',
                ],
            },
            {
                id: 'quyen-rieng-tu-tai-khoan',
                heading: 'Quyền riêng tư và dùng tài khoản an toàn',
                paragraphs: [
                    'Website kiểm tra quyền truy cập ở từng mục: người bệnh chỉ xem được hồ sơ, lịch hẹn, hóa đơn và kết quả của chính mình, không xem được dữ liệu người khác bằng cách đổi mã đường dẫn.',
                ],
                bullets: [
                    'Không chia sẻ tài khoản, mật khẩu hay mã xác thực cho người thân hoặc người lạ đăng nhập hộ.',
                    'Trên thiết bị dùng chung, mở menu tài khoản, bấm Đăng xuất và kiểm tra đã quay về trang đăng nhập.',
                    'Nếu nghi ngờ tài khoản bị sử dụng trái phép hoặc cần hỏi cách hỗ trợ người phụ thuộc, liên hệ trực tiếp cơ sở.',
                ],
            },
            {
                id: 'che-dinh-danh-va-thac-mac-bao-mat',
                heading: 'Cách hệ thống xử lý câu hỏi và thắc mắc bảo mật',
                paragraphs: [
                    'Tính năng hỏi đáp quy trình dùng kho tài liệu công khai của phòng khám. Trước khi gửi câu hỏi cho mô hình cục bộ, hệ thống che thông tin định danh, thông tin liên hệ, mã hồ sơ và tên được giới thiệu.',
                    'Lịch sử chat, hồ sơ khám và thông tin tài khoản không được gửi vào mô hình RAG. Khi cần yêu cầu xóa dữ liệu hoặc báo sự cố bảo mật, hãy liên hệ trực tiếp cơ sở và không gửi lại dữ liệu nhạy cảm qua chat.',
                    'Làm theo chỉ định cụ thể của bác sĩ hoặc nhân viên nơi thực hiện nếu khác hướng dẫn này.',
                ],
            },
        ],
    },
];

export function getHealthGuideBySlug(slug?: string): HealthGuideArticle | undefined {
    if (!slug) return undefined;
    return HEALTH_GUIDES.find(item => item.slug === slug);
}
