using ClinicManagement.Application.AI.DTOs;

namespace ClinicManagement.IntegrationTests;

[Collection(AiPhase12AcceptanceCollection.Name)]
public sealed class PatientOwnReadRecallTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Theory]
    [InlineData("Tài khoản tôi có lưu toa bác sĩ đã kê tuần trước không", "patient.get_my_prescriptions")]
    [InlineData("Cho tôi coi các phiếu tiền của lần khám trước", "patient.get_my_bills")]
    [InlineData("phieu doc phim cua toi co chua", "patient.get_my_diagnostic_results")]
    [InlineData("Mở giúp tôi bản trả kết quả lần trước", "patient.get_my_diagnostic_results")]
    public async Task Own_record_questions_read_the_patient_data_instead_of_the_handbook(string text, string tool)
    {
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");

        var reply = await PatientEmergencyTwoTierTests.ChatAsync(patient, text);

        Assert.Contains(reply.ToolResults, result => result.ToolName == tool);
        Assert.DoesNotContain("Knowledge", reply.DialogueOutcome ?? "");
    }

    [Fact]
    public async Task An_appointment_reminder_question_lists_the_patient_appointments()
    {
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");

        var reply = await PatientEmergencyTwoTierTests.ChatAsync(patient, "Nhắc tôi hôm nào có lịch hẹn với bác sĩ");

        Assert.Equal(AiChatIntentTypes.ViewAppointments, reply.PrimaryIntent);
        Assert.DoesNotContain("Knowledge", reply.DialogueOutcome ?? "");
    }
}
