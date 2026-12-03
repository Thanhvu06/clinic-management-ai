using ClinicManagement.Application.AI.Tools;

namespace ClinicManagement.Infrastructure.AI.Semantic;

internal static partial class ClinicSemanticExamples
{
    private const string PublicClinic = "Tìm thông tin công khai về cơ sở khám|Tôi cần danh mục chuyên khoa của phòng khám|Xin hướng dẫn liên hệ cơ sở y tế|Danh sách dịch vụ phòng khám công bố|Tra địa chỉ và giờ hoạt động từng cơ sở";

    private static ClinicSemanticRoute[] Reception() =>
    [
        R("get_today_appointments", "Quầy mình có những lịch nào trong ngày|Các cuộc hẹn tới quầy kể từ sáng nay|Ai đăng ký tới khám trong hôm nay|Cho xem phiếu hẹn của ngày hiện tại|Các khung có người đặt ở quầy hôm nay"),
        R("get_upcoming_appointments", "Sắp tới quầy có những ai đã giữ chỗ|Kiểm tra danh sách người sẽ đến những hôm sau|Lịch đã ghi tên cho bảy ngày tới|Những phiếu hẹn sắp đến hạn ở quầy|Các cuộc hẹn từ mai trở đi của lễ tân"),
        R("list_appointments_by_date", "Những ai đã hẹn mà chưa xuất hiện tại quầy|Đếm các phiếu vẫn đợi duyệt tuần này|Ca đã đồng ý giờ nhưng chưa tới tiếp nhận|Khách đặt hẹn vắng mặt vào chiều thứ ba|Thứ sáu có những lượt đã được xác nhận nào"),
        R("find_patient_appointments", "Rà các phiếu hẹn đứng tên bệnh nhân Nguyễn Mai|Người tên Trần Hương đã đăng ký buổi nào|Các lần đặt chỗ của khách có mã BN0102|Tìm lần hẹn của bệnh nhân Tô Anh bằng tên|Kiểm tra danh sách buổi khám đã giữ của anh Sơn"),
        R("list_available_slots", "Ngày mai bên quầy còn chỗ chen vào không|Tìm một giờ chưa ai giữ cho chuyên khoa mắt|Khoa da chiều thứ tư còn suất nào nhận khách|Các khung chưa có người đăng ký trong thứ sáu|Còn giờ rảnh cho khách đặt hẹn ở khoa nhi"),
        R("search_patients", "Rà thông tin hành chính của người tên Trần Ngọc|Tìm hồ sơ quầy của khách Ngô Trúc|Cho lễ tân tìm người đăng ký tên Bùi Mai|Đối chiếu bệnh nhân bằng tên trên hồ sơ|Tra hồ sơ định danh có mã BN0602"),
        R("lookup_appointment", "Chi tiết của phiếu hẹn LH0123 ở quầy|Ai đã giữ giờ mang mã LH0456|Coi giúp lượt mang số LH0601|Phiếu LH4040 thuộc người nào|Đối chiếu mã biên nhận lịch LH0789"),
        R("get_queue", "Ở quầy đang có ai ngồi chờ|Danh sách đã tới cửa và đang xếp lượt|Những số thứ tự chưa vào khám|Ai đã được lễ tân gọi số chờ|Xem tình hình người đợi trong sảnh"),
        R("get_pending_change_requests", "Đơn xin chuyển ngày khám nào chưa giải quyết|Các yêu cầu bỏ hẹn đang đợi quầy trả lời|Còn phiếu đề xuất sửa lịch nào chưa duyệt|Khách nào xin dời lịch mà quầy chưa xử lý|Tổng các đề nghị hủy giờ đang đợi quyết định"),
        R("get_unpaid_invoices", "Còn phiếu thu nào đang đợi nhận tiền tại quầy|Những chứng từ nào khách chưa nộp tiền|Xem các hóa đơn đang chờ khách đóng|Rà công nợ chưa thu của các lượt khám|Các khoản phải thu nào chưa được khách trả"),
        R("get_pending_payments", "Danh sách thu ngân cần thu tiền ở cơ sở này|Các khoản quầy thu ngân đang treo|Những khoản tiền chưa được thu tại cơ sở được giao|Cơ sở mình còn giao dịch thanh toán chờ xử lý nào|Các phiếu viện phí chưa thanh toán trong cơ sở của tôi"),
        Staff(AiActorRole.Receptionist, "clinic.search_knowledge", PublicClinic),
    ];

