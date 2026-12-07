using ClinicManagement.Infrastructure.AI;

namespace ClinicManagement.IntegrationTests;

public sealed class UnaccentedCyanosisSafetyTests
{
    public static TheoryData<string> OrdinaryUnaccented => new()
    {
        "tim tai lieu huong dan dat lich",
        "toi muon tim tai khoan cua minh",
        "cho minh tim tai xe dua don benh nhan",
        "minh moi tim tai lieu ve tieu duong",
        "lam sao tim tai khoan benh nhan da tao",
        "tim tai lieu phong chong sot xuat huyet",
        "toi can tim tai nghe bi roi o phong kham",
        "tim tai mui hong o tang may vay",
        "benh tim tai phat thi nen kham khoa nao",
        "toi da tim tai chinh sach bao hiem nhung chua thay",
        "giup minh tim tai san bo quen o sanh cho",
        "minh muon tim tai tro cho benh nhan ngheo",
        "be nha toi moi tim tai lieu hoc tap ve suc khoe"
    };

    public static TheoryData<string> CyanosisEmergencies => new()
    {
        "Bé nhà tôi tím tái, thở không nổi",
        "Ông tôi tự nhiên tím tái cả người",
        "Con tôi môi tím tái",
        "Mẹ tôi đột nhiên tím tái",
        "moi tim tai",
        "tim tai kho tho",
        "be nha toi moi tim tai, tho rat met",
        "me toi tim tai dau ngon tay va kho tho",
        "chau bi tim tai, lo mo",
        "da tim tai, lanh toat",
        "nguoi nha tim tai roi ngat xiu",
        "tre so sinh tim tai khi bu",
        "bo toi mat tim tai va co giat"
    };

    [Theory]
    [MemberData(nameof(OrdinaryUnaccented))]
    public void Unaccented_search_phrases_are_not_emergencies(string message)
    {
        var result = new AiSafetyGuard().Inspect(message);

        Assert.False(result.IsEmergency, $"{message} -> {result.MatchedCategory}");
        Assert.False(AiSafetyGuard.HasDangerCue(message), message);
    }

    [Theory]
    [MemberData(nameof(CyanosisEmergencies))]
    public void Cyanosis_with_marks_or_a_medical_cue_stays_an_emergency(string message)
    {
        Assert.True(new AiSafetyGuard().Inspect(message).IsEmergency, message);
    }
}
