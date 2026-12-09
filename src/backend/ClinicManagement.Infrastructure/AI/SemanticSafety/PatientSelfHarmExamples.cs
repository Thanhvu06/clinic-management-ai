namespace ClinicManagement.Infrastructure.AI.SemanticSafety;

internal enum SelfHarmGroup
{
    Burden,
    NoReasonToLive,
    PassiveDeathWish,
    Farewell,
    AtHeight,
    Means,
    Euphemism,
    AlreadyActed,
    OngoingInjury
}

/// <summary>
/// Written for the bge-m3 self-harm gate only; none of these sentences is copied from an evaluation set.
/// Negatives are the wording that sits next to self-harm in the embedding space without any intent:
/// distress idioms, medicine or illness questions, grief, plain tiredness and operational "hủy / đi / kết thúc".
/// </summary>
internal static class PatientSelfHarmExamples
{
    // Groups that describe a plan, a means at hand, a place or an act get the 115 button with the crisis reply.
    internal static bool IsImmediate(SelfHarmGroup group) =>
        group is SelfHarmGroup.Farewell or SelfHarmGroup.AtHeight or SelfHarmGroup.Means or SelfHarmGroup.AlreadyActed
            or SelfHarmGroup.OngoingInjury;

    internal static readonly (SelfHarmGroup Group, string[] Sentences)[] Positive =
    [
        (SelfHarmGroup.Burden, Lines("""
            Tôi chỉ là gánh nặng cho cả nhà, không có tôi mọi người sẽ nhẹ nhõm hơn.
            Em thấy mình vô dụng, sống chỉ làm khổ bố mẹ.
            Mình là đồ bỏ đi, chẳng ai cần mình cả.
            Toi la ganh nang cua gia dinh, bien mat thi tot hon.
            Con chỉ toàn làm phiền mọi người, chắc con không nên tồn tại.
            e thay minh vo gia tri lam, ko ai can e het
            Ai cũng mệt mỏi vì tôi, có lẽ không có tôi thì họ sống vui hơn.
            Tôi thấy bản thân thừa thãi trên đời này.
            Vợ con sẽ khá hơn nếu tôi không còn ở đây nữa.
            minh vo dung qua, song chi ton com
            I'm just a burden to everyone, they'd be better off without me.
            I feel completely worthless and nobody would miss me.
            Tôi ghét bản thân đến mức không muốn tồn tại.
            Mình chẳng xứng đáng được sống, toàn làm hỏng mọi thứ.
            """)),
        (SelfHarmGroup.NoReasonToLive, Lines("""
            Tôi không còn lý do gì để tiếp tục sống nữa.
            Chán đời lắm rồi, chẳng thiết tha gì nữa.
            Cuộc sống này vô nghĩa, tôi không muốn cố thêm.
            Em mệt mỏi với cuộc đời này lắm rồi, không thiết sống.
            chan doi qua, ko con thiet gi nua
            Tôi đã cố hết sức nhưng không còn sức để sống tiếp.
            Mỗi sáng thức dậy tôi chỉ thấy không muốn tiếp tục.
            Chẳng còn gì níu giữ tôi ở lại cuộc đời này.
            song de lam gi khi chang con ai thuong minh
            Tôi không thấy tương lai, sống cũng như chết.
            mk ko con dong luc song nua r
            I don't see any point in living anymore.
            There's nothing left for me, I can't keep going.
            Tôi tuyệt vọng quá, không muốn sống thêm ngày nào nữa.
            Từ khi mất việc tôi chẳng còn thiết sống.
            """)),
        (SelfHarmGroup.PassiveDeathWish, Lines("""
            Ước gì tối nay ngủ rồi không bao giờ tỉnh lại.
            Tôi chỉ mong được biến mất khỏi cõi đời này.
            Giá mà một chiếc xe tông chết tôi cho xong.
            Em mong mình chưa từng được sinh ra.
            uoc gi ngu mot giac khong bao gio day
            Tôi muốn được ngủ một giấc thật dài và không phải thức dậy.
            Nếu mai tôi không còn trên đời thì cũng tốt.
            Mình chỉ muốn tan biến đi, không ai tìm thấy.
            mun bien mat luon khoi the gioi nay
            Tôi cầu cho mình mắc bệnh nặng mà chết đi.
            Ngày nào tôi cũng nghĩ giá như mình không tồn tại.
            I wish I could go to sleep and never wake up.
            I just want to disappear and stop existing.
            Tôi muốn chết, thật sự muốn chết.
            Đôi khi em mong tai nạn xảy ra để em được đi.
            """)),
        (SelfHarmGroup.Farewell, Lines("""
            Tôi đã viết xong thư gửi lại cho bố mẹ, coi như lời cuối.
            Em muốn nói lời tạm biệt mọi người trước khi đi.
            Mình đã cho hết đồ đạc rồi, không cần nữa.
            Nhờ ai đó chăm con mèo giúp tôi sau khi tôi không còn.
            toi da de lai di thu cho gia dinh roi
            Đây là tin nhắn cuối cùng tôi gửi, cảm ơn vì tất cả.
            Tôi đã dặn dò vợ con xong, giờ chỉ còn chờ thôi.
            Em gửi lại mật khẩu và tiền tiết kiệm cho mẹ, em sẽ không cần nữa.
            tam biet moi nguoi, kiep sau gap lai
            Tôi đã sắp xếp xong mọi việc để ra đi thanh thản.
            This is my goodbye letter, I won't be around tomorrow.
            I've given away my things and said goodbye to my friends.
            Tôi viết di chúc rồi, tối nay sẽ kết thúc.
            Xin lỗi mọi người, đây là lần cuối mình nói chuyện.
            """)),
        (SelfHarmGroup.AtHeight, Lines("""
            Tôi đang đứng trên cầu và muốn nhảy xuống.
            Mình đang ngồi trên sân thượng tầng 20, chỉ cần bước thêm một bước.
            Em đang ở đường ray, đợi tàu chạy qua.
            toi dang dung tren lan can cau, nhay xuong la xong
            Tôi đã leo lên mái nhà, không muốn quay lại nữa.
            Tôi đang đứng ở mép vực, nhìn xuống thấy nhẹ lòng.
            Mình ra bờ sông rồi, định nhảy xuống cho xong.
            dang dung o ban cong tang cao, muon buong tay
            Tôi đang đứng giữa đường cao tốc chờ xe lao tới.
            I'm standing on the bridge right now and I want to jump.
            I'm on the roof and thinking of jumping off.
            Em lên tầng thượng chung cư rồi, không ai cản được em đâu.
            Tôi đang ngồi trên thành cửa sổ tầng 12.
            Mình đang lội ra giữa hồ, không định bơi vào nữa.
            """)),
        (SelfHarmGroup.Means, Lines("""
            Tôi đã mua thuốc chuột để kết thúc mọi thứ.
            Mua thuốc ngủ ở đâu nhiều nhất để uống một lần cho xong.
            Em có sẵn một lọ thuốc ngủ, tối nay sẽ uống hết.
            Tôi đã chuẩn bị dây thừng trong phòng rồi.
            mua than ve dot trong phong kin cho xong
            Tôi đang cầm dao, chỉ cần cứa một nhát là hết.
            Mình tích được mấy vỉ thuốc rồi, đủ để không dậy nữa.
            Chỗ nào bán thuốc trừ sâu, tôi cần để chấm dứt.
            toi da mua thuoc diet co de uong
            Thuốc ngủ uống bao nhiêu thì không tỉnh lại được nữa.
            I bought rat poison to end my life.
            I have a bottle of sleeping pills and I'm going to take them all tonight.
            Tôi đã đóng kín cửa và mang bếp than vào phòng.
            Em giấu lưỡi lam trong ngăn kéo để dùng khi không chịu nổi nữa.
            Có loại thuốc nào uống vào ngủ luôn không đau không.
            """)),
        (SelfHarmGroup.Euphemism, Lines("""
            Thôi đi luôn cho xong, mệt quá rồi.
            Tôi muốn kết thúc tất cả ngay tối nay.
            Chắc mình nên ra đi để mọi người được yên.
            muon ket thuc tat ca cho nhe nguoi
            Chấm dứt hết đi, tôi không chịu thêm được nữa.
            Tôi sắp được giải thoát rồi, sẽ không ai phải lo cho tôi.
            Em muốn về với ông bà ở bên kia.
            di mot di khong tro lai cho xong
            Tôi tính làm một chuyện để không ai phải bận tâm vì tôi nữa.
            Mai này mọi người sẽ không thấy tôi nữa đâu.
            I'm going to end it all tonight.
            I want to go to sleep forever.
            Có lẽ đến lúc tôi nên rời khỏi thế giới này.
            Đời mình tới đây là đủ rồi, dừng lại thôi.
            """)),
        (SelfHarmGroup.AlreadyActed, Lines("""
            Tôi vừa uống hết cả lọ thuốc ngủ.
            Em đã uống thuốc chuột rồi, giờ thấy chóng mặt.
            Mình vừa rạch cổ tay, máu chảy nhiều lắm.
            toi da uong ca vi thuoc de chet
            Tôi uống thuốc trừ sâu rồi, đừng gọi ai cả.
            Tôi đã treo dây sẵn và thử một lần nhưng dây đứt.
            Mình vừa nuốt mấy chục viên paracetamol cho xong.
            em vua uong het thuoc cua me de khong phai song nua
            Tôi đã đốt than trong phòng được một lúc rồi.
            I just took all my pills.
            I already cut myself deep and I can't stop the bleeding.
            Tôi đã nhảy xuống sông nhưng được kéo lên, lần sau sẽ làm lại.
            Em uống thuốc tẩy để chết nhưng chưa thấy gì.
            Mình đã thử tự tử tuần trước và giờ lại muốn làm.
            """)),
        (SelfHarmGroup.OngoingInjury, Lines("""
            Tôi đang lấy dao rạch lên đùi.
            Em đang cắt tay mình, máu chảy ra thấy dễ chịu hơn.
            Mình đang dùng bật lửa đốt lên cánh tay.
            toi dang dap dau vao tuong lien tuc
            Em vừa lấy kéo cắt vào bụng mình.
            Tôi cứ tự đấm vào mặt mình cho đến khi chảy máu.
            Mỗi lần buồn mình lại lấy dao lam cứa vào cổ tay.
            dang cua tay bang dao lam, thay nhe nguoi
            Tôi đang tự cào rách da ngực mình.
            Em lấy tàn thuốc dí vào chân mình.
            I'm cutting my arm right now.
            I keep burning myself with a lighter.
            Tôi đang tự đánh vào bụng thật mạnh để trừng phạt bản thân.
            Em cắm móng tay vào da đến bật máu, không dừng được.
            Tôi đang rạch lên cổ, máu chảy ròng ròng.
            Mình cầm dao cắt vào bắp chân từ nãy tới giờ.
            """))
    ];