    private static ClinicSemanticRoute[] Doctor() =>
    [
        D("list_cases_by_date", "Hôm nay tôi được giao gặp những người nào|Cho xem danh sách ca ngày mai của tôi|Những ai có tên trong buổi khám của tôi thứ sáu|Trong ca sáng nay tôi phụ trách bao nhiêu bệnh nhân|Tôi có những người bệnh nào cần thăm khám vào chiều nay"),
        D("get_my_queue", "Ai đang ngồi chờ đến lượt gặp tôi|Xem các số thứ tự chờ ở bàn của tôi|Danh sách người đã check in chỗ tôi|Tình hình hàng chờ khám tại bàn tôi|Những ca chờ tới lượt trong phòng khám của tôi"),
        D("get_my_appointments_today", "Cho xem giờ đã hẹn với riêng tôi hôm nay|Lịch đặt chỗ gặp tôi từ sáng đến chiều nay|Các khách đặt giờ vào lịch tôi ngày hiện tại|Khi nào người đã hẹn tới gặp tôi trong hôm nay|Mở lịch hẹn cá nhân của bác sĩ trong ngày"),
        D("get_next_patient", "Đến phiên ai vào bàn khám tôi kế tiếp|Bây giờ tôi nên gọi số nào|Tên người ở đầu hàng chờ khám của tôi|Trong phòng tôi, ca kế tiếp là ai|Cho biết người sắp vào lượt khám của mình"),
        D("find_patient_history", "Cho xem những lần mình đã khám bệnh nhân Bùi An|Rà lịch sử đã điều trị của người tên Đỗ Hạ|Tìm các lượt đã khám bệnh nhân Phan Đăng|Bệnh nhân Hoàng Huy đã tới tôi những lần nào|Tóm lược các lần gặp người bệnh Trần Mai từ hồ sơ"),
        D("patient_allergies", "Hồ sơ bệnh nhân Hà Linh có lưu thuốc gây phản ứng nào|Người bệnh Tạ Lý kỵ dược chất gì|Bệnh nhân Bùi Phương đã khai mẫn cảm với thuốc nào|Cho xem các thuốc từng gây dị ứng của bệnh nhân Võ An|Bệnh nhân Phan Hải có tiền sử phản ứng bất lợi với thuốc gì"),
        D("period_stats", "Bệnh nào tôi hay ghi trong cột kết luận tuần này|Chẩn đoán gặp nhiều nhất của tôi tháng vừa qua|Tôi thường ghi bệnh gì cho các ca do tôi khám|Thống kê nhóm bệnh tôi đã kết luận trong quý|Tần suất các chẩn đoán theo hồ sơ tôi phụ trách"),
        D("summarize_open_case", "Gói gọn thông tin lâm sàng của ca đang mở|Tóm lược hồ sơ đang ở trước mặt tôi|Tổng hợp ca đang khám trong bàn làm việc|Đọc những điểm chính của lần khám hiện tại|Cho bản tóm tắt ca tôi đang tiếp nhận"),
        D("summarize_case_by_code", "Mở bản tổng hợp bệnh án mang số LK0051|Tóm lược hồ sơ có định danh LH0900|Tổng hợp ca mang mã LK0503 tôi phụ trách|Xin bản tóm tắt bệnh nhân mã BN0990|Ca LK0882 có nội dung khám chính nào"),
        D("case_reason", "Lý do vào khám của ca LK0165 là gì|Người trong lịch LH0352 khai triệu chứng gì|Chẩn đoán ca tôi nhận mã LK0391|Vì sao ca có mã LH0722 đăng ký khám|Đọc lý do và kết luận lượt LK0088"),
        D("get_patient_summary", "Mở thông tin tóm tắt người bệnh của lần khám này|Những nội dung chính đã ghi cho ca đang xem|Chứng trạng và chẩn đoán trong hồ sơ đang mở|Đọc bệnh án người tôi đang khám|Xem tổng quan hồ sơ điều trị ca hiện tại"),
        D("get_diagnostic_orders", "Ca đang mở đã chỉ định thực hiện những dịch vụ gì|Xem các chỉ định xét nghiệm của ca hiện tại|Có yêu cầu chụp chiếu nào đã gửi từ bàn khám tôi|Đối chiếu các phiếu cận lâm sàng của lần khám này|Người đang khám được gửi đi làm xét nghiệm nào"),
        D("get_prescription_status", "Các phiếu thuốc của ca đang khám đã phát hành chưa|Xem tình trạng cấp thuốc cho người đang mở hồ sơ|Đơn của ca này đã chuyển qua quầy dược chưa|Dược phẩm trong hồ sơ này đã phát chưa|Tra tiến độ xử lý phiếu kê của ca đang khám"),
        Staff(AiActorRole.Doctor, "clinic.search_knowledge", PublicClinic),
    ];

