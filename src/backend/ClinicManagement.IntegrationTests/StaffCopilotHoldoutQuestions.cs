using ClinicManagement.Application.AI.Tools;

namespace ClinicManagement.IntegrationTests;

internal static class StaffCopilotHoldoutQuestions
{
    internal static readonly (AiActorRole Role, string Tool, string Questions)[] Intents =
    [
        (AiActorRole.Receptionist, "reception.get_today_appointments",
        """
        Cho mình coi lịch hôm nay ở quầy
        h nay co nhung hen nao
        Các phiếu đặt hôm nay đâu rồi?
        Có ai hẹn đến ngày hôm nay bên tiếp đón?
        Mở lịch cả ngày cho lễ tân
        Quầy có khách nào đặt trong ngày không?
        Xem lượt hẹn hiện tại của ngày
        Cho danh sách toàn bộ khách đã lấy lịch hôm nay
        lich hom nay dau a
        Nay đã có ai báo đến khám theo hẹn?
        Những người dự kiến đến theo lịch hôm nay
        Liệt kê lượt có hẹn trong ngày ở cơ sở mình
        hien cac lich den kham trong ngay
        Nay quầy nhận những hẹn nào vậy?
        Mở danh sách cuộc hẹn chung của hôm nay
        """),
        (AiActorRole.Receptionist, "reception.get_upcoming_appointments",
        """
        Mở lịch hẹn sắp tới của quầy
        sap den ngay co nhung lich hen nao?
        Ngày mai trở đi khách nào có lịch?
        Cho xem khách hẹn trong mấy ngày nữa
        Lịch tới hạn tiếp theo bên mình là gì?
        Coi trước những lượt sắp diễn ra
        các hẹn về sau trong tuần này ở quầy
        Hẹn của các ngày kế tiếp có những ai?
        Dự kiến khách tới theo hẹn mấy bữa tới
        list cac lich hen sap den
        Phiếu hẹn còn ở phía trước ngày hôm nay
        Xem lịch hẹn từ mai đến hết bảy hôm nữa
        Quầy xem những ca đặt trước chưa đến ngày
        Mai trở đi có những cuộc hẹn nào
        Hiện các cuộc hẹn gần tới nhất
        """),
        (AiActorRole.Receptionist, "reception.list_appointments_by_date",
        """
        Lọc người có hẹn mà vẫn chưa có mặt chiều mai
        hien khach hen chua toi hom nay
        Trưa qua mấy lịch đã bị hủy?
        Cho các lượt hẹn đã tiếp nhận sáng thứ hai
        Chiều hôm qua còn ai hẹn mà chưa check in?
        List hẹn chưa thấy khách hôm nay
        Tối ngày kia khách nào đã xác nhận hẹn?
        Mở lịch hẹn đang chờ duyệt của tuần sau
        Thứ ba tuần tới có ca nào bỏ hẹn không?
        chieu mai khach dat cho chua xuat hien
        Có bao nhiêu cuộc hẹn đã hoàn tất hôm qua?
        Sáng nay các lượt đặt trước nào chưa tới quầy?
        Ai có hẹn tối nay mà giờ chưa có mặt?
        Xem từng phiếu hẹn chờ đổi lịch ngày mai
        Tuần trước có các hẹn nào mang trạng thái vắng mặt?
        """),
        (AiActorRole.Receptionist, "reception.find_patient_appointments",
        """
        Tra xem Hoàng Thuỳ Vy hẹn đến hôm nào
        Cho các lịch hẹn theo tên bệnh nhân Đào Thị Bích
        nguyen be anh co hen lich nao
        Những lượt giữ chỗ của bệnh nhân Đỗ Bình
        Mở danh sách cuộc hẹn riêng của người bệnh Lâm Nguyệt
        Tìm các hẹn theo mã BN3182
        Bệnh nhân Hồ Thu có lịch hẹn gì tuần sau?
        Xem khách Đặng An đặt khám lần nào rồi
        Lịch hẹn của người bệnh Hạ Yến chiều mai
        Đối chiếu các lần lấy hẹn của Tạ Long
        Tìm bệnh nhân mã BN0321 đã giữ mấy lịch
        Người bệnh Lê Phương có những lịch hẹn nào?
        Cho xin các cuộc hẹn từng đặt đứng tên Nguyễn Mỹ
        Đào Như đã đăng ký hẹn vào mấy ngày?
        tra cuu lich hen nguoi benh nguyen chi
        """),
        (AiActorRole.Receptionist, "reception.list_available_slots",
        """
        Chiều thứ hai Nhi còn đặt được mấy giờ?
        slot noi tong quat sang mai con khong
        Quầy cần giờ đặt trống cho khách mới
        Còn chỗ nào ở Tai Mũi Họng tối nay?
        Lấy các giờ bác sĩ rảnh để đặt hẹn
        Ngày kia trống khung khám nào cho quầy?
        Khách muốn tới tối mai, còn suất không?
        Cho coi suất khám dùng được vào tuần tới
        Có thể xếp lịch mới lúc nào trong sáng nay?
        sang thu tu con gio nao cho benh nhan
        Tìm buổi khám còn nhận đặt theo khoa
        Hiện các slot chưa có lịch của ngày mai
        Khoa Mắt còn nhận thêm vào chiều thứ sáu chứ?
        Tôi cần một khung còn bỏ không vào tuần sau
        Những giờ vắng lịch để quầy nhận hẹn
        """),
        (AiActorRole.Receptionist, "reception.search_patients",
        """
        Tìm người trong hệ thống mã BN8743
        Quầy muốn xác minh hồ sơ hành chính của Bùi Phương Hạ
        tra thong tin dinh danh cua lan chi
        Có hồ sơ người bệnh Trần Hải Yến ở cơ sở không?
        Tra mã bệnh nhân của người tên Lê Phương An
        Tìm bản ghi hành chính bằng họ tên Đỗ Chí
        Danh bạ bệnh nhân có Vương Hoài không?
        Kiểm tra thông tin đăng ký của Bùi Chi
        Cần tìm bệnh nhân Ninh Như trong danh sách
        Mở thẻ thông tin hành chính mã BN4021
        tra hồ sơ định danh khách Nguyễn Như
        Lấy mã hồ sơ người tên Lâm Hương
        Xác nhận có bệnh nhân Mai Hòa trong hệ thống
        Tim khach theo ma benh nhan BN0782
        Tra thông tin người bệnh theo tên Ngô Văn Quân
        """),
        (AiActorRole.Receptionist, "reception.lookup_appointment",
        """
        Phiếu LH0087 của ai vậy?
        Ktra hẹn LH9170
        LH7768 là ca nào trên sổ quầy?
        Mở đúng một lịch theo mã LH0372
        cho coi lich lh0914
        Hẹn LH6230 ghi ngày mấy?
        Nhờ tra mã cuộc hẹn LH2971
        Đối chiếu số hẹn LH1234 trên hệ thống
        Mã LH2525 đang ở trạng thái gì?
        Mở mục hẹn LH2189 cho tôi
        Giờ đã giữ trong phiếu LH6081 là lúc nào
        Lượt hẹn LH7281 có ở quầy không?
        Mã xác nhận LH0079 ứng với khách nào?
        Tra lại chi tiết lịch hẹn LH5203
        LH0678, mo phieu hen
        """),
        (AiActorRole.Receptionist, "reception.get_queue",
        """
        Khách nào còn ngồi đợi gọi số ở sảnh?
        Ai đang xếp hàng sau khi đã tới quầy?
        xem hang doi tiep nhan
        Mở danh sách hàng đợi lúc này
        Cho quầy biết hiện đang chờ những số nào
        Danh sách người tới rồi đang chờ gọi
        Còn bao nhiêu người chờ vào khám từ sảnh?
        coi ds da check in cho goi
        Mở bảng thứ tự vào khám hiện tại
        Quầy đang giữ hàng chờ gồm ai?
        Người đã lấy số và còn xếp lượt
        Xem danh sách đang chờ phục vụ trong phòng chờ
        Ai đã tới và đang đợi tại khu tiếp nhận?
        Số lượt chờ tiếp sau khi checkin
        Ở sảnh hiện còn những ai chưa được gọi số?
        """),
        (AiActorRole.Receptionist, "reception.get_pending_change_requests",
        """
        Còn đề nghị dời hẹn nào đang treo?
        Khách nào xin hủy lịch mà chưa có quyết định?
        cho xem cac don doi lich chua duyet
        Mở mục yêu cầu thay đổi hẹn còn tồn
        Bao nhiêu phiếu xin đổi giờ đang chờ quầy?
        Khách gửi nhờ hủy lịch, những ca nào còn chưa trả lời?
        Các đơn chuyển lịch cần xử lý ở quầy
        don huy hen cho phe duyet
        Yêu cầu đổi ca nào chưa được phản hồi?
        Tôi cần các đề xuất chỉnh ngày khám chưa duyệt
        Coi ai muốn dời hoặc hủy mà quầy chưa xét
        Hộp chờ còn trường hợp xin bỏ lịch nào?
        Có lịch nào được đề nghị đổi nhưng còn chờ không?
        Lọc những đơn yêu cầu hủy đang đợi
        Các phiếu xin chuyển hẹn tới quầy chưa xử lý
        """),
        (AiActorRole.Receptionist, "reception.get_unpaid_invoices",
        """
        Hóa đơn nào còn chưa đóng tiền?
        in ds hoa don chua thanh toan
        Coi các hóa đơn khám còn để nợ
        Ai chưa trả tiền theo hóa đơn đã lập?
        Phiếu thu đã in nhưng chưa thu được tiền
        Lọc từng hóa đơn còn thiếu thanh toán
        Còn bill khám nào chưa trả vậy?
        Cho xem hóa đơn nợ của bệnh nhân
        Những hóa đơn còn dư tiền phải đóng
        Danh sách chứng từ viện phí chưa thu tiền
        Xin các hóa đơn khách chưa tất toán
        check hoa don benh nhan con no
        Tìm các bill có trạng thái unpaid
        Phiếu viện phí nào chưa ghi nhận đã trả?
        Mở hóa đơn còn công nợ cho tôi
        """),
        (AiActorRole.Receptionist, "reception.get_pending_payments",
        """
        Cho danh sách khoản chờ thu ở cơ sở tôi
        quay thu ngan con khoan nao dang doi?
        Cơ sở được phân công còn thanh toán nào treo?
        Tôi cần danh sách giao dịch chưa thu tại quầy
        Những khoản phải thu ở cơ sở mình
        Nhờ xem thu ngân tại đây còn bao nhiêu khoản chờ
        Các giao dịch viện phí đợi xác nhận của cơ sở
        thu tien nao dang cho tai co so minh
        Tổng việc thu tiền còn tồn tại cơ sở
        Cho coi mục các khoản phải thu đang đợi xử lý
        Các khoản nào khách vẫn chưa nộp tại điểm này?
        Thu ngân còn phiếu chờ nhận tiền ở cơ sở này?
        Coi giao dịch chưa chốt của quầy thu tiền
        Khoản nào còn pending ở thu ngân cơ sở?
        Mở thanh toán chờ thu cho phạm vi cơ sở
        """),
        (AiActorRole.Doctor, "doctor.list_cases_by_date",
        """
        Tới chiều hôm nay những ai vào phòng tôi khám?
        ca chieu nay toi co ai
        Tối mai có bệnh nhân nào được xếp tôi khám?
        Cho xem ca khám của mình sáng ngày kia
        Sáng thứ tư tôi nhận mấy ca?
        Ai vào khám với mình vào tuần tới?
        Hồ sơ được giao cho tôi trong buổi chiều nào?
        benh nhan minh phu trach toi thu sau
        Chiều hôm qua bàn tôi có những ca nào?
        Kể tên các lượt tôi nhận sáng nay
        Những ai do tôi phụ trách tối nay?
        tổng lượt vào bàn tôi sáng mai
        Danh sách người tôi sẽ khám tuần sau
        Cho biết sáng thứ sáu tôi gặp những ai ở phòng khám
        Ca nào có tên trong buổi khám chiều mai của mình?
        """),
        (AiActorRole.Doctor, "doctor.get_my_queue",
        """
        Hàng đợi của phòng tôi hiện có ai?
        hang cho bac si cua toi
        Xem các ca đã check-in đang đợi tôi
        Ai vừa tới, đang chờ vào bàn khám của mình?
        Cho coi số chờ riêng ở phòng tôi
        Danh sách bệnh nhân đợi làm việc với tôi bây giờ
        Ở bàn khám này còn mấy người chờ gọi?
        benh nhan nao dang doi phong toi
        Liệt kê số đã tiếp nhận mà bác sĩ tôi chưa gọi
        Tình trạng xếp hàng ở bàn tôi thế nào?
        Hiện danh sách ca chờ của riêng bác sĩ
        Ai vẫn đang ngồi đợi tới lượt vào bàn tôi?
        Cả hàng chờ tại chỗ mình đang khám
        Tôi muốn biết các lượt đã tới nhưng còn chờ tôi
        Danh sách checkin đang đợi phòng khám của tôi
        """),
        (AiActorRole.Doctor, "doctor.get_my_appointments_today",
        """
        Lịch hẹn của tôi hôm nay đâu?
        lich hen hom nay cua bac si toi
        Mở lịch đã đặt riêng cho bác sĩ mình trong ngày
        Coi các cuộc hẹn hôm nay bên bàn tôi
        Những ai hẹn riêng tôi trong hôm nay?
        Cho tôi xem hẹn đã chốt hôm nay của riêng mình
        nay lich hen toi la gi
        Mở lịch hẹn cá nhân ngày hôm nay
        Tôi có người nào lấy lịch hẹn hôm nay?
        Lịch đã book gặp bác sĩ tôi hôm nay
        Các hẹn hôm nay được đặt với tôi
        Lấy giờ hẹn đã xếp cho riêng tôi hôm nay
        Ngày này lịch đặt hẹn của tôi có gì?
        Ai có lịch đã book tới phòng tôi hôm nay?
        Phiếu hẹn của tôi trong hôm nay
        """),
        (AiActorRole.Doctor, "doctor.get_next_patient",
        """
        Ai vào khám kế tiếp với tôi?
        goi luot nao tiep
        Bàn tôi tiếp ca nào ngay sau đây?
        Cho tôi tên người sắp tới lượt
        Người đứng đầu danh sách đợi của tôi là ai?
        Còn ca nào là lượt tiếp theo của phòng mình?
        Giờ mình gọi ai vào trước?
        benh nhan tiep theo cua toi la ai
        Người nào đến lượt được tôi thăm khám tiếp?
        Số nào tới lượt bây giờ ở bàn tôi?
        Tôi nên mời lượt nào vào tiếp?
        Ai ở đầu danh sách chờ bàn khám của tôi?
        Cho xin đúng ca kế ngay sau lượt này
        Đã đến lượt khám của ai trong phòng này?
        Xem bệnh nhân sắp vào bàn của tôi
        """),
        (AiActorRole.Doctor, "doctor.find_patient_history",
        """
        Tìm các lần tôi từng khám Đinh Thu Hà
        Bệnh nhân Tạ An đã điều trị với tôi bao lần?
        xem lich su kham nguoi benh dang loan
        Mở lịch sử hồ sơ của bệnh nhân Đỗ Quỳnh
        Trước đây tôi có khám Mai Huyền chưa?
        Tìm bệnh nhân Lý Thảo từng vào bàn tôi
        Tôi muốn xem các lần tái khám của người bệnh Cao Hải
        Hồ sơ cũ của bệnh nhân Trần Hồng gồm lần nào?
        Khui lại lần khám trước của bệnh nhân Bùi Nhã
        Cho xem tôi đã gặp bệnh nhân Nguyễn An những hôm nào
        tra cuu benh nhan Nguyen Van Son
        Rà tiền sử các lượt khám của bệnh nhân Lê Hà
        Đối chiếu hồ sơ khám quá khứ bệnh nhân Hoàng Quế
        Người bệnh Mai Đan đã gặp mình mấy lần rồi?
        Lấy diễn tiến các lần khám trước của bệnh nhân Vũ Tri
        """),
        (AiActorRole.Doctor, "doctor.patient_allergies",
        """
        Dược chất nào từng gây mẫn cảm cho Bùi Như Hoa?
        bui nhu hoa co ki thuoc gi ko
        Bệnh nhân Phạm Khôi có phản ứng dị ứng do thuốc gì?
        Thuốc nào người bệnh Nguyễn An báo là không dung nạp do dị ứng?
        Lê Bảo Hương có khai từng bị dị ứng không?
        Tìm tiền sử dị ứng đã ghi của bệnh nhân Vũ Khánh
        Bệnh nhân Trần Nhật có nhạy cảm với hoạt chất nào?
        nguyen le son di ung voi thuoc nao
        Đối chiếu tên thuốc từng gây phản ứng cho bệnh nhân Ngô Bình
        Dị ứng thuốc của người bệnh Cao An có những gì?
        Hoàng Thị Quế có báo mẫn cảm dược phẩm gì không?
        Có thuốc gì gây dị ứng cho bệnh nhân Đặng An?
        Bệnh nhân Lý Mi đã bị dị ứng nào được ghi?
        hien di ung thuoc cua benh nhan Le An
        Tra hồ sơ dị ứng thuốc của BN0721
        """),
        (AiActorRole.Doctor, "doctor.period_stats",
        """
        Cho tần suất bệnh tôi đã chẩn đoán tháng qua
        quy nay toi kham duoc bao nhieu ca
        Những chẩn đoán nào tôi ghi nhiều trong tuần trước?
        Bệnh nào phổ biến ở hồ sơ do tôi khám?
        Tổng kết số lượt đã khám theo nhóm kết luận tháng này
        Số ca khám tháng này của tôi so với tháng trước
        Chẩn đoán thường thấy nhất của mình quý này
        Tuần qua ở bàn tôi hay gặp nhóm bệnh gì?
        thuoc minh ke nhieu nhat thang truoc
        Cho chỉ số thời gian khám trung bình bán ngày của tôi
        Những loại bệnh thường xuất hiện trong hồ sơ tôi đã chốt
        Thống kê diễn biến số ca khám của tôi quý trước
        Đếm số lượt tôi hoàn thành và tổng hợp chẩn đoán trong tháng
        Chẩn đoán đứng đầu trong số bệnh nhân do tôi phụ trách?
        Tôi thường kết luận những bệnh nào vào tháng này?
        """),
        (AiActorRole.Doctor, "doctor.summarize_open_case",
        """
        Tóm tắt ca đang mở ở màn hình khám
        tom lai ca dang kham cho minh
        Gói lại toàn bộ ghi nhận của lần khám đang chọn
        Mở bản tổng hợp lượt khám tôi đang thao tác
        Tôi cần tổng kết ngắn ca hiện tại, gồm diễn tiến chính
        Tóm gọn lần khám đang diễn ra
        Gom các mục chính của lượt hiện đang mở
        Soạn bản tóm tắt ca đang hiển thị
        Ca đang mở này có thể tóm lược lại được chứ?
        Cho bản tổng kết từ đầu của lượt đang khám
        Tóm lược lần khám trước mặt tôi
        Đọc lại nội dung cốt yếu của lượt khám đang sáng trên màn hình
        tong hop ca kham dang mo
        Rút gọn chi tiết cuộc khám hiện tại thôi
        Tổng hợp diễn tiến của ca tôi đang làm ngay
        """),
        (AiActorRole.Doctor, "doctor.summarize_case_by_code",
        """
        Tóm tắt ca mang mã LK7642
        tom tat benh an lk6670
        Xin tóm lược các thông tin chính của lượt mã LH8290
        Cho bản tổng hợp hồ sơ BN3078
        Tôi cần toàn bộ điểm chính của lượt LK2291
        Mở tóm tắt lượt khám LH7612
        Vui lòng tổng hợp ca khám LK7051
        tom luoc ho so bn5031
        Đọc giúp bản tóm tắt bệnh án có mã LK6610
        Rút gọn nội dung phiếu khám LK7532
        Tóm lược lần khám gắn với số hẹn LH4709
        Tổng kết ghi nhận lâm sàng cho mã LK9401
        Hồ sơ LH9421, cho coi bản tóm tắt
        Mo ban tong hop ca LK2002
        Tóm những điểm quan trọng của bệnh nhân mã BN3410
        """),
        (AiActorRole.Doctor, "doctor.case_reason",
        """
        Vì sao ca LK0719 đi khám?
        ca LK7042 chan doan gi
        Cho đọc mục lý do khám của hẹn LH1107
        Chẩn đoán cho lượt LK9230 là gì?
        Ca LK1992 vào phòng vì vấn đề gì?
        Lý do mà lịch LH6928 được đặt khám
        Tra riêng triệu chứng ghi trong lượt LK2378
        Mã hẹn LH0476 đăng ký lý do gì?
        LK4021 xem ly do kham
        Trong phiếu LK7183 ghi bệnh nhân đến vì sao?
        Cho lý do và chẩn đoán ở lượt LK0502
        Mục than phiền ban đầu của ca LK6280 là gì?
        Lịch LH4582 khai đi khám do triệu chứng gì?
        Xem kết luận chẩn đoán ca LK7394
        Bệnh nhân ca LH4431 tới để khám vấn đề nào?
        """),
        (AiActorRole.Doctor, "doctor.get_patient_summary",
        """
        Tóm tắt bệnh nhân đang mở
        xem tom tat benh nhan ca nay
        Mở tổng quan người bệnh ở phiếu này
        Đọc tình trạng của người bệnh hiện tại
        Cho biết thông tin bệnh nhân trong lượt đang chọn
        Mở thẻ bệnh nhân của bàn khám này
        Tôi muốn xem tóm tắt bệnh nhân trước mặt
        Thông tin tổng quan người đang khám gồm gì?
        Hồ sơ tóm tắt người bệnh trên trang đang mở
        tong quan bn ca nay
        Đọc mục tóm tắt người bệnh hiển thị
        Xem phần người bệnh ở lần khám này
        Cho thông tin chính về người bệnh của ca hiện tại
        Mở nội dung tóm tắt bệnh nhân của lượt này
        Tình trạng đã ghi cho bệnh nhân đang khám là gì?
        """),
        (AiActorRole.Doctor, "doctor.get_diagnostic_orders",
        """
        Các chỉ định cận lâm sàng của ca này là gì?
        xem xet nghiem da chi dinh ca nay
        Đã gửi phiếu xét nghiệm nào ở lượt này?
        Mở yêu cầu chụp phim của bệnh nhân đang khám
        Xem ca đang mở đã chỉ định cận lâm sàng gì
        Người bệnh đang khám được yêu cầu lấy mẫu gì?
        Mở danh sách chỉ định chẩn đoán ở bàn khám
        Ca này đã đặt làm siêu âm chưa?
        Chỉ định nào được ghi trong hồ sơ hiện tại?
        Tra phiếu làm xét nghiệm liên quan người đang khám
        ca dang mo co lenh chieu chup ko
        Mình đã chỉ định gì cho lab ở ca này?
        Cận lâm sàng được yêu cầu trên lượt đang chọn
        Tôi muốn đọc các phiếu xét nghiệm đã gửi của ca hiện tại
        Có yêu cầu chẩn đoán hình ảnh nào từ ca tôi đang mở?
        """),
        (AiActorRole.Doctor, "doctor.get_prescription_status",
        """
        Đơn thuốc ở lượt này đã được cấp chưa?
        toa thuoc ca nay dang o dau
        Xem tiến độ toa cho bệnh nhân đang khám
        Thuốc kê của ca hiện tại đã chuyển nhà thuốc chưa?
        Cho tôi tình trạng phát hành đơn của hồ sơ đang mở
        Ca này có toa đã phát thuốc chưa?
        Quầy thuốc xử lý tới đâu đơn của bệnh nhân này?
        Trang này ghi trạng thái đơn thế nào?
        xem tinh trang don thuoc dang mo
        Mở mục trạng thái đơn đã kê lượt này
        Bệnh nhân ca này đã lĩnh dược phẩm chưa?
        Toa tôi vừa kê ở ca đang mở đã duyệt chưa?
        Kiểm tra tình trạng toa bên dược
        Xin trạng thái phiếu thuốc của lần khám này
        Đơn trong hồ sơ đang chọn đã đi tới bước nào?
        """),
        (AiActorRole.Admin, "admin.count_appointments",
        """
        Tính tổng lịch hẹn toàn hệ thống tuần tới
        dem het cac lich hen thang nay
        Có mấy lượt hẹn phát sinh hôm kia?
        Số ca đặt lịch toàn phòng khám quý hiện tại là bao nhiêu?
        Kiểm tổng số lịch đặt thứ ba tuần sau
        Tất cả cơ sở đã có bao nhiêu cuộc hẹn sáng nay?
        Đếm lịch khách đã book tháng trước
        tong hen ngay mai cua ca phong kham
        Tuần trước gom toàn bộ được mấy lượt hẹn?
        Số phiếu hẹn cả hệ thống vào chiều nay
        Cộng tổng cuộc hẹn từ ngày 4/5 đến 12/5
        Tổng lượt đặt khám gồm bao nhiêu trong tháng này?
        Toàn bộ lịch đặt của tuần sau đếm giúp
        Tính cho tôi số lịch hẹn vào bảy ngày qua
        Cho con số lịch đã đặt của cả cơ sở tuần này
        """),
        (AiActorRole.Admin, "admin.compare_overview",
        """
        So toàn cảnh vận hành tuần này và tuần trước
        so sanh tong quan hoat dong hai thang
        Cho báo cáo chung về lịch, lượt khám và doanh thu tháng trước
        Hoạt động chung của hai kỳ thay đổi ra sao?
        Lấy các chỉ số tổng hợp quý này đối chiếu quý liền trước
        Đối chiếu cả vận hành chứ không chỉ doanh thu tháng này
        Nhìn tổng quan lịch, ca khám, tiền thu tuần nay và tuần rồi
        Lấy số hoạt động phòng khám để so tháng hiện tại với tháng cũ
        bao cao chung hoat dong thang nay so ky truoc
        Hiện hai bộ số liệu điều hành của các tuần liên tiếp
        Việc tiếp đón và khám tổng thể thay đổi sao theo kỳ?
        Cho bảng số liệu chung của tháng trước kèm so sánh
        Đối chiếu lượt khám và lịch hẹn với cùng kỳ trước
        Tổng quan phòng khám quý này và mức thay đổi
        Tóm số liệu vận hành tháng này cạnh tháng liền trước
        """),
        (AiActorRole.Admin, "admin.compare_revenue",
        """
        Quý này thu hơn quý liền trước bao nhiêu tiền?
        so doanh thu quy hien tai voi quy roi
        Hai quý vừa qua tiền thực thu lệch bao nhiêu?
        Tiền thu tháng này và tháng qua thay đổi thế nào?
        Doanh thu tuần hiện tại tăng giảm ra sao khi đặt cạnh tuần trước?
        quy nay so quy truoc thu nhieu hon ko
        Đặt tổng thu tiền quý trước cạnh quý hiện tại
        Xem chênh doanh số thu giữa tháng trước và tháng này
        So riêng tiền đã thu kỳ này với kỳ liền trước
        Chênh lệch doanh thu giữa quý này và quý trước là gì?
        Mức chênh tiền thu giữa tháng này với tháng trước
        So doanh số thực thu giữa hai quý gần nhất
        Doanh thu tháng hiện tại và tháng trước lệch mấy đồng?
        Tổng tiền đã thu ở hai tuần liên tiếp khác nhau thế nào?
        So sánh riêng doanh thu tháng 6 với tháng 5
        """),
        (AiActorRole.Admin, "admin.list_open_visits",
        """
        Các lượt khám còn mở cần theo dõi là những ca nào?
        ds luot kham chua dong
        Tìm ca đã vào quy trình khám nhưng chưa kết thúc
        Danh sách lượt khám đang làm dở ở phòng khám
        Những ca còn đang xử lý ở các khâu là ai?
        Có bao nhiêu lượt khám chưa hoàn tất hôm nay?
        Tôi cần xem từng lượt khám chưa đóng
        luot nao dang mo tu hom qua
        Lọc ca khám còn dang dở ở các khoa
        Lượt đã tiếp nhận chưa kết thúc quy trình còn mấy?
        Bảng ca khám vẫn hoạt động từ sáng tới giờ
        Mở danh sách lượt chưa chốt hôm nay
        Theo dõi ca chưa hoàn thành trên hệ thống
        Những lượt khám chưa hoàn tất là lượt nào?
        Có ca nào vào khám từ hôm qua còn chưa đóng?
        """),
        (AiActorRole.Admin, "admin.revenue_by_department",
        """
        Tách từng khoa ra xem tiền đã thu trong quý hiện tại
        doanh thu tung chuyen khoa quy nay
        Cho bảng tiền thu phân nhóm theo khoa
        Tuần trước khoa nào thu nhiều tiền nhất?
        Xem tỷ trọng tiền thu của mỗi khoa kỳ này
        Tổng khoản thu riêng từng khoa tháng 5
        Khoa Nội và khoa Mắt đóng góp doanh thu ra sao tháng này?
        chia doanh so theo khoang tung khoa thang truoc
        Mỗi chuyên khoa thu bao nhiêu trong tuần này?
        Tách doanh thu từng đơn vị khám vào hôm qua
        Lấy số thực thu theo từng chuyên khoa
        Coi cơ cấu thu tiền giữa các khoa tháng này
        Xếp chuyên khoa theo tiền thu trong quý trước
        Bảng tổng thu theo khoa từ đầu quý tới nay
        Đứng đầu về doanh thu hôm nay là khoa nào?
        """),
        (AiActorRole.Admin, "admin.analyze_no_shows",
        """
        Cho số liệu khách đặt lịch rồi không tới theo khoa
        ti le no show cac khoa thang nay
        Khoa nào hay gặp khách bỏ hẹn nhất tuần trước?
        Phân tích số vắng hẹn theo giờ của các chuyên khoa
        Tỷ lệ bỏ lịch tháng trước rơi nhiều ở khung nào?
        Cho xem vắng mặt bao nhiêu phần trăm một khoa
        Mức vắng hẹn theo buổi sáng và chiều thế nào?
        so luot bo hen giua cac khoa
        Các giờ hay trống vì bệnh nhân không tới đã hẹn
        Có thể xem phân bố no-show theo chuyên khoa không?
        Lịch hẹn vắng mặt hay gặp ở giờ nào?
        Tính tỷ lệ không tới khám dù đã đặt lịch
        Thống kê mức hụt lượt tới từ các lịch đã đặt
        Khoa nào nhiều ca không xuất hiện theo hẹn?
        Tỷ lệ hẹn bị bỏ trong các khung giờ cao nhất ở đâu?
        """),
        (AiActorRole.Admin, "admin.unanswered_questions",
        """
        Copilot hay bỏ qua câu nào tuần này?
        xem cau hoi bot chua hieu
        Các nội dung còn không được giải đáp là gì?
        Báo cáo câu hỏi trợ lý không hỗ trợ tháng này
        Lập danh sách câu chat bot trả lời không được
        Câu nào gần đây hỏi mà hệ thống không có đáp án?
        Cho thống kê những nội dung trợ lý mắc lỗi khi trả lời
        nhom cau nao chatbot tra loi that bai
        Mở báo cáo lượt hỏi mà Copilot chưa xử lý được
        Hôm qua bot không trả lời được câu nào?
        Thống kê chủ đề trợ lý còn bỏ sót
        Coi các lượt đối thoại thiếu câu trả lời từ bot
        Tuần trước người dùng còn hỏi gì mà bot chưa đáp?
        Những nhóm câu nào bot không nhận ra ý?
        Lấy ví dụ câu người dùng hỏi mà trợ lý báo ngoài phạm vi
        """),
        (AiActorRole.Admin, "admin.operational_suggestions",
        """
        Dựa vào báo cáo cho tôi đề xuất cải thiện vận hành
        goi y xu ly van de van hanh ky nay
        Việc điều hành nào nên ưu tiên sửa trước?
        Phòng khám cần chỉnh chỗ nào để chạy hiệu quả hơn?
        Từ dữ liệu tuần này có đề xuất nào cho quản lý?
        Điểm nghẽn nào cần điều chỉnh trong quy trình khám?
        Gợi ý hành động cải thiện quy trình theo số liệu thực tế
        phan tich can cai thien gi trong quy nay
        Tôi nên đầu tư công sức vào phần vận hành nào kỳ này?
        Hướng khắc phục những chỗ bất ổn của hoạt động ra sao?
        Nêu các việc nên làm để vận hành tốt trong tháng
        Đọc dữ liệu tháng này rồi đề xuất chỗ nên ưu tiên
        Phần nào của quy trình đang cần cải thiện nhất?
        Gợi ý thay đổi hoạt động dựa vào báo cáo các khoa
        Tháng này có đề xuất tháo gỡ tình trạng ùn không?
        """),
        (AiActorRole.Admin, "admin.get_revenue_report",
        """
        Mở báo cáo đầy đủ doanh thu hôm nay
        bao cao doanh thu chi tiet hom qua
        Cho số liệu báo cáo thực thu của các giao dịch đã thành công ngày 5/10/2026
        Kết xuất tổng doanh thu cả phòng khám tháng nay
        Xem báo cáo thu tiền từ đầu tháng đến hôm nay
        Đọc doanh thu thực nhận hôm qua trong báo cáo
        Tính tổng tiền nhận được trong các giao dịch kỳ này
        bao cao tong thu tu 03/11/2026 den 22/11/2026
        Mở báo cáo doanh thu với số giao dịch tháng trước
        Cho thông số doanh thu đã thu hôm qua chi tiết
        Xem đầy đủ số doanh thu trong báo cáo ngày hôm nay
        Mở dữ liệu chi tiết doanh thu trong tuần này
        Cho báo cáo chính thức doanh số đã thu tháng này
        In nội dung báo cáo doanh thu ngày hôm qua
        Báo cáo ghi tổng tiền thu tháng trước là bao nhiêu?
        """),
        (AiActorRole.Admin, "admin.get_revenue_summary",
        """
        Tóm tắt ngắn doanh thu hôm nay
        xem nhanh doanh thu hom qua
        Cho một con số tóm lược tiền thu tuần này
        Xem nhanh tổng tiền thu của hôm qua
        Rút gọn số liệu doanh thu tháng trước
        Tổng quan ngắn phần tiền đã thu trong bảy ngày qua
        Tóm gọn doanh thu tháng nay và số giao dịch
        doanh thu tom tat tuan nay
        Cho doanh thu tổng dạng xem nhanh
        Mở chỉ số tổng thu gọn tuần này
        Tóm tắt số liệu thu ngân trong hôm qua
        Nhìn nhanh đã thu bao nhiêu tiền tháng này
        Xin tổng số doanh thu dạng tóm tắt hôm nay
        Mở thẻ tóm tắt doanh số thực thu tháng trước
        Hiện bản tóm gọn doanh thu 7 ngày qua
        """),
        (AiActorRole.Admin, "admin.get_active_doctors",
        """
        Liệt kê bác sĩ còn hoạt động trong hệ thống
        ds bac si dang hoat dong
        Còn mấy tài khoản bác sĩ có hiệu lực?
        Ai còn làm bác sĩ tại phòng khám?
        Mở danh sách nhân sự bác sĩ đang công tác
        Bác sĩ đã kích hoạt có những ai?
        Kiểm xem có bao nhiêu bác sĩ chưa bị ngừng
        doc ai dang con lam viec
        Cho tên bác sĩ còn hiệu lực hành nghề tại đây
        Những người còn công tác trong đội bác sĩ
        Xem tổng bác sĩ đang hoạt động trên hệ thống
        Nhân lực bác sĩ đang làm việc gồm những ai?
        Bác sĩ nào hiện được bật tài khoản?
        Danh sách người đang hành nghề khám bệnh
        Cần biết những bác sĩ nào vẫn còn làm ở đây
        """),
        (AiActorRole.Admin, "admin.get_pending_leave_requests",
        """
        Phiếu nghỉ nào của bác sĩ còn chờ duyệt?
        ds don nghi phep dang cho duyet
        Cho các đơn xin vắng đang đợi quản trị quyết định
        Bác sĩ gửi yêu cầu nghỉ nào chưa được xét?
        Tìm những đơn phép còn ở hộp chờ
        Có đề nghị nghỉ nào vẫn pending không?
        Các phiếu nghỉ chưa phê duyệt của bác sĩ ở đâu?
        show don nghi bac si chua duyet
        Đếm số yêu cầu xin nghỉ đang treo
        Coi đơn nghỉ bác sĩ chưa được giải quyết
        Mở hàng chờ duyệt phép của quản trị
        Bác sĩ nào còn đơn nghỉ đợi duyệt?
        Lọc đơn xin nghỉ chưa có quyết định
        Có mấy hồ sơ chờ duyệt cho việc nghỉ phép?
        Những đề nghị nghỉ do bác sĩ gửi đang chờ xử lý
        """),
        (AiActorRole.Admin, "admin.list_leaves_by_date",
        """
        Ai trong đội bác sĩ đã xin phép vắng tuần sau?
        tuan toi bac si nao co lich nghi
        Thứ sáu bác sĩ nào đăng ký nghỉ phép?
        Mở lịch nghỉ bác sĩ tuần kế tiếp
        Danh sách người xin nghỉ phép tháng sau
        Ngày mai có bác sĩ nào xin nghỉ không?
        Các bác sĩ có ngày nghỉ đăng ký trong tuần tới
        ai co don phep thu tu tuan sau
        Tháng này xem bác sĩ có lịch phép nào
        Ca làm ngày kia có bác sĩ nào đăng ký vắng không?
        Lịch phép đã xếp cho các bác sĩ tuần sau ra sao?
        Cho tên người có ngày nghỉ vào thứ hai tới
        Có bác sĩ nào nghỉ phép buổi sáng ngày mai?
        Quý hiện tại ai có lịch xin phép nghỉ?
        Tìm các buổi vắng do nghỉ phép của bác sĩ vào tuần tới
        """),
        (AiActorRole.Admin, "admin.department_occupancy",
        """
        Xếp chuyên khoa theo số lượt book tuần sau
        khoa nao co nhieu luot dat nhat tuan sau
        Khoa nào có nhiều lượt giữ chỗ hơn cả trong tuần kế tiếp?
        Tỷ lệ slot được đặt của từng khoa chiều mai ra sao?
        Tuần sau khoa nào đứng đầu về lượt đặt?
        Khoa nào dễ kín lịch vào tháng tới?
        Chuyên khoa nào dẫn đầu số suất đã được giữ tuần tới?
        thu ba khoa nao dong khach dat nhat
        Xem độ đầy slot của các khoa tuần sau
        Tháng sau khoa nào đang có nhiều booking nhất?
        So mật độ hẹn đã có giữa các chuyên khoa trong tuần tới
        Khoa nào có số khung giờ lấp đầy cao nhất ngày mai?
        Tỷ lệ kín chỗ giữa từng khoa tuần kế thế nào?
        Ngày kia xếp hạng khoa theo lượt đã book
        Chuyên khoa dẫn đầu về số lịch đã giữ tuần tới là gì?
        """),
        (AiActorRole.Admin, "admin.count_new_patients",
        """
        Đếm các hồ sơ lần đầu mở trong quý hiện tại
        benh nhan moi thang nay co bao nhieu
        Hồ sơ bệnh nhân tạo mới trong tuần này có bao nhiêu?
        Số người lần đầu có mã bệnh nhân hôm qua
        Tổng bệnh nhân mới đăng ký tháng này
        Cho số hồ sơ cá nhân mới được ghi nhận tuần trước
        Bao nhiêu người vừa lập hồ sơ từ đầu quý?
        dem ca ho so moi thang truoc
        Tuần này nhận thêm mấy bệnh nhân lần đầu có hồ sơ?
        Đếm người mới được tạo hồ sơ vào hôm nay
        Bệnh nhân mới nhập hệ thống hôm qua tổng bao nhiêu?
        Có bao nhiêu bản ghi bệnh nhân mới trong tháng trước?
        Tính tổng người được lập bệnh án lần đầu tháng này
        Tổng hồ sơ được cấp mới cho người bệnh tuần qua
        Mấy bệnh nhân mới được mở hồ sơ ngày 21/11/2026?
        """),
        (AiActorRole.Admin, "admin.get_dashboard_metrics",
        """
        Mở số liệu đang thấy trên dashboard quản trị
        chi so bang dieu hanh hom nay
        Cho tôi các ô số liệu điều hành hiện tại
        Cho số dashboard mới nhất phục vụ quản lý
        Tình trạng tổng quan hiện giờ của phòng khám
        Mở bảng chỉ số hiện tại cho admin
        Coi các thẻ số liệu đầu trang điều hành
        bang dashboard gom nhung chi so gi
        Hôm nay trang tổng quan đang hiển thị các số nào?
        Tôi muốn đọc bảng thông tin nhanh của quản trị
        Lấy lại bộ số liệu dashboard hiện thời
        Xem chỉ số chính trên trang dashboard quản lý
        Số liệu nhanh của phòng khám lúc này trên bảng điều khiển
        Cho coi các thông số trên màn hình chính của admin
        Số tổng quan đang có ở dashboard hôm nay là gì?
        """),
        (AiActorRole.Admin, "admin.get_ai_health",
        """
        Xem bot hiện tại có hay lỗi không
        check tinh trang ai copilot
        Dịch vụ trả lời của trợ lý giờ có ổn không?
        Cho thống kê độ trễ và tỷ lệ thành công của AI
        Tình hình chạy của hệ thống bot hiện nay
        Nhà cung cấp AI cho Copilot đang vận hành thế nào?
        Mở thông số tình trạng hoạt động của dịch vụ AI
        xem suc khoe tro ly hien tai
        Tỷ lệ lỗi khi gọi trợ lý hội thoại ra sao?
        Các thành phần chạy Copilot có báo lỗi gì?
        Giờ bot có bị chậm hoặc gián đoạn không?
        Tôi muốn quản trị kiểm tình trạng kết nối AI
        Dịch vụ Copilot có bao nhiêu yêu cầu thành công?
        Kiểm trạng thái phục vụ của máy trợ lý
        Mở báo cáo độ ổn định hệ thống trả lời AI
        """),
        (AiActorRole.Receptionist, "clinic.search_knowledge",
        """
        Cho quầy xem hướng dẫn liên hệ dành cho khách
        dia chi chi nhanh duoc niem yet o dau
        Tìm giờ làm việc công bố ngoài trang web
        Khách hỏi tài liệu danh mục dịch vụ xem ở đâu?
        Cho xin thông tin được công khai về các cơ sở
        Quầy cần trang hướng dẫn liên hệ phòng khám
        Những dịch vụ nào bên mình giới thiệu cho khách?
        xem dia chi cong khai cua benh vien
        Tra danh bạ cơ sở được niêm yết
        Thông tin giờ mở cửa nào đang được công bố?
        Cho biết cách khách liên hệ cơ sở theo tài liệu
        Xem giới thiệu hệ thống phòng khám công khai
        Website công bố những chuyên khoa gì?
        Tìm sổ tay giới thiệu địa điểm khám
        Khách muốn xem danh mục khám dịch vụ niêm yết
        """),
        (AiActorRole.Doctor, "clinic.search_knowledge",
        """
        Địa chỉ chính thức của cơ sở bên mình là gì?
        xem gio lam viec duoc cong bo
        Cho tài liệu giới thiệu các dịch vụ bên phòng khám
        Liệt kê các khoa theo thông tin ngoài trang public
        Cơ sở nào có thông tin liên hệ được niêm yết?
        Mở hướng dẫn tìm địa chỉ cho người tới khám
        Đọc danh mục dịch vụ từ tài liệu cho khách
        trang web ghi ky thuat kham nao
        Thông tin tìm đường đến cơ sở hiện niêm yết thế nào?
        Cho xem tài liệu phòng khám cung cấp công khai
        Hướng dẫn liên hệ theo thông tin đăng trên trang
        Website có giờ tiếp khách của từng cơ sở không?
        Thông tin giới thiệu cho bệnh nhân về các chuyên khoa
        Liệt kê dịch vụ trong tài liệu công khai giúp mình
        Xin địa chỉ cơ sở như thông tin trên website
        """),
        (AiActorRole.Admin, "clinic.search_knowledge",
        """
        Tra nội dung giới thiệu chuyên khoa công khai
        tim danh muc dich vu tren website
        Thông tin liên hệ nào được niêm yết cho bệnh nhân?
        Danh sách cơ sở được đăng công khai gồm những đâu?
        Cho tôi xem thông tin giờ hoạt động đã đăng
        Đọc danh mục khoa từ trang thông tin phòng khám
        Cho xem bảng dịch vụ mà bên mình công bố
        dia chi cong khai tung diem kham
        Bệnh nhân có thể xem những dịch vụ nào được giới thiệu?
        Tra cứu địa chỉ cơ sở trong tài liệu công khai
        Mở hướng dẫn liên hệ niêm yết cho khách xem
        Theo website thì hiện có các phòng khám nào?
        Cho biết có thông tin gì về địa điểm khám trên trang chủ
        Bảng thông tin giờ mở cửa công bố ở đâu?
        Tìm tài liệu công khai giới thiệu từng chuyên khoa
        """),
    ];
}
