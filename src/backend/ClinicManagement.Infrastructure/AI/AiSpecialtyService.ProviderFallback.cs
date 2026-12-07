using ClinicManagement.Application.AI;
using ClinicManagement.Application.AI.DTOs;

namespace ClinicManagement.Infrastructure.AI;

public partial class AiSpecialtyService
{
    // A broken key, missing model, timeout or quota is an operator problem: patients get the
    // same rule-based answer as with the provider switched off, and the cause stays in
    // ProviderStatus and the server log.
    private static bool ShowsProviderFailure(string providerStatus) => providerStatus == "Cancelled";

    private static string PatientFallbackMessage(string providerStatus) => ShowsProviderFailure(providerStatus)
        ? "Yêu cầu AI đã được dừng theo thao tác của bạn. Bản nháp đặt lịch vẫn được giữ nguyên."
        : "Mình chưa xác định được chuyên khoa phù hợp từ mô tả này. Bạn có thể chọn chuyên khoa thủ công hoặc xem danh sách bác sĩ.";

    // A provider switched off on purpose is not a failure, so the widget must not warn about it.
    private static void ApplyProviderFallbackState(AiChatResponseDto response, string providerStatus)
    {
        var switchedOff = providerStatus == AiProviderStatusContract.Disabled;
        response.ProviderStatus = switchedOff ? AiProviderStatusContract.Disabled : "Degraded";
        response.ProviderState = switchedOff ? AiProviderStatusContract.Disabled : AiProviderStatusContract.Degraded;
        response.ProviderFailureCode = switchedOff
            ? AiProviderStatusContract.FailureConfigurationDisabled
            : AiProviderStatusContract.FailureCodeFromProviderStatus(providerStatus);
        response.ExecutionMode = AiProviderStatusContract.ExecutionDeterministicFallback;
        response.FallbackActive = true;
        response.ProviderWasCalled = !switchedOff;
        response.Retryable = !switchedOff && AiProviderStatusContract.IsCircuitFailure(providerStatus);
    }
}
