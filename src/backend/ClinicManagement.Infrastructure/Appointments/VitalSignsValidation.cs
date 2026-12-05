using ClinicManagement.Application.Appointments.DTOs.Doctor;
using ClinicManagement.Application.Common.Exceptions;

namespace ClinicManagement.Infrastructure.Appointments;

internal static class VitalSignsValidation
{
    internal static void Validate(SaveVitalSignsRequest request)
    {
        if (request.Temperature is < 30 or > 44.9m)
            Reject("Nhiệt độ phải từ 30 đến 44,9 °C.");

        if (request.BloodPressureSystolic.HasValue != request.BloodPressureDiastolic.HasValue)
            Reject("Huyết áp tâm thu và tâm trương phải cùng có hoặc cùng để trống.");
        if (request.BloodPressureSystolic is < 50 or > 260)
            Reject("Huyết áp tâm thu phải từ 50 đến 260 mmHg.");
        if (request.BloodPressureDiastolic is < 30 or > 160)
            Reject("Huyết áp tâm trương phải từ 30 đến 160 mmHg.");
        if (request.BloodPressureSystolic <= request.BloodPressureDiastolic)
            Reject("Huyết áp tâm thu phải lớn hơn huyết áp tâm trương.");

        if (request.HeartRate is < 20 or > 250)
            Reject("Mạch phải từ 20 đến 250 nhịp/phút.");
        if (request.RespiratoryRate is < 4 or > 60)
            Reject("Nhịp thở phải từ 4 đến 60 lần/phút.");
        if (request.SpO2 is < 50 or > 100)
            Reject("Chỉ số SpO2 phải nằm trong khoảng 50 - 100%.");
        if (request.Height is < 30 or > 250)
            Reject("Chiều cao phải từ 30 đến 250 cm.");
        if (request.Weight is < 1 or > 300)
            Reject("Cân nặng phải từ 1 đến 300 kg.");
    }

    private static void Reject(string message) => throw new BusinessException("VALIDATION_ERROR", message);
}
