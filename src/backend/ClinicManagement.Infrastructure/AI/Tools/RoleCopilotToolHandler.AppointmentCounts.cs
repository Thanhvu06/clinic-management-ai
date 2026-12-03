using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Infrastructure.AI.Planning;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.AI.Tools;

public sealed partial class RoleCopilotToolHandler
{
    private async Task<AiToolExecutionResult> CountAdminAppointmentsAsync(StaffCopilotPeriod period, string query, bool rank, CancellationToken ct)
    {
        var facilities = (await _db.Facilities.AsNoTracking().Select(f => f.Id).ToListAsync(ct)).ToHashSet();
        return await ListReceptionAppointmentsAsync(facilities, period, query, rank, countOnly: true, page: 1, ct, allFacilities: true);
    }

    /// <summary>Counts for a period, including future days, split by specialty and (when no status was asked) by status.</summary>
    private async Task<AiToolExecutionResult> AppointmentCountAsync(StaffCopilotPeriod period, string summary,
        IQueryable<Appointment> appointments, bool byStatus, CancellationToken ct)
    {
        var bySpecialty = await appointments.GroupBy(a => a.Specialty.Name).Select(g => new { Name = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count).ThenBy(x => x.Name).ToListAsync(ct);
        var tables = new List<StaffLookupTable>();
        if (bySpecialty.Count > 0)
            tables.Add(new("Theo chuyên khoa", ["Chuyên khoa", "Lịch hẹn"], bySpecialty.Take(StaffPageSize)
                .Select(x => new StaffLookupRow([x.Name, NumberText(x.Count)])).ToArray()));
        if (byStatus && bySpecialty.Count > 0)
        {
            var states = await appointments.GroupBy(a => a.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
            tables.Add(new("Theo trạng thái", ["Trạng thái", "Lịch hẹn"], states.OrderByDescending(x => x.Count)
                .Select(x => new StaffLookupRow([CopilotDisplayText.Localize(x.Key.ToString())!, NumberText(x.Count)])).ToArray()));
        }
        return StaffTable(period, summary, tables.ToArray());
    }
}
