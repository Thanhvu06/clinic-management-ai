using ClinicManagement.Domain.Enums;

namespace ClinicManagement.Infrastructure.Persistence.Survey;

internal sealed record SurveyMedicine(string Code, int Quantity, string Dosage, string Frequency, int Days);

internal sealed record SurveyCase(string Reason, string Code, string Diagnosis, string Findings, string Plan,
    string? ServiceCode, string? Indication, SurveyMedicine[] Medicines);

internal static class SurveyCatalog
{
    private static readonly string[] Wards =
    [
        "Phường Phú Cường, Thủ Dầu Một", "Phường Hiệp Thành, Thủ Dầu Một", "Phường Phú Hòa, Thủ Dầu Một",
        "Phường Chánh Nghĩa, Thủ Dầu Một", "Phường Dĩ An, Dĩ An", "Phường Đông Hòa, Dĩ An",
        "Phường Lái Thiêu, Thuận An", "Phường An Phú, Thuận An", "Phường Mỹ Phước, Bến Cát",
        "Phường Uyên Hưng, Tân Uyên", "Phường Tân Định, Bến Cát", "Phường Bình Hòa, Thuận An"
    ];

    private static readonly string[] Streets =
    [
        "Yersin", "Cách Mạng Tháng Tám", "Đại lộ Bình Dương", "Nguyễn Văn Tiết", "Lê Hồng Phong", "Phú Lợi",
        "Huỳnh Văn Lũy", "Trần Hưng Đạo", "Nguyễn An Ninh", "Hùng Vương", "Bùi Quốc Khánh", "Ngô Quyền"
    ];

    internal static string Address(int index) =>
        $"Số {12 + index * 7 % 180} đường {Streets[index % Streets.Length]}, {Wards[index * 5 % Wards.Length]}, Bình Dương";

    // Adults first, then children registered by a parent; ages spread over every adult decade.
    internal static readonly (string Name, Gender Gender, int Age)[] People =
    [
        ("Trần Thị Ngọc Bích", Gender.Female, 34), ("Nguyễn Văn Lực", Gender.Male, 52), ("Lê Thị Hồng Nhung", Gender.Female, 27),
        ("Phạm Quang Vinh", Gender.Male, 45), ("Võ Thị Kim Oanh", Gender.Female, 61), ("Huỳnh Tấn Phát", Gender.Male, 38),
        ("Đặng Thị Thu Thủy", Gender.Female, 49), ("Ngô Minh Trí", Gender.Male, 23), ("Bùi Thị Lan Anh", Gender.Female, 31),
        ("Trương Văn Hậu", Gender.Male, 67), ("Lâm Thị Mỹ Duyên", Gender.Female, 29), ("Phan Văn Khánh", Gender.Male, 56),
        ("Đỗ Thị Hạnh", Gender.Female, 72), ("Hồ Văn Thắng", Gender.Male, 41), ("Châu Ngọc Trâm", Gender.Female, 25),
        ("Nguyễn Hữu Lộc", Gender.Male, 35), ("Lý Thị Thanh Tuyền", Gender.Female, 44), ("Trần Công Danh", Gender.Male, 59),
        ("Mai Thị Xuân", Gender.Female, 66), ("Đinh Văn Sang", Gender.Male, 30), ("Tô Thị Bảo Ngọc", Gender.Female, 22),
        ("Vương Đức Tài", Gender.Male, 48), ("Lê Thị Cẩm Tú", Gender.Female, 37), ("Nguyễn Thành Nhân", Gender.Male, 63),
        ("Phạm Thị Diệu Linh", Gender.Female, 32), ("Kiều Văn Quý", Gender.Male, 54), ("Trịnh Thị Phương", Gender.Female, 58),
        ("Đoàn Minh Hiếu", Gender.Male, 28), ("Võ Hoàng Yến", Gender.Female, 40), ("Lương Văn Tâm", Gender.Male, 70),
        ("Nguyễn Thị Kiều Trang", Gender.Female, 26), ("Hà Quốc Bảo", Gender.Male, 33), ("Dương Thị Thu Hà", Gender.Female, 51),
        ("Tạ Văn Phúc", Gender.Male, 46), ("Cao Thị Ánh Tuyết", Gender.Female, 39), ("Lê Văn Hòa", Gender.Male, 75),
        ("Quách Thị Ngân", Gender.Female, 43), ("Phùng Minh Khoa", Gender.Male, 21), ("Trần Thị Mỹ Hạnh", Gender.Female, 55),
        ("Nguyễn Duy Khang", Gender.Male, 9), ("Phạm Ngọc Hân", Gender.Female, 6), ("Lê Gia Huy", Gender.Male, 4),
        ("Võ Bảo Trâm", Gender.Female, 11), ("Huỳnh Minh Khôi", Gender.Male, 7), ("Đặng Khánh Linh", Gender.Female, 3),
        ("Bùi Anh Khoa", Gender.Male, 13), ("Trần Ngọc Diệp", Gender.Female, 8), ("Ngô Tuấn Kiệt", Gender.Male, 5)
    ];