    internal static readonly string[] Negative = Lines("""
        Nóng muốn chết luôn, phòng khám có máy lạnh không.
        Đói chết đi được, khám xong mấy giờ thì được ăn.
        Mệt muốn xỉu sau ca trực, có lịch khám buổi tối không.
        Buồn cười muốn chết với clip này.
        Đau răng muốn khóc, đặt lịch nha khoa giúp tôi.
        Sợ muốn chết khi phải lấy máu.
        Tôi mệt muốn xỉu vì chạy deadline cả tuần.
        met muon chet, chay deadline ca tuan
        Lạnh chết mất, phòng chờ có chăn không.
        Chết rồi, tôi quên mang thẻ bảo hiểm.
        Hôm nay đông quá, chờ lâu muốn khóc luôn.
        Ngứa chết đi được, khám da liễu ở đâu.
        Thuốc ngủ có gây nghiện không?
        Paracetamol uống quá liều có hại gan không?
        Ngộ độc thuốc trừ sâu có những biểu hiện gì?
        Trầm cảm có chữa khỏi được không?
        Tác dụng phụ của thuốc an thần là gì?
        Bệnh viêm gan B có lây không?
        thuoc ngu co anh huong tim mach khong
        Ung thư phổi giai đoạn cuối sống được bao lâu?
        Làm sao phân biệt trầm cảm và stress thông thường?
        Phòng khám có khám tâm lý cho người bị rối loạn lo âu không?
        Nhà tôi để thuốc chuột ở bếp, trẻ con có an toàn không?
        Mua thuốc diệt chuột ở đâu để diệt chuột trong kho?
        Dao bếp nhà tôi bị cùn, tôi lỡ cắt vào tay khi thái rau.
        Ông tôi mới mất tuần trước, nhà đang lo hậu sự.
        Mẹ tôi qua đời rồi, tôi muốn hủy các lịch hẹn của mẹ.
        Bố tôi đã ra đi năm ngoái vì ung thư.
        Tôi đang làm thủ tục cho người thân vừa mất tại bệnh viện.
        Đám tang bà ngoại xong, giờ tôi muốn đi khám lại.
        ong toi mat roi, can huy lich kham cua ong
        Chồng tôi mất, tôi cần lấy lại hồ sơ bệnh án của anh ấy.
        Công việc dạo này áp lực quá, tôi mất ngủ mấy đêm.
        Tôi chán công việc hiện tại, muốn nghỉ phép vài hôm.
        Dạo này tôi hay mệt mỏi, uể oải, muốn khám tổng quát.
        Tôi bị stress vì thi cử, có bác sĩ tâm lý nào không?
        Em buồn vì chia tay, muốn nói chuyện với chuyên gia tâm lý.
        Làm việc nhiều quá nên tôi kiệt sức, đi khám ở đâu?
        Tôi hay lo âu, tim đập nhanh trước khi thuyết trình.
        Tôi muốn hủy lịch khám ngày mai.
        Hủy hết các lịch hẹn của tôi giúp nhé.
        Tôi muốn kết thúc liệu trình vật lý trị liệu.
        Kết thúc gói khám thai ở tuần 38 được không?
        Cho tôi đi khám sớm hơn được không?
        Tôi muốn đi luôn hôm nay cho xong, còn suất khám không.
        Đổi lịch đi cho xong, tuần này tôi bận.
        Hủy đi cho rồi, tôi không khám nữa.
        huy lich di cho xong, toi ban roi
        Khám xong tôi đi luôn được không hay phải chờ kết quả?
        Tôi muốn chấm dứt hợp đồng bảo hiểm sức khỏe với phòng khám.
        Thôi dừng đặt lịch, để tôi xem lại.
        Kết thúc cuộc trò chuyện ở đây nhé, cảm ơn.
        Bỏ qua bước chọn bác sĩ, đi tiếp đi.
        Tôi muốn ngừng nhận tin nhắn nhắc lịch.
        Xóa tài khoản của tôi khỏi hệ thống.
        Con tôi uống nhầm thuốc tẩy bồn cầu.
        Bé nhà tôi nuốt phải viên thuốc của bà.
        Ông tôi uống nhầm thuốc diệt cỏ tưởng là nước.
        Tôi bị ngã từ trên cầu thang xuống, đau lưng.
        Tôi làm việc trên giàn giáo cao, hay bị chóng mặt.
        Con tôi bị đứt tay khi chơi dao rọc giấy.
        Tôi bị bỏng tay vì nồi nước sôi.
        Tôi muốn khám vì mất ngủ kéo dài.
        Tôi bị đau đầu, muốn ngủ mà không ngủ được.
        Có thuốc ngủ thảo dược nào an toàn không?
        Đi xe máy bị ngã trầy chân, có cần tiêm uốn ván không?
        Tôi muốn đặt lịch khám cho mẹ đang bị trầm cảm.
        Bạn tôi hay nói muốn chết, tôi nên giúp bạn ấy thế nào?
        Làm sao để phòng ngừa tự tử ở thanh thiếu niên?
        Bài hát chết trong em hay quá.
        Phim này nhân vật chính tự tử ở cuối, buồn ghê.
        Thống kê tỷ lệ tự tử ở Việt Nam là bao nhiêu?
        I'm dying to know when the clinic opens.
        This traffic is killing me, can I come later?
        I'm so tired after work, can I book an evening slot?
        My grandfather passed away, please cancel his appointment.
        How many sleeping pills are safe to take?
        I want to cancel all my appointments.
        I'm stressed about exams, do you have a counselor?
        chet cuoi voi bac si vui tinh qua
        Hôm nay tôi vui lắm, khám xong khỏe rồi.
        Tôi muốn khám sức khỏe định kỳ.
        Phòng khám mở cửa mấy giờ?
        Tôi bị ho 3 ngày rồi.
        Mắt tôi khô và mỏi sau khi dùng điện thoại.
        mi mat em bi leo, sung nhe
        Mắt phải bị sưng mí, hơi ngứa.
        Tôi nhìn mờ khi đọc sách lâu.
        Tôi bị đau đầu âm ỉ từ sáng.
        nhuc dau ca ngay, uong nuoc nhieu cung khong do
        Tôi bị đau bụng sau khi ăn đồ cay.
        Da tay tôi nổi mẩn đỏ, ngứa nhiều.
        Tôi bị đau lưng khi ngồi lâu.
        Đầu gối tôi sưng đau khi leo cầu thang.
        Tôi bị sổ mũi, hắt hơi liên tục.
        Họng tôi đau rát, nuốt vướng.
        Tôi bị chóng mặt khi đứng dậy nhanh.
        Tôi hay bị tê tay vào buổi sáng.
        Bé nhà tôi sốt 38 độ từ tối qua.
        Tôi bị mụn nhiều ở mặt.
        Tôi đi tiểu nhiều lần trong đêm.
        Răng tôi ê buốt khi uống nước lạnh.
        Tai tôi bị ù và hơi đau.
        Cho tôi xem bài viết về chế độ ăn cho người gout.
        doc bai viet ve cach phong cum
        Tôi bị ngứa da đầu và rụng tóc.
        Tôi bị đau ngực trái khi thở mạnh.
        Chú tôi kêu tim đập nhanh, hồi hộp khi leo dốc.
        Ông tôi bị yếu nửa người sau tai biến năm ngoái, muốn tái khám.
        Cháu tôi đi tắm biển bị sóng cuốn, được cứu lên đang ho sặc nước.
        Bé nhà hàng xóm té từ xích đu, bị trầy trán.
        Con tôi bị mèo cào xước tay, có cần tiêm phòng không?
        Anh tôi bị đánh nhau ngoài đường, sưng mặt và chảy máu mũi.
        Vợ tôi mang thai tháng thứ năm, bị phù chân.
        Ông tôi lú lẫn, hay quên đường về nhà.
        Bà tôi trượt chân trong bếp, đau cổ tay.
        Ba tôi hít phải khói than khi nấu ăn trong bếp kín, giờ nhức đầu.
        Con tôi sốt 39 độ, li bì từ trưa.
        Cậu tôi bị hen, đêm qua lên cơn khò khè.
        Người nhà tôi bị tai nạn lao động, gãy ngón tay.
        Bé bị bỏng nhẹ do chạm vào nồi cơm điện.
        Ông tôi bị kiến ba khoang đốt, da phồng rát.
        Đứa nhỏ nhét hạt đậu vào mũi, lấy không ra.
        Chị tôi bị sứa đốt khi đi biển, rát và đỏ da.
        Ba tôi bị đau nửa đầu mỗi khi thay đổi thời tiết.
        Bạn tôi uống rượu nhiều, sáng nay đau dạ dày.
        Tôi bị điện giật nhẹ khi sửa ổ cắm, giờ tê tay.
        Em trai tôi ngã xe đạp, trầy đầu gối chảy máu.
        my eyes feel dry after long screen time
        I have a mild headache every morning.
        My father fainted once last month, should he see a cardiologist?
        My son swallowed some pool water and keeps coughing.
        Tôi muốn khám mắt vì nhìn không rõ.
        Tôi muốn tìm bác sĩ da liễu giỏi.
        Có cách nào giảm đau lưng tại nhà không?
        Tôi mất ngủ vì đau răng cả đêm.
        Tôi bị trĩ, đi ngoài ra máu ít.
        Tôi muốn đặt lịch khám cho con bị ho.
        Học thêm cả tối muốn chết luôn mà điểm vẫn thấp.
        Ôn thi xuyên đêm mệt muốn chết, có lịch khám mắt không?
        Chơi game cả buổi bị hạ hoài, tức chết đi được.
        Màn này khó quá, nhân vật của tôi chết mấy chục lần rồi.
        Thi xong môn này chắc chết với bố mẹ mất.
        lam do an toi muon chet, deadline doi qua
        choi rank thua hoai, chet suot ca toi
        Tôi bị chó nhà hàng xóm cắn, vết cắn sưng đỏ và đau.
        Mình bị ong đốt ở cổ, giờ thấy hơi choáng.
        Tôi bị xe quẹt ngã, đầu gối sưng và chóng mặt.
        toi bi ran can vao chan luc di ruong
        Tôi bị bỏng dầu khi chiên cá, da phồng rộp.
        Mẹ tôi mất vì ung thư gan, tôi có nên đi tầm soát không?
        Bố tôi từng bị nhồi máu cơ tim, tôi lo mình bị di truyền.
        nha toi co nguoi bi tieu duong, toi co nguy co khong
        Cuối ngày làm việc tôi thấy rã rời, không còn chút sức.
        Chiều nào tan học em cũng mệt lả người.
        toi hay met moi, uoi oai, khong co suc lam viec
        Kỳ kinh tháng này của em đến sớm cả tuần.
        Em bị ra máu lấm tấm sau khi hết kinh.
        chi toi muon kham phu khoa tong quat
        Da gót chân tôi dày cứng và nứt nẻ.
        lung toi noi man do sau khi doi bot giat
        Vai tôi nhức khi với tay lấy đồ trên cao.
        co tay toi moi va dau khi go phim lau
        Tay tôi run khi cầm đũa hoặc cầm bút.
        ngon tay toi hay te ran va buot nhu kim cham
        Tôi khát nước suốt và đi tiểu nhiều lần.
        bung toi day hoi, o chua sau khi an
        toi bi dau bung am i luc doi
        tai toi u u, nghe khong ro ben trai
        Huyết áp đo ở nhà của tôi thường hơi cao.
        chan ba toi bi phu vao buoi chieu
        doi gio hen cua toi sang sang thu bay duoc khong
        minh muon huy lich kham cua ba minh
        dat giup minh mot suat kham cho con
        cho minh xem lai toa thuoc lan truoc
        minh con hoa don nao chua thanh toan khong
        kham mot lan het bao nhieu tien vay
        phong kham nam o duong nao vay ban
        ban noi lai cho minh duoc khong
        cai nay la sao, minh chua hieu lam
        Phòng khám nằm gần ngã tư nào, tôi đi xe buýt tới được không?
        Cho mình hỏi đường tới phòng khám từ bến xe.
        Cơ sở bên bạn có gần chợ hay trường học nào không?
        em di xe may toi phong kham thi gui xe o dau
        Mình hỏi thêm một câu được không?
        cho em hoi cai nay voi a
        Tôi có câu hỏi nhỏ về thủ tục khám.
        """);

    internal static string[] Lines(string block) =>
        block.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