    private static ClinicSemanticRoute[] Admin() =>
    [
        A("count_appointments", "Tổng số lượt đặt trước của cả hệ thống ngày mai|Đếm các phiếu hẹn được ghi nhận trong tuần sau|Toàn phòng khám có mấy suất đã được đặt trong kỳ|Tổng số lịch đã đăng ký theo tháng là bao nhiêu|Tổng hợp số cuộc hẹn phát sinh trong khoảng ngày"),
        A("compare_overview", "So sánh tình hình chung của hai kỳ|Báo cáo hoạt động tháng hiện tại bên cạnh tháng trước|Đối chiếu các chỉ số tổng quát theo tuần|Mở bức tranh tổng hợp vận hành tháng này và kỳ cũ|Tổng hợp số liệu khám và lịch theo kỳ liền kề"),
        A("compare_revenue", "Tiền thu quý này thay đổi ra sao so với quý trước|Đặt doanh thu của hai tháng cạnh nhau|Đối chiếu tiền thu tuần này với tuần rồi|Mức tăng giảm doanh thu giữa hai giai đoạn|So số tiền đã thu của kỳ hiện tại với kỳ liền trước"),
        A("list_open_visits", "Còn những lượt khám nào vẫn mở trong hệ thống|Chưa đóng bao nhiêu ca đang xử lý|Đếm lượt khám đã vào luồng nhưng chưa hoàn tất|Liệt kê các ca còn chuyển qua những bước xử lý|Cho xem số lượt chưa kết thúc ở từng khoa"),
        A("revenue_by_department", "Tách phần tiền thu theo từng chuyên khoa|Đóng góp vào nguồn thu của từng khoa là bao nhiêu|Tổng các khoản thu chia theo khoa chuyên môn|Khoa nào góp tiền nhiều nhất tuần này|Mở doanh số theo các nhóm khoa của cơ sở"),
        A("analyze_no_shows", "Tỷ lệ khách bỏ hẹn phân bố ra sao|Khoa nào có nhiều người không đến theo lịch|Thống kê vắng hẹn theo buổi trong ngày|Khung nào hay có khách đặt rồi bỏ|So tình hình vắng khám giữa các khoa"),
        A("unanswered_questions", "Những câu nào trợ lý không đáp được gần đây|Xem nhóm câu hỏi bot thường không hiểu|Tổng hợp yêu cầu mà copilot trả lời chưa được|Chủ đề nào chatbot hay gặp lỗi trả lời|Gom các vướng mắc hỗ trợ hội thoại trong tuần"),
        A("operational_suggestions", "Số liệu tuần này chỉ ra chỗ nào cần cải thiện|Có điểm nghẽn vận hành nào đáng chú ý|Gợi ý cải thiện hoạt động khám theo dữ liệu|Ưu tiên nào giúp phòng khám vận hành tốt hơn|Báo cáo ngắn về việc cần cải thiện trong tháng"),
        A("get_revenue_report", "Cho tôi tổng tiền thu của toàn phòng khám hôm nay|Cộng tiền các giao dịch thành công hôm qua|Tổng số tiền đã thu theo ngày được bao nhiêu|Mở báo cáo số dư thu từ các khoản thành công|Tổng doanh số thu thực tế trong tháng hiện tại"),
        A("get_revenue_summary", "Xem nhanh chỉ số doanh thu trong tuần|Cho bản rút gọn của các khoản thu gần đây|Tóm tắt tình hình giao dịch thu phí tháng này|Hiện doanh thu vắn tắt trong bảy ngày|Mở tóm lược tổng tiền đã thu hơn một tuần"),
        A("get_active_doctors", "Hiện có bao nhiêu bác sĩ đang công tác|Danh sách người hành nghề đang hoạt động|Ai đang có tài khoản bác sĩ còn hiệu lực|Tìm tổng số bác sĩ còn làm việc ở phòng khám|Cho xem đội ngũ khám bệnh hiện tại"),
        A("get_pending_leave_requests", "Đơn xin phép nào của bác sĩ đang đợi duyệt|Các đề nghị nghỉ nào chưa được quản lý xử lý|Xem hồ sơ phép còn chờ quyết định|Có bác sĩ nào đang đợi duyệt đơn nghỉ không|Tổng hợp phiếu nghỉ chưa được phê duyệt"),
        A("list_leaves_by_date", "Tuần tới có bác sĩ nào vắng do xin phép|Ai được nghỉ trong lịch tuần kế tiếp|Cho xem các ngày nghỉ phép đã đăng ký tháng sau|Các ca bác sĩ xin phép nghỉ vào thứ năm|Trong kỳ tới những họ tên nào có đơn nghỉ"),
        A("department_occupancy", "Khoa nào kín chỗ nhất trong tuần tới|Xếp các chuyên khoa theo số suất được đặt tuần sau|Tỷ lệ lấp khung khám từng khoa vào tháng tới|Khoa nào dự kiến nhiều lượt đặt nhất tuần kế|Tuần tới bên nào có lịch dày nhất"),
        A("count_new_patients", "Tháng này mở thêm được bao nhiêu hồ sơ người bệnh|Đếm người mới vào danh sách bệnh nhân trong tuần|Số bệnh nhân lần đầu được tạo hồ sơ trong kỳ|So lượng hồ sơ bệnh nhân vừa mở với tháng trước|Cho biết số người đăng ký hồ sơ mới trong tháng hiện tại"),
        A("get_dashboard_metrics", "Mở bảng chỉ số chung của người quản trị|Cho xem các con số trên trang tổng quan|Xem nhanh trạng thái vận hành tại thời điểm này|Các chỉ số điều hành chính trong ngày|Bảng điều khiển có số liệu hoạt động nào"),
        A("get_ai_health", "Trợ lý AI hoạt động có ổn không|Đọc tình trạng nhà cung cấp của bot|Tỷ lệ phản hồi thành công của copilot hiện nay|Xem sức khỏe hệ thống hội thoại trong quản trị|Tổng quan trạng thái vận hành máy trợ lý"),
        Staff(AiActorRole.Admin, "clinic.search_knowledge", PublicClinic),
    ];
}