    private static readonly string[] CancelReasons =
    [
        "Bận công việc đột xuất, xin hủy lịch", "Đã đỡ bệnh nên không đến khám", "Trùng lịch đưa con đi học",
        "Đi công tác xa, sẽ đặt lại sau", "Người nhà nhập viện nên không sắp xếp được"
    ];

    internal static string CancelReason(int index) => CancelReasons[index % CancelReasons.Length];

    private static readonly Dictionary<string, SurveyCase[]> Cases = new()
    {
        ["SP01"] =
        [
            new("Sốt nhẹ, ho khan và đau họng 3 ngày", "J06.9", "Viêm đường hô hấp trên cấp", "Họng đỏ nhẹ, phổi không ran", "Nghỉ ngơi, uống nhiều nước, dùng thuốc theo đơn", null, null,
                [new("MED01", 10, "1 viên/lần", "2 lần/ngày khi sốt", 5), new("MED23", 10, "1 viên/lần", "2 lần/ngày sau ăn", 5)]),
            new("Mệt mỏi kéo dài, ăn ngủ kém 2 tuần", "R53", "Mệt mỏi", "Thể trạng trung bình, chưa ghi nhận bất thường", "Xét nghiệm máu, điều chỉnh sinh hoạt", "LAB-CBC", "Mệt mỏi kéo dài, kiểm tra công thức máu",
                [new("MED26", 14, "1 viên/lần", "1 lần/ngày sau ăn sáng", 14)]),
            new("Khám sức khỏe định kỳ và kiểm tra mỡ máu", "E78.5", "Rối loạn lipid máu", "Thừa cân nhẹ, huyết áp bình thường", "Ăn giảm chất béo, tập thể dục, tái khám sau 1 tháng", "LAB-LIPID", "Tầm soát rối loạn mỡ máu",
                [new("MED17", 28, "1 viên/lần", "1 lần/ngày buổi tối", 28)]),
            new("Đau thượng vị âm ỉ sau ăn 1 tuần", "K29.7", "Viêm dạ dày", "Ấn đau nhẹ vùng thượng vị", "Ăn đúng giờ, tránh cay nóng, dùng thuốc theo đơn", null, null,
                [new("MED04", 14, "1 viên/lần", "1 lần/ngày trước ăn sáng 30 phút", 14)])
        ],
        ["SP02"] =
        [
            new("Trẻ sốt 38,5 độ, sổ mũi 2 ngày", "J06.9", "Viêm đường hô hấp trên cấp ở trẻ", "Họng đỏ, phổi trong", "Hạ sốt khi trên 38,5 độ, theo dõi dấu hiệu nặng", null, null,
                [new("MED01", 6, "1/2 viên/lần", "Khi sốt, cách 6 giờ", 3)]),
            new("Trẻ đau họng, ho có đờm 4 ngày", "J02.9", "Viêm họng cấp", "Amidan sưng nhẹ", "Súc họng nước muối, uống thuốc theo đơn", "LAB-CBC", "Đánh giá tình trạng nhiễm trùng ở trẻ",
                [new("MED22", 10, "1 gói/lần", "2 lần/ngày", 5)]),
            new("Trẻ tiêu chảy 3 lần/ngày, ăn kém", "A09.9", "Tiêu chảy cấp", "Không mất nước", "Bù nước bằng Oresol, ăn mềm", null, null,
                [new("MED20", 6, "1 gói pha 200 ml", "Uống sau mỗi lần đi ngoài", 3)]),
            new("Khám theo dõi tăng trưởng định kỳ", "Z00.1", "Khám sức khỏe trẻ em định kỳ", "Phát triển phù hợp lứa tuổi", "Tư vấn dinh dưỡng, hẹn khám định kỳ", null, null, [])
        ],
        ["SP03"] =
        [
            new("Kinh nguyệt không đều 2 tháng gần đây", "N92.6", "Kinh nguyệt không đều", "Khám phụ khoa chưa ghi nhận bất thường", "Siêu âm, theo dõi chu kỳ", "US-ABD", "Siêu âm đánh giá tử cung, phần phụ",
                [new("MED27", 30, "1 viên/lần", "1 lần/ngày sau ăn sáng", 30)]),
            new("Tư vấn biện pháp tránh thai", "Z30.0", "Tư vấn tránh thai", "Sức khỏe sinh sản bình thường", "Tư vấn các biện pháp phù hợp", null, null, []),
            new("Ngứa, khí hư bất thường 1 tuần", "N76.0", "Viêm âm đạo cấp", "Niêm mạc đỏ nhẹ", "Vệ sinh đúng cách, dùng thuốc theo đơn", null, null,
                [new("MED09", 10, "1 viên/lần", "1 lần/ngày", 10)])
        ],
        ["SP04"] =
        [
            new("Nổi mẩn đỏ, ngứa hai cẳng tay 1 tuần", "L20.9", "Viêm da cơ địa", "Mảng đỏ khô vùng cẳng tay", "Dưỡng ẩm, tránh xà phòng mạnh", null, null,
                [new("MED13", 10, "1 viên/lần", "1 lần/ngày buổi tối", 10), new("MED30", 1, "Bôi lớp mỏng", "2 lần/ngày", 14)]),
            new("Mụn viêm vùng mặt kéo dài 2 tháng", "L70.0", "Mụn trứng cá", "Mụn viêm rải rác hai má", "Chăm sóc da đúng cách, tái khám sau 4 tuần", null, null,
                [new("MED30", 1, "Bôi lớp mỏng", "1 lần/ngày buổi tối", 28)]),
            new("Nổi mề đay toàn thân sau ăn hải sản", "L50.9", "Mày đay", "Sẩn phù rải rác thân mình", "Tránh dị nguyên, dùng thuốc kháng dị ứng", "LAB-CBC", "Đánh giá phản ứng dị ứng toàn thân",
                [new("MED06", 10, "1 viên/lần", "1 lần/ngày", 10)])
        ],
        ["SP05"] =
        [
            new("Đau họng, nuốt vướng 3 ngày", "J02.9", "Viêm họng cấp", "Họng đỏ, amidan không mủ", "Súc họng, uống thuốc theo đơn", null, null,
                [new("MED01", 10, "1 viên/lần", "2 lần/ngày", 5), new("MED22", 10, "1 gói/lần", "2 lần/ngày", 5)]),
            new("Hắt hơi, chảy mũi trong mỗi sáng", "J30.4", "Viêm mũi dị ứng", "Niêm mạc mũi nhợt, phù nề", "Rửa mũi nước muối, tránh bụi", null, null,
                [new("MED06", 14, "1 viên/lần", "1 lần/ngày", 14)]),
            new("Ho kéo dài 3 tuần kèm khàn tiếng", "J20.9", "Viêm phế quản cấp", "Phổi ran rít rải rác", "Chụp phim phổi, dùng thuốc theo đơn", "IMG-CXR", "Ho kéo dài, loại trừ tổn thương phổi",
                [new("MED23", 15, "1 viên/lần", "3 lần/ngày", 5)])
        ],
        ["SP06"] =
        [
            new("Tái khám tăng huyết áp theo hẹn", "I10", "Tăng huyết áp vô căn", "HA 145/90 mmHg", "Dùng thuốc đều, giảm muối, đo HA tại nhà", null, null,
                [new("MED08", 30, "1 viên/lần", "1 lần/ngày buổi sáng", 30)]),
            new("Hồi hộp, tim đập nhanh từng cơn", "I49.9", "Rối loạn nhịp tim", "Nhịp tim không đều nhẹ", "Đo điện tâm đồ, hạn chế cà phê", "IMG-ECG", "Hồi hộp, kiểm tra nhịp tim",
                [new("MED16", 30, "1 viên/lần", "1 lần/ngày", 30)]),
            new("Đau tức ngực khi gắng sức", "R07.4", "Đau ngực chưa rõ nguyên nhân", "Tim đều, chưa nghe tiếng thổi", "Làm điện tâm đồ, theo dõi triệu chứng", "IMG-ECG", "Đau ngực khi gắng sức, đánh giá tim mạch", [])
        ],
        ["SP07"] =
        [
            new("Đau khớp gối khi lên xuống cầu thang", "M17.9", "Thoái hóa khớp gối", "Lạo xạo khớp gối hai bên", "Giảm cân, tập vận động nhẹ, dùng thuốc theo đơn", "LAB-RFT", "Đánh giá chức năng thận trước khi dùng thuốc giảm đau",
                [new("MED03", 10, "1 viên/lần", "2 lần/ngày sau ăn", 5), new("MED27", 30, "1 viên/lần", "1 lần/ngày", 30)]),
            new("Đau thắt lưng sau khi mang vác nặng", "M54.5", "Đau thắt lưng", "Co cứng cơ cạnh sống thắt lưng", "Nghỉ ngơi, chườm ấm, tập vật lý trị liệu", null, null,
                [new("MED03", 10, "1 viên/lần", "2 lần/ngày sau ăn", 5)]),
            new("Đau vai phải, khó giơ tay 2 tuần", "M75.1", "Hội chứng chóp xoay", "Hạn chế dạng vai phải", "Tập phục hồi chức năng vai", null, null,
                [new("MED03", 10, "1 viên/lần", "2 lần/ngày sau ăn", 5)])
        ],
        ["SP08"] =
        [
            new("Đau đầu vùng trán chiều tối 2 tuần", "G44.2", "Đau đầu do căng thẳng", "Khám thần kinh chưa ghi nhận dấu hiệu khu trú", "Ngủ đủ giấc, giảm căng thẳng", null, null,
                [new("MED01", 10, "1 viên/lần", "Khi đau, tối đa 3 lần/ngày", 5)]),
            new("Khó ngủ, hay thức giấc giữa đêm 1 tháng", "G47.0", "Mất ngủ", "Thể trạng ổn", "Vệ sinh giấc ngủ, hạn chế điện thoại buổi tối", null, null,
                [new("MED26", 14, "1 viên/lần", "1 lần/ngày", 14)]),
            new("Chóng mặt khi thay đổi tư thế 3 ngày", "R42", "Chóng mặt", "Không rung giật nhãn cầu", "Thay đổi tư thế từ từ, kiểm tra đường huyết", "LAB-GLU", "Chóng mặt, kiểm tra đường huyết",
                [new("MED26", 10, "1 viên/lần", "1 lần/ngày", 10)])
        ],
        ["SP09"] =
        [
            new("Tái khám đái tháo đường, kiểm tra đường huyết", "E11.9", "Đái tháo đường type 2", "Đường huyết mao mạch 8,2 mmol/L", "Dùng thuốc đều, ăn kiêng, tái khám sau 1 tháng", "LAB-GLU", "Theo dõi đường huyết lúc đói",
                [new("MED07", 30, "1 viên/lần", "2 lần/ngày sau ăn", 15)]),
            new("Mệt mỏi, tăng cân, sợ lạnh 1 tháng", "E03.9", "Suy giáp", "Da khô, mạch chậm nhẹ", "Siêu âm tuyến giáp, theo dõi", "US-THY", "Đánh giá tuyến giáp", []),
            new("Tư vấn giảm cân và kiểm soát cân nặng", "E66.9", "Béo phì", "BMI 29", "Chế độ ăn giảm năng lượng, tăng vận động", "LAB-LIPID", "Đánh giá mỡ máu ở người thừa cân", [])
        ],
        ["SP10"] =
        [
            new("Đỏ mắt, chảy ghèn mắt trái 2 ngày", "H10.9", "Viêm kết mạc", "Kết mạc cương tụ", "Vệ sinh mắt, không dụi mắt", null, null,
                [new("MED09", 10, "1 viên/lần", "1 lần/ngày", 10)]),
            new("Nhìn xa mờ khi đọc bảng", "H52.1", "Cận thị", "Thị lực giảm khi nhìn xa", "Đo kính, hạn chế dùng thiết bị điện tử", null, null, []),
            new("Khô mắt, cộm mắt khi làm việc máy tính", "H04.1", "Khô mắt", "Phim nước mắt giảm", "Nghỉ mắt định kỳ, chớp mắt thường xuyên", null, null,
                [new("MED26", 10, "1 viên/lần", "1 lần/ngày", 10)])
        ],
        ["SP11"] =
        [
            new("Đau thượng vị, ợ chua sau ăn 1 tuần", "K21.9", "Trào ngược dạ dày thực quản", "Ấn đau thượng vị", "Không nằm ngay sau ăn, dùng thuốc theo đơn", "US-ABD", "Đau thượng vị, siêu âm ổ bụng tổng quát",
                [new("MED04", 14, "1 viên/lần", "1 lần/ngày trước ăn sáng", 14), new("MED19", 9, "1 viên/lần", "3 lần/ngày trước ăn", 3)]),
            new("Đầy bụng, khó tiêu kéo dài 5 ngày", "K29.7", "Viêm dạ dày", "Bụng mềm, ấn tức nhẹ", "Ăn chín uống sôi, chia nhỏ bữa ăn", null, null,
                [new("MED12", 10, "1 gói/lần", "2 lần/ngày sau ăn 1 giờ", 5)]),
            new("Táo bón 1 tuần, đi ngoài khó", "K59.0", "Táo bón", "Bụng mềm, không chướng", "Tăng chất xơ, uống đủ nước", null, null, [])
        ]
    };

    internal static SurveyCase Case(string specialtyCode, int variant)
    {
        var options = Cases[specialtyCode];
        return options[Math.Abs(variant) % options.Length];
    }

    // Uneven no-show weights per specialty so the per-department statistics differ clearly.
    internal static readonly Dictionary<string, int> NoShowWeight = new()
    {
        ["SP01"] = 3, ["SP02"] = 2, ["SP03"] = 4, ["SP04"] = 9, ["SP05"] = 5, ["SP06"] = 3,
        ["SP07"] = 6, ["SP08"] = 7, ["SP09"] = 3, ["SP10"] = 12, ["SP11"] = 6
    };
}
