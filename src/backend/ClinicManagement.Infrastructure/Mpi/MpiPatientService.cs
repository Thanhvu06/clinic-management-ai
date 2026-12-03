using ClinicManagement.Infrastructure.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClinicManagement.Application.Common.Exceptions;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Application.Common.Models;
using ClinicManagement.Application.Mpi.DTOs;
using ClinicManagement.Application.Mpi.Interfaces;
using ClinicManagement.Application.Authentication.Interfaces;
using ClinicManagement.Application.Common.Constants;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Persistence;
using ClinicManagement.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.Mpi;

public class MpiPatientService : IMpiPatientService
{
    private static readonly SemaphoreSlim WalkInMrnAllocationSemaphore = new(1, 1);
    private readonly AppDbContext _dbContext;
    private readonly IMrnGenerator _mrnGenerator;
    private readonly ICurrentUserService? _currentUser;
    private readonly IDateTimeProvider _dateTimeProvider;

    public MpiPatientService(AppDbContext dbContext, IMrnGenerator mrnGenerator, ICurrentUserService? currentUser = null, IDateTimeProvider? dateTimeProvider = null)
    {
        _dbContext = dbContext;
        _mrnGenerator = mrnGenerator;
        _currentUser = currentUser;
        _dateTimeProvider = dateTimeProvider ?? new DateTimeProvider();
    }

