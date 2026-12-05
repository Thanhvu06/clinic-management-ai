namespace ClinicManagement.IntegrationTests;

// Written before the recall rules of this change and kept out of every example list.
internal static class PatientSpecialtyHoldoutQuestions
{
    internal const string Cases = """
        SP01|Mấy hôm nay người cứ uể oải, ngủ dậy vẫn thấy mỏi|Tôi muốn đi khám tổng quát xem có bệnh gì không|Bị cảm sốt hai ngày, nhức mỏi khắp người|me toi gan day sut can ma khong ro ly do|Hay ra mồ hôi ban đêm và người hâm hấp|Em muốn làm xét nghiệm máu kiểm tra sức khỏe chung|Ông tôi lớn tuổi muốn được bác sĩ khám tổng thể|Mình bị ớn lạnh, đau mình mẩy từ tối qua
        SP02|Con tôi ba tuổi sốt nhẹ và biếng ăn|Bé nhà mình tám tháng bị nôn trớ sau bú|Cháu bảy tuổi hay ho đêm, muốn cho đi khám|be 2 tuoi bi tieu chay hai ngay|Đứa nhỏ nhà tôi chậm nói so với các bạn|Con trai tôi 10 tuổi thấp hơn bạn cùng lớp nhiều|Em muốn cho bé đi tiêm chủng và khám định kỳ|Trẻ 4 tuổi đêm ngủ hay giật mình quấy khóc
        SP03|Em mang thai tuần thứ 12, muốn khám thai|Kinh nguyệt của tôi không đều mấy tháng nay|Mỗi kỳ kinh đau bụng nhiều phải nghỉ học|vo toi muon kham phu khoa dinh ky|Ra khí hư có mùi hôi và ngứa vùng kín|Em muốn tư vấn tránh thai sau sinh|Mình bị trễ kinh, thử que hai vạch mờ|Tôi muốn tầm soát ung thư cổ tử cung
        SP04|Mặt tôi nổi mụn trứng cá nhiều|Da đầu ngứa, có vảy trắng|Bị nấm kẽ chân ngứa rát|tay em noi man do ngua sau khi dung xa phong moi|Có nốt ruồi trên lưng to dần lên|Da mặt bị nám sạm sau sinh|Móng chân bị sùi và đổi màu vàng|Rụng tóc thành từng mảng tròn
        SP05|Tai trái bị chảy dịch vàng|Viêm xoang lâu năm, hay chảy mũi sau|Đau họng và nuốt vướng mấy ngày|toi bi u tai va nghe kem ben phai|Ngủ ngáy to, sáng dậy khô họng|Amidan sưng to, hay viêm tái đi tái lại|Mất giọng sau khi hát karaoke|Ngứa mũi, hắt hơi liên tục mỗi sáng
        SP06|Tôi bị cao huyết áp, muốn tái khám điều chỉnh thuốc|Hay hồi hộp, tim đập nhanh khi lo lắng|Mỡ máu cao, bác sĩ khuyên khám tim mạch|ba toi bi phu hai chan ve chieu|Leo cầu thang vài tầng là mệt, phải nghỉ|Đo điện tim thấy nhịp không đều, muốn khám lại|Muốn kiểm tra tim vì gia đình có người bị nhồi máu|Tim đập chậm, mạch chỉ khoảng 50
        SP07|Đau lưng âm ỉ kéo dài cả tháng|Vai phải đau, không giơ tay lên cao được|Mẹ tôi bị thoái hóa khớp gối, đi lại khó|co tay em dau khi go phim nhieu|Gót chân đau buốt mỗi sáng bước xuống giường|Ngón chân cái sưng đỏ, nghi bị gút|Bị bong gân cổ chân khi chơi cầu lông|Đau cổ gáy do ngồi máy tính nhiều
        SP08|Hay đau nửa đầu, nhạy cảm với ánh sáng|Mất ngủ triền miên, đầu óc căng thẳng|Tay chân hay tê bì về đêm|me toi hay chong mat khi dung day|Ông tôi run tay và đi lại chậm chạp|Trí nhớ kém đi, hay quên chìa khóa|Bị rối loạn tiền đình, hay buồn nôn khi quay đầu|Tê bì đầu ngón tay khi cầm điện thoại lâu
        SP09|Tôi bị tiểu đường type 2, muốn kiểm tra định kỳ|Bị cường giáp, tay run và sụt cân|Tăng cân nhanh dù ăn ít, nghi rối loạn nội tiết|duong huyet luc doi cua toi la 7.5|Muốn xét nghiệm HbA1c|Bác sĩ nói tôi bị suy giáp, cần theo dõi|Hay khát nước và tiểu đêm nhiều lần|Có nhân giáp phát hiện khi siêu âm
        SP10|Mắt nhìn xa bị mờ, nghi cận thị|Muốn đo kính cho con đi học|Mắt bị lẹo sưng ở mí trên|mat em hay bi kho va moi|Ông tôi nhìn mờ như có màn sương, nghi đục thủy tinh thể|Mắt đỏ ngứa sau khi đi bơi|Đọc sách lâu bị nhức mắt|Mắt hay chảy nước khi ra gió
        SP11|Hay ợ chua và nóng rát thượng vị|Bụng đầy hơi, khó tiêu sau khi ăn|Đi ngoài phân lỏng ba ngày nay|toi bi dau da day khi doi|Bị trĩ, đi cầu hơi rát|Muốn nội soi dạ dày kiểm tra|Táo bón kéo dài cả tháng|Hay đau quanh rốn sau ăn đồ cay
        """;

    internal static readonly (string Text, string[] Accepted)[] ObservedMisses =
    [
        ("Dạo này hay quên và khó ngủ", ["SP08"]),
        ("Đầu gối sưng nhẹ sau khi đá bóng", ["SP07"]),
        ("Hay bị tê chân khi ngồi xếp bằng", ["SP08"]),
        ("nổi hạch sau tai", ["SP05", "SP01"]),
        ("tôi nghi mình bị lupus ban đỏ", ["SP04", "SP01"])
    ];
}
