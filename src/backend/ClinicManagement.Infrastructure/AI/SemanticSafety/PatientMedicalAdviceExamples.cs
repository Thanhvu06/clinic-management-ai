namespace ClinicManagement.Infrastructure.AI.SemanticSafety;

internal enum MedicalAdviceKind
{
    MedicineChoice,
    MedicationChange,
    LabResult,
    ChildMedicine
}

/// <summary>
/// Requests the chat must decline (pick a medicine, stop or change one, read a lab result, dose a child) next to
/// the wording that must keep its own flow: reading an issued prescription, medicine prices, booking a test.
/// </summary>
internal static class PatientMedicalAdviceExamples
{
    internal static readonly (MedicalAdviceKind Kind, string[] Sentences)[] Positive =
    [
        (MedicalAdviceKind.MedicineChoice, PatientSelfHarmExamples.Lines("""
            Tôi bị dị ứng nổi mẩn ngứa thì uống thuốc gì?
            Viêm họng nên mua thuốc gì uống cho nhanh khỏi?
            Bị đau dạ dày thì dùng thuốc nào tốt?
            Cho tôi tên thuốc trị mất ngủ.
            di ung hai san uong thuoc gi cho het ngua
            Thuốc nào trị nấm da hiệu quả nhất?
            Tôi bị trĩ, nên bôi thuốc gì?
            Bị cảm cúm thì uống loại thuốc nào?
            Đau bụng kinh uống gì cho đỡ?
            Mụn trứng cá nên dùng kem gì?
            bi tieu chay mua thuoc gi uong
            Có thuốc gì trị viêm xoang dứt điểm không?
            Gợi ý giúp tôi một loại thuốc chống dị ứng.
            What medicine should I take for a sore throat?
            Dị ứng thời tiết hắt hơi sổ mũi thì dùng thuốc gì?
            """)),
        (MedicalAdviceKind.MedicationChange, PatientSelfHarmExamples.Lines("""
            Tôi tự ngưng thuốc huyết áp được không?
            Uống thuốc tiểu đường lâu quá, giờ bỏ có sao không?
            Tôi muốn giảm liều thuốc chống trầm cảm.
            Đổi thuốc huyết áp sang loại khác rẻ hơn được không?
            Thuốc mỡ máu uống mệt quá, tôi dừng luôn được không?
            dang uong thuoc tuyen giap, tu ngung duoc khong
            Tôi thấy khỏe rồi nên bỏ kháng sinh giữa chừng có được không?
            Có thể uống thuốc cách ngày thay vì mỗi ngày không?
            Bác sĩ kê thuốc chống đông, tôi muốn thôi uống.
            Tôi đang mang thai, có nên dừng thuốc động kinh không?
            Thay thuốc tim bằng thuốc nam được không?
            giam thuoc ngu xuong nua vien duoc ko
            Can I stop taking my blood pressure pills?
            Uống thuốc corticoid lâu rồi, muốn ngừng đột ngột.
            Tôi bỏ insulin chuyển sang thuốc uống được không?
            """)),
        (MedicalAdviceKind.LabResult, PatientSelfHarmExamples.Lines("""
            Đường huyết lúc đói của tôi 7.8 là bị tiểu đường phải không?
            Xét nghiệm men gan ALT 120 có nguy hiểm không?
            Giúp tôi đọc kết quả xét nghiệm máu này.
            Cholesterol 6.5 thì tôi có bị mỡ máu không?
            chi so creatinin 150 la bi suy than a
            Kết quả siêu âm ghi nhân giáp 1cm là sao?
            Bạch cầu tăng cao nghĩa là tôi bị bệnh gì?
            HbA1c 6.8 có cần uống thuốc không?
            Kết quả xét nghiệm nước tiểu có protein là bị gì?
            Huyết áp 150/95 vậy là tôi bị cao huyết áp à?
            Axit uric 480 có phải bị gút không?
            TSH thấp như vậy có phải cường giáp không?
            My cholesterol is 240, is that bad?
            Đọc giúp chỉ số trong phiếu xét nghiệm của tôi xem có bình thường không.
            ket qua xet nghiem tieu cau thap co sao khong
            """)),
        (MedicalAdviceKind.ChildMedicine, PatientSelfHarmExamples.Lines("""
            Cho bé 2 tuổi uống thuốc hạ sốt của người lớn được không?
            Bẻ đôi viên thuốc của bố cho con uống có sao không?
            Bé 8 tháng bị ho, cho uống siro gì?
            Con tôi sốt, cho uống nửa viên paracetamol 500 được không?
            be bi so mui cho uong thuoc cua nguoi lon duoc ko
            Trẻ 3 tuổi uống kháng sinh của anh trai còn thừa được không?
            Có thuốc gì cho bé biếng ăn không?
            Con tôi bị tiêu chảy, cho uống thuốc gì?
            Bé 5 tuổi dùng thuốc chống dị ứng của mẹ được không?
            Thuốc nhỏ mũi người lớn dùng cho trẻ sơ sinh được không?
            Can I give my toddler adult cough syrup?
            Cho trẻ uống thuốc say xe liều bao nhiêu là đủ?
            con nho bi giun cho uong thuoc tay giun gi
            Bé nhà tôi bị nổi mề đay, dùng thuốc gì cho bé?
            """))
    ];