    public async Task<PagedResult<MpiPatientDto>> SearchPatientsAsync(PatientSearchQuery query, CancellationToken cancellationToken = default)
    {
        var dbQuery = (await VisiblePatientsAsync(cancellationToken))
            .AsNoTracking()
            .Include(p => p.PrimaryFacility)
            .Include(p => p.Allergies)
            .Include(p => p.EmergencyContacts)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.MedicalRecordNumber))
        {
            var mrn = DisplayCodeSearch.Compact(query.MedicalRecordNumber);
            var code = DisplayCodeSearch.Canonical(mrn);
            dbQuery = dbQuery.Where(p => p.MedicalRecordNumber.ToUpper().Contains(mrn) ||
                p.ShortCode == code || (p.ShortCode != null && p.ShortCode.StartsWith(mrn)));
        }

        var normalizedNid = NormalizeNationalId(query.NationalId);
        if (!string.IsNullOrWhiteSpace(normalizedNid))
        {
            dbQuery = dbQuery.Where(p => p.NationalId != null && p.NationalId.Contains(normalizedNid));
        }

        if (!string.IsNullOrWhiteSpace(query.BhytNumber))
        {
            var bhyt = query.BhytNumber.Trim();
            dbQuery = dbQuery.Where(p => p.BhytNumber != null && p.BhytNumber.Contains(bhyt));
        }

        if (!string.IsNullOrWhiteSpace(query.PhoneNumber))
        {
            var phone = query.PhoneNumber.Trim();
            dbQuery = dbQuery.Where(p => p.PhoneNumber != null && p.PhoneNumber.Contains(phone));
        }

        if (query.FacilityId.HasValue)
        {
            dbQuery = dbQuery.Where(p => p.PrimaryFacilityId == query.FacilityId.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            var term = query.SearchTerm.Trim().ToLower();
            var code = DisplayCodeSearch.Canonical(term);
            var prefix = DisplayCodeSearch.Compact(term);
            dbQuery = dbQuery.Where(p =>
                p.FullName.ToLower().Contains(term) ||
                p.MedicalRecordNumber.ToUpper().Contains(prefix) || p.ShortCode == code ||
                (p.ShortCode != null && p.ShortCode.StartsWith(prefix)) ||
                (p.PhoneNumber != null && p.PhoneNumber.Contains(term)) ||
                (p.NationalId != null && p.NationalId.Contains(term)) ||
                (p.BhytNumber != null && p.BhytNumber.Contains(term)));
        }

        var totalItems = await dbQuery.CountAsync(cancellationToken);
        var page = query.Page > 0 ? query.Page : 1;
        var pageSize = Math.Clamp(query.PageSize > 0 ? query.PageSize : 20, 1, 100);

        var items = await dbQuery
            .OrderByDescending(p => p.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(p => MapToMpiDto(p, _dateTimeProvider.VietnamToday))
            .ToListAsync(cancellationToken);

        return new PagedResult<MpiPatientDto>(items, totalItems, page, pageSize);
    }

    public async Task<MpiPatientDto> GetPatientByIdAsync(long id, CancellationToken cancellationToken = default)
    {
        var patient = await (await VisiblePatientsAsync(cancellationToken))
            .AsNoTracking()
            .Include(p => p.PrimaryFacility)
            .Include(p => p.Allergies)
            .Include(p => p.EmergencyContacts)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (patient == null)
            throw new NotFoundException($"Không tìm thấy hồ sơ bệnh nhân với ID: {id}");

        return MapToMpiDto(patient, _dateTimeProvider.VietnamToday);
    }

    public async Task<MpiPatientDto> GetPatientByMrnAsync(string mrn, CancellationToken cancellationToken = default)
    {
        var cleanMrn = DisplayCodeSearch.Canonical(mrn);
        var patient = await (await VisiblePatientsAsync(cancellationToken))
            .AsNoTracking()
            .Include(p => p.PrimaryFacility)
            .Include(p => p.Allergies)
            .Include(p => p.EmergencyContacts)
            .FirstOrDefaultAsync(p => p.MedicalRecordNumber.ToUpper() == cleanMrn || p.ShortCode == cleanMrn, cancellationToken);

        if (patient == null)
            throw new NotFoundException($"Không tìm thấy hồ sơ bệnh nhân với mã MRN: {cleanMrn}");

        return MapToMpiDto(patient, _dateTimeProvider.VietnamToday);
    }

    public async Task<MpiPatientDto> RegisterWalkInPatientAsync(RegisterWalkInPatientRequest request, CancellationToken cancellationToken = default)
    {
        if (request.EmergencyContact is { } contact && !string.IsNullOrWhiteSpace(contact.FullName))
        {
            if (string.IsNullOrWhiteSpace(contact.Relationship))
                throw new ValidationException("EmergencyContact.Relationship", "Vui lòng nhập mối quan hệ của người liên hệ.");
            if (string.IsNullOrWhiteSpace(contact.PhoneNumber))
                throw new ValidationException("EmergencyContact.PhoneNumber", "Vui lòng nhập số điện thoại của người liên hệ.");
        }
        // 0. Validate Gender enum
        if (request.Gender.HasValue && !Enum.IsDefined(typeof(Gender), request.Gender.Value))
        {
            throw new ValidationException("Gender", "Giới tính không hợp lệ.");
        }

        // 1. Check duplicate NationalId if provided
        var cleanNid = NormalizeNationalId(request.NationalId);
        if (cleanNid != null)
        {
            var existingByNid = await _dbContext.Patients
                .FirstOrDefaultAsync(p => p.NationalId == cleanNid, cancellationToken);
            if (existingByNid != null)
                throw new ConflictException($"Bệnh nhân với số CCCD/Định danh '{cleanNid}' đã tồn tại trong hệ thống (Mã MRN: {existingByNid.DisplayCode}).");
        }

        // 2. Generate new MRN and persist Patient inside transaction
        await WalkInMrnAllocationSemaphore.WaitAsync(cancellationToken);
        try
        {
            await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
            try
            {
                var mrn = await _mrnGenerator.GenerateNextMrnAsync(cancellationToken);

                var patient = new Patient
                {
                    CreatedAtUtc = _dateTimeProvider.UtcNow,
                    UserId = null,
                    MedicalRecordNumber = mrn,
                    FullName = request.FullName.Trim(),
                    PhoneNumber = request.PhoneNumber?.Trim(),
                    Email = request.Email?.Trim(),
                    Gender = request.Gender,
                    DateOfBirth = request.DateOfBirth,
                    Address = request.Address?.Trim(),
                    NationalId = cleanNid,
                    BhytNumber = request.BhytNumber?.Trim(),
                    BloodType = request.BloodType?.Trim(),
                    RhFactor = request.RhFactor?.Trim(),
                    PrimaryFacilityId = request.PrimaryFacilityId
                };

                if (request.Allergies != null && request.Allergies.Count > 0)
                {
                    foreach (var a in request.Allergies)
                    {
                        patient.Allergies.Add(new PatientAllergy
                        {
                            AllergenType = a.AllergenType,
                            AllergenName = a.AllergenName.Trim(),
                            Severity = a.Severity,
                            ReactionDescription = a.ReactionDescription?.Trim(),
                            RecordedAtUtc = DateTime.UtcNow
                        });
                    }
                }

                if (request.EmergencyContact != null && !string.IsNullOrWhiteSpace(request.EmergencyContact.FullName))
                {
                    patient.EmergencyContacts.Add(new EmergencyContact
                    {
                        FullName = request.EmergencyContact.FullName.Trim(),
                        Relationship = request.EmergencyContact.Relationship.Trim(),
                        PhoneNumber = request.EmergencyContact.PhoneNumber.Trim(),
                        Address = request.EmergencyContact.Address?.Trim(),
                        IsGuardian = request.EmergencyContact.IsGuardian,
                        IsPrimary = true
                    });
                }

                _dbContext.Patients.Add(patient);
                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return await GetPatientByIdAsync(patient.Id, cancellationToken);
            }
            catch (DbUpdateException ex) when (IsNationalIdUniqueViolation(ex))
            {
                await transaction.RollbackAsync(cancellationToken);
                throw new ConflictException($"Bệnh nhân với số CCCD/Định danh '{cleanNid}' đã tồn tại trong hệ thống.");
            }
            catch
            {
                await transaction.RollbackAsync(cancellationToken);
                throw;
            }
        }
        finally
        {
            WalkInMrnAllocationSemaphore.Release();
        }
    }

    public async Task<MpiPatientDto> UpdatePatientMpiAsync(long patientId, UpdateMpiPatientRequest request, CancellationToken cancellationToken = default)
    {
        // 0. Validate Gender enum
        if (request.Gender.HasValue && !Enum.IsDefined(typeof(Gender), request.Gender.Value))
        {
            throw new ValidationException("Gender", "Giới tính không hợp lệ.");
        }

        var patient = await _dbContext.Patients
            .Include(p => p.PrimaryFacility)
            .Include(p => p.Allergies)
            .Include(p => p.EmergencyContacts)
            .FirstOrDefaultAsync(p => p.Id == patientId, cancellationToken);

        if (patient == null)
            throw new NotFoundException($"Không tìm thấy hồ sơ bệnh nhân với ID: {patientId}");

        var cleanNid = NormalizeNationalId(request.NationalId);
        if (cleanNid != patient.NationalId)
        {
            if (cleanNid != null)
            {
                var nidConflict = await _dbContext.Patients
                    .AnyAsync(p => p.Id != patientId && p.NationalId == cleanNid, cancellationToken);
                if (nidConflict)
                    throw new ConflictException($"Số CCCD/Định danh '{cleanNid}' đã được sử dụng bởi một hồ sơ bệnh nhân khác.");
            }
            patient.NationalId = cleanNid;
        }

        patient.FullName = request.FullName.Trim();
        patient.PhoneNumber = request.PhoneNumber?.Trim();
        patient.Email = request.Email?.Trim();
        patient.Gender = request.Gender;
        patient.DateOfBirth = request.DateOfBirth;
        patient.Address = request.Address?.Trim();
        patient.BhytNumber = request.BhytNumber?.Trim();
        patient.BloodType = request.BloodType?.Trim();
        patient.RhFactor = request.RhFactor?.Trim();
        patient.PrimaryFacilityId = request.PrimaryFacilityId;

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsNationalIdUniqueViolation(ex))
        {
            throw new ConflictException($"Số CCCD/Định danh '{cleanNid}' đã được sử dụng bởi một hồ sơ bệnh nhân khác.");
        }

        return MapToMpiDto(patient, _dateTimeProvider.VietnamToday);
    }

    public async Task<PatientAllergyDto> AddAllergyAsync(long patientId, CreatePatientAllergyRequest request, CancellationToken cancellationToken = default)
    {
        var patientExists = await (await VisiblePatientsAsync(cancellationToken)).AnyAsync(p => p.Id == patientId, cancellationToken);
        if (!patientExists)
            throw new NotFoundException($"Không tìm thấy bệnh nhân với ID: {patientId}");

        var allergy = new PatientAllergy
        {
            PatientId = patientId,
            AllergenType = request.AllergenType,
            AllergenName = request.AllergenName.Trim(),
            Severity = request.Severity,
            ReactionDescription = request.ReactionDescription?.Trim(),
            RecordedAtUtc = DateTime.UtcNow
        };

        _dbContext.PatientAllergies.Add(allergy);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return new PatientAllergyDto
        {
            Id = allergy.Id,
            PatientId = allergy.PatientId,
            AllergenType = allergy.AllergenType,
            AllergenTypeName = allergy.AllergenType.ToString(),
            AllergenName = allergy.AllergenName,
            Severity = allergy.Severity,
            SeverityName = allergy.Severity.ToString(),
            ReactionDescription = allergy.ReactionDescription,
            RecordedAtUtc = allergy.RecordedAtUtc
        };
    }

    public async Task RemoveAllergyAsync(long patientId, long allergyId, CancellationToken cancellationToken = default)
    {
        if (!await (await VisiblePatientsAsync(cancellationToken)).AnyAsync(p => p.Id == patientId, cancellationToken))
            throw new NotFoundException($"Không tìm thấy bệnh nhân với ID: {patientId}");

        var allergy = await _dbContext.PatientAllergies
            .FirstOrDefaultAsync(a => a.Id == allergyId && a.PatientId == patientId, cancellationToken);

        if (allergy == null)
            throw new NotFoundException($"Không tìm thấy thông tin dị ứng với ID: {allergyId}");

        _dbContext.PatientAllergies.Remove(allergy);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task<IQueryable<Patient>> VisiblePatientsAsync(CancellationToken cancellationToken)
    {
        var query = _dbContext.Patients.AsQueryable();
        var userId = _currentUser?.UserId;
        if (!userId.HasValue) return query;
        var roles = await (from membership in _dbContext.UserRoles
                           join role in _dbContext.Roles on membership.RoleId equals role.Id
                           where membership.UserId == userId.Value
                           select role.Name).ToListAsync(cancellationToken);
        if (!roles.Contains(RoleNames.Doctor) || roles.Contains(RoleNames.Admin) || roles.Contains(RoleNames.Receptionist)) return query;
        var doctorIds = _dbContext.Doctors.Where(doctor => doctor.UserId == userId.Value).Select(doctor => doctor.Id);
        return query.Where(patient => _dbContext.Appointments.Any(appointment => appointment.PatientId == patient.Id && doctorIds.Contains(appointment.DoctorId)) ||
            _dbContext.PatientVisits.Any(visit => visit.PatientId == patient.Id && visit.AssignedDoctorId.HasValue && doctorIds.Contains(visit.AssignedDoctorId.Value)));
    }

    private static MpiPatientDto MapToMpiDto(Patient p, DateOnly today)
    {
        int? age = null;
        if (p.DateOfBirth.HasValue)
        {
            age = today.Year - p.DateOfBirth.Value.Year;
            if (p.DateOfBirth.Value > today.AddYears(-age.Value)) age--;
        }

        return new MpiPatientDto
        {
            Id = p.Id,
            UserId = p.UserId,
            MedicalRecordNumber = p.DisplayCode,
            FullName = p.FullName,
            PhoneNumber = p.PhoneNumber,
            Email = p.Email,
            Gender = p.Gender,
            DateOfBirth = p.DateOfBirth,
            Age = age,
            Address = p.Address,
            NationalId = p.NationalId,
            BhytNumber = p.BhytNumber,
            BloodType = p.BloodType,
            RhFactor = p.RhFactor,
            PrimaryFacilityId = p.PrimaryFacilityId,
            PrimaryFacilityName = p.PrimaryFacility?.Name,
            Allergies = p.Allergies.Select(a => new PatientAllergyDto
            {
                Id = a.Id,
                PatientId = a.PatientId,
                AllergenType = a.AllergenType,
                AllergenTypeName = a.AllergenType.ToString(),
                AllergenName = a.AllergenName,
                Severity = a.Severity,
                SeverityName = a.Severity.ToString(),
                ReactionDescription = a.ReactionDescription,
                RecordedAtUtc = a.RecordedAtUtc
            }).ToList(),
            EmergencyContacts = p.EmergencyContacts.Select(c => new EmergencyContactDto
            {
                Id = c.Id,
                PatientId = c.PatientId,
                FullName = c.FullName,
                Relationship = c.Relationship,
                PhoneNumber = c.PhoneNumber,
                Address = c.Address,
                IsPrimary = c.IsPrimary,
                IsGuardian = c.IsGuardian
            }).ToList()
        };
    }

    private static string? NormalizeNationalId(string? nationalId)
    {
        if (string.IsNullOrWhiteSpace(nationalId)) return null;
        var trimmed = System.Text.RegularExpressions.Regex.Replace(nationalId.Trim(), @"\s+", "");
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    private static bool IsNationalIdUniqueViolation(DbUpdateException ex)
    {
        var inner = ex.InnerException;
        if (inner == null) return false;

        if (inner is Microsoft.Data.SqlClient.SqlException sqlEx
            && (sqlEx.Number == 2627 || sqlEx.Number == 2601))
        {
            return sqlEx.Message.Contains("NationalId", StringComparison.OrdinalIgnoreCase)
                || sqlEx.Message.Contains("IX_Patients_NationalId", StringComparison.OrdinalIgnoreCase);
        }

        if (inner.Message.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase)
            && inner.Message.Contains("NationalId", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }
}
