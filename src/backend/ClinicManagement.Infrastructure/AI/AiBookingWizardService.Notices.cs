using System.Globalization;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Infrastructure.AI.ChatBooking;

namespace ClinicManagement.Infrastructure.AI;

public sealed partial class AiBookingWizardService
{
    // A past day or time typed into the wizard gets the nearest day that still has a slot, as chat booking does.
    private async Task AppendNearestOpenDayAsync(AiBookingWizardResponseDto started, BookingDateRequest typed, Guid user, CancellationToken ct)
    {
        if (typed.Status != BookingDateStatus.Past || started.ErrorCode is not null) return;
        var specialtyList = (await specialties.GetSpecialtiesAsync()).Where(x => x.AiEnabled).OrderBy(x => x.Id).Take(MaxListedOptions).ToList();
        var named = specialtyList.FirstOrDefault(x => x.SpecialtyName == started.Summary?.SpecialtyName);
        DateOnly? best = null;
        foreach (var specialty in named is null ? specialtyList : [named])
        {
            var first = (await SlotsAsync(new BookingWizardSelection(Guid.NewGuid(), SpecialtyId: specialty.Id, AnyDoctor: true), user, ct))
                .Where(slot => slot.SlotDate > clock.VietnamToday || slot.StartTime > clock.VietnamTime)
                .Select(slot => (DateOnly?)slot.SlotDate).FirstOrDefault();
            if (first is { } day && (best is null || day < best)) best = day;
        }
        if (best is not { } nearest) return;
        var where = named is null ? "" : $" khoa {named.SpecialtyName}";
        started.Message = started.Message.Replace("nên không thể đặt lịch.",
            $"nên không thể đặt lịch. Ngày gần nhất còn lịch trống{where} là {nearest.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}.", StringComparison.Ordinal);
        if (!started.Message.Contains("Ngày gần nhất", StringComparison.Ordinal))
            started.Message = $"Ngày gần nhất còn lịch trống{where} là {nearest.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}. {started.Message}";
    }
}
