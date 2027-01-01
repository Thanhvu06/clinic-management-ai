using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ClinicManagement.Application.Common.Exceptions;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Application.Locations.DTOs;
using ClinicManagement.Application.Locations.Interfaces;
using ClinicManagement.Application.Schedules.DTOs;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Constants;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.Locations;

public class LocationService : ILocationService
{
    private readonly AppDbContext _dbContext;
    private readonly IDateTimeProvider? _dateTimeProvider;

    public LocationService(AppDbContext dbContext, IDateTimeProvider? dateTimeProvider = null)
    {
        _dbContext = dbContext;
        _dateTimeProvider = dateTimeProvider;
    }

    public async Task<List<ClinicLocationDto>> GetActiveLocationsAsync(CancellationToken cancellationToken = default)
    {
        var locations = await _dbContext.ClinicLocations
            .AsNoTracking()
            .Where(l => l.IsActive)
            .OrderBy(l => l.Id)
            .ToListAsync(cancellationToken);

        var upcomingClosedDays = await LoadUpcomingClosedDaysAsync(cancellationToken);
        return locations.Select(l => MapToDto(l, upcomingClosedDays)).ToList();
    }

    public async Task<ClinicLocationDto> GetLocationByIdAsync(long id, CancellationToken cancellationToken = default)
    {
        var location = await _dbContext.ClinicLocations
            .AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == id && l.IsActive, cancellationToken);

        if (location == null)
            throw new NotFoundException("Cơ sở phòng khám không tồn tại hoặc đã tạm dừng hoạt động.");

        var upcomingClosedDays = await LoadUpcomingClosedDaysAsync(cancellationToken);
        return MapToDto(location, upcomingClosedDays);
    }

    private async Task<List<PublicClinicClosedDayDto>> LoadUpcomingClosedDaysAsync(CancellationToken cancellationToken)
    {
        var today = _dateTimeProvider?.VietnamToday
            ?? DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        var end = today.AddDays(14);
        return await _dbContext.ClinicClosedDays
            .AsNoTracking()
            .Where(c => c.ClosedDate >= today && c.ClosedDate <= end)
            .OrderBy(c => c.ClosedDate)
            .Select(c => new PublicClinicClosedDayDto
            {
                ClosedDate = c.ClosedDate,
                Reason = c.Reason
            })
            .ToListAsync(cancellationToken);
    }

    private ClinicLocationDto MapToDto(ClinicLocation location, List<PublicClinicClosedDayDto> upcomingClosedDays)
    {
        var features = new List<string>();
        if (!string.IsNullOrWhiteSpace(location.ServicesJson))
        {
            try
            {
                features = JsonSerializer.Deserialize<List<string>>(location.ServicesJson) ?? new List<string>();
            }
            catch
            {
                features = new List<string>();
            }
        }

        return new ClinicLocationDto
        {
            Id = location.Id,
            Code = location.Code,
            Name = location.Name,
            Address = location.Address,
            City = location.City,
            Phone = location.Phone,
            OpeningHours = PublicOpeningHours(location),
            Description = location.Description,
            Features = features,
            IsActive = location.IsActive,
            UpcomingClosedDays = upcomingClosedDays.Select(d => new PublicClinicClosedDayDto
            {
                ClosedDate = d.ClosedDate,
                Reason = d.Reason
            }).ToList()
        };
    }

    private string PublicOpeningHours(ClinicLocation location) =>
        Schedules.ClinicOpeningHoursText.For(location.OpeningHours, _dbContext.OperatingHours);
}
