using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClinicManagement.Application.Appointments.DTOs.Reception;
using ClinicManagement.Application.Appointments.Interfaces;
using ClinicManagement.Application.Common.Exceptions;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.Appointments;

public partial class StaffAppointmentActionService
{
    public async Task<List<StaffReassignDoctorOptionDto>> GetReassignOptionsAsync(long appointmentId, CancellationToken cancellationToken = default)
    {
        await AuthorizeAsync(appointmentId, cancellationToken);
        var appointment = await LoadActionableAsync(appointmentId, cancellationToken);
        var slots = await FreeSlotsAsync(appointment, appointment.AppointmentDate, null, cancellationToken);
        return slots.Where(slot => slot.DoctorId != appointment.DoctorId
                                   && slot.StartTime == appointment.StartTime && slot.EndTime == appointment.EndTime)
            .Select(slot => new StaffReassignDoctorOptionDto
            {
                DoctorId = slot.DoctorId, DoctorName = slot.DoctorName, AcademicTitle = slot.AcademicTitle, SlotId = slot.SlotId
            })
            .OrderBy(option => option.DoctorName).ToList();
    }

    public async Task<List<StaffRescheduleSlotDto>> GetRescheduleOptionsAsync(long appointmentId, DateOnly date, long? doctorId, CancellationToken cancellationToken = default)
    {
        await AuthorizeAsync(appointmentId, cancellationToken);
        var appointment = await LoadActionableAsync(appointmentId, cancellationToken);
        var slots = await FreeSlotsAsync(appointment, date, doctorId, cancellationToken);
        return slots.Where(slot => slot.SlotId != appointment.AppointmentSlotId)
            .Select(slot => new StaffRescheduleSlotDto
            {
                SlotId = slot.SlotId, DoctorId = slot.DoctorId, DoctorName = slot.DoctorName,
                SlotDate = slot.SlotDate, StartTime = slot.StartTime, EndTime = slot.EndTime
            })
            .OrderBy(slot => slot.StartTime).ThenBy(slot => slot.DoctorName).ToList();
    }

    private sealed record FreeSlot(long SlotId, long DoctorId, string DoctorName, string? AcademicTitle, DateOnly SlotDate, TimeOnly StartTime, TimeOnly EndTime);

    private async Task<List<FreeSlot>> FreeSlotsAsync(Appointment appointment, DateOnly date, long? doctorId, CancellationToken cancellationToken)
    {
        if (doctorId.HasValue && !await _dbContext.DoctorSpecialties.AnyAsync(ds => ds.DoctorId == doctorId && ds.SpecialtyId == appointment.SpecialtyId, cancellationToken))
            throw new BusinessException("SPECIALTY_MISMATCH", "Bác sĩ được chọn không thuộc chuyên khoa của lịch hẹn.");
        var available = await _availability.GetAvailableSlotsAsync(new BatchSlotAvailabilityRequest
        {
            DoctorIds = doctorId.HasValue ? [doctorId.Value] : null,
            SpecialtyId = appointment.SpecialtyId,
            FromDate = date,
            ToDate = date
        }, cancellationToken);
        if (available.Count == 0) return [];

        var doctorIds = available.Select(slot => slot.DoctorId).Distinct().ToList();
        var eligible = new HashSet<long>();
        foreach (var candidate in doctorIds)
            if (candidate == appointment.DoctorId || await WorksAtFacilityAsync(candidate, appointment, cancellationToken))
                eligible.Add(candidate);
        var doctors = await (from doctor in _dbContext.Doctors.AsNoTracking()
                             join user in _dbContext.Users.AsNoTracking() on doctor.UserId equals user.Id
                             where doctorIds.Contains(doctor.Id)
                             select new { doctor.Id, user.FullName, doctor.AcademicTitle }).ToDictionaryAsync(d => d.Id, cancellationToken);
        var patientBusy = await _dbContext.Appointments.AsNoTracking()
            .Where(a => a.PatientId == appointment.PatientId && a.Id != appointment.Id && a.AppointmentDate == date
                        && AppointmentStatusExtensions.HoldingSlotStatuses.Contains(a.Status))
            .Select(a => new { a.StartTime, a.EndTime }).ToListAsync(cancellationToken);

        return available
            .Where(slot => eligible.Contains(slot.DoctorId)
                           && !patientBusy.Any(busy => busy.StartTime < slot.EndTime && busy.EndTime > slot.StartTime))
            .Select(slot => new FreeSlot(slot.SlotId, slot.DoctorId, doctors[slot.DoctorId].FullName, doctors[slot.DoctorId].AcademicTitle,
                slot.SlotDate, slot.StartTime, slot.EndTime))
            .ToList();
    }

    private async Task<bool> WorksAtFacilityAsync(long doctorId, Appointment appointment, CancellationToken cancellationToken)
    {
        if (!appointment.FacilityId.HasValue) return true;
        var facilities = await AppointmentFacilityResolver.GetEligibleAsync(_dbContext, doctorId, appointment.SpecialtyId, cancellationToken);
        return facilities.Any(facility => facility.Id == appointment.FacilityId.Value);
    }

    private Task<bool> HasPatientConflictAsync(Appointment appointment, DateOnly date, TimeOnly start, TimeOnly end, CancellationToken cancellationToken) =>
        _dbContext.Appointments.AnyAsync(a => a.PatientId == appointment.PatientId && a.Id != appointment.Id
                                              && a.AppointmentDate == date
                                              && AppointmentStatusExtensions.HoldingSlotStatuses.Contains(a.Status)
                                              && a.StartTime < end && a.EndTime > start, cancellationToken);
}