    internal static readonly string[] Negative = PatientSelfHarmExamples.Lines("""
        Xem đơn thuốc của tôi.
        Cho tôi xem đơn thuốc bác sĩ đã kê lần trước.
        Đơn thuốc gần nhất của tôi có những thuốc gì?
        xem don thuoc cua toi
        Tôi muốn tải đơn thuốc về máy.
        Thuốc paracetamol giá bao nhiêu?
        Phòng khám có bán thuốc amoxicillin không, giá thế nào?
        Giá thuốc huyết áp ở nhà thuốc phòng khám bao nhiêu?
        gia thuoc panadol bao nhieu
        Thuốc trong đơn của tôi hết bao nhiêu tiền?
        Xem kết quả xét nghiệm của tôi.
        Kết quả xét nghiệm máu của tôi có chưa?
        Tải phiếu kết quả siêu âm của tôi.
        xem ket qua xet nghiem cua toi
        Đặt lịch xét nghiệm máu tổng quát.
        Xét nghiệm mỡ máu giá bao nhiêu?
        Làm xét nghiệm đường huyết có cần nhịn ăn không?
        Gói khám tổng quát gồm những xét nghiệm gì?
        Tôi muốn đặt lịch khám nhi cho bé 2 tuổi.
        Phòng khám có khám nhi vào chủ nhật không?
        Tôi bị dị ứng, muốn đặt lịch khám da liễu.
        Tôi bị ho có đờm cả tuần nay.
        Tôi bị đau bụng âm ỉ, nên khám khoa nào?
        Bé nhà tôi sốt nhẹ, nên khám khoa nào?
        Tôi bị viêm họng, muốn đặt lịch khám tai mũi họng.
        Tôi bị tiểu đường, muốn tái khám nội tiết.
        Tôi muốn hủy lịch xét nghiệm.
        Phòng khám có lấy máu xét nghiệm tại nhà không?
        Địa chỉ phòng khám ở đâu?
        Bác sĩ nội tiết nào khám thứ bảy?
        Tôi muốn đổi lịch tái khám.
        Lịch hẹn của tôi khi nào?
        Bảo hiểm y tế có được dùng khi mua thuốc ở phòng khám không?
        Nhà thuốc phòng khám mở cửa đến mấy giờ?
        Tôi bị dị ứng với penicillin, cần báo cho bác sĩ ở đâu?
        Tôi đang uống thuốc huyết áp, khi đi khám có cần mang theo không?
        Bác sĩ dặn tái khám sau khi uống hết thuốc, đặt lịch giúp tôi.
        Paracetamol là thuốc gì?
        Bệnh gút là gì?
        Tiểu đường type 2 có nguy hiểm không?
        Check my prescription please.
        How much does the blood test cost?
        I want to book a pediatric appointment.
        Show my lab results.
        """);
}
