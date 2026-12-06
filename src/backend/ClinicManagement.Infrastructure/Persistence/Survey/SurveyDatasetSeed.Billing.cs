using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Pharmacy;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.Persistence.Survey;

public static partial class SurveyDatasetSeed
{
    // Medicines left below their reorder level for the admin "sắp hết hàng" card; every other medicine is restocked.
    internal static readonly string[] LowStockCodes = ["MED10", "MED14", "MED24"];
    private static readonly Dictionary<string, int> LowStockLeft = new() { ["MED14"] = 28, ["MED24"] = 16 };

    private static async Task WritePrescriptionsAsync(SurveyState state, CancellationToken ct)
    {
        var db = state.Db;
        var demand = state.Bookings.Where(b => b.Dispensed).SelectMany(b => b.Case.Medicines)
            .GroupBy(m => m.Code).ToDictionary(g => g.Key, g => g.Sum(m => m.Quantity));
        await RestockAsync(state, state.Today.AddDays(-HistoryDays - 4), code => (demand.GetValueOrDefault(code) / 100 + 2) * 100, ct);
        var medicines = await db.Medicines.AsNoTracking().ToDictionaryAsync(m => m.Code, m => m.Id, ct);
        foreach (var booking in state.Bookings.Where(b => b.Prescribed).OrderBy(b => b.CompletedAtUtc))
        {
            var prescription = new Prescription
            {
                PatientVisitId = booking.VisitId, AppointmentId = booking.AppointmentId, PatientId = booking.Patient.Id,
                DoctorId = booking.Doctor.Doctor.Id, Status = PrescriptionStatus.Issued, Notes = booking.Case.Plan,
                CreatedAt = booking.CompletedAtUtc!.Value.AddMinutes(-3),
                Items = booking.Case.Medicines.Select(m => new PrescriptionItem
                {
                    MedicineId = medicines[m.Code], Quantity = m.Quantity, Dosage = m.Dosage, Frequency = m.Frequency, DurationDays = m.Days
                }).ToList()
            };
            db.Prescriptions.Add(prescription);
            await db.SaveChangesAsync(ct);
            booking.PrescriptionId = prescription.Id;
            if (booking.Dispensed)
            {
                await RealisticDevelopmentSeed.DispenseAsync(db, state.Clock, prescription, state.Pharmacist, booking.CompletedAtUtc.Value.AddMinutes(20));
                await db.SaveChangesAsync(ct);
            }
            db.ChangeTracker.Clear();
        }
    }

    private static async Task RestockAsync(SurveyState state, DateOnly receivedOn, Func<string, int> quantityOf, CancellationToken ct, int? onlyBelow = null)
    {
        var db = state.Db;
        var receivedAt = RealisticDevelopmentSeed.At(state.Clock, receivedOn, 8, 30);
        var stock = await db.Medicines.WithUsableStock(db, state.Today).Where(s => s.Medicine.IsActive).ToListAsync(ct);
        var number = 1;
        foreach (var item in stock.Where(s => !LowStockCodes.Contains(s.Medicine.Code)))
        {
            if (onlyBelow.HasValue && item.Quantity > item.Medicine.ReorderLevel + onlyBelow.Value) continue;
            var medicine = item.Medicine;
            var quantity = quantityOf(medicine.Code);
            string batchNumber;
            do batchNumber = $"LOT-{receivedOn:yyMM}-S{number++:D3}";
            while (await db.MedicineBatches.AnyAsync(b => b.BatchNumber == batchNumber, ct));
            var batch = new MedicineBatch
            {
                Medicine = medicine, BatchNumber = batchNumber, ExpiryDate = state.Today.AddMonths(14), QuantityReceived = quantity,
                QuantityRemaining = quantity, ReceivedAt = receivedAt, CreatedByUserId = state.Pharmacist
            };
            db.MedicineBatches.Add(batch);
            medicine.StockQuantity += quantity;
            medicine.UpdatedAt = receivedAt;
            db.MedicineStockTransactions.Add(new MedicineStockTransaction
            {
                MedicineId = medicine.Id, MedicineBatch = batch, Type = MedicineStockTransactionType.StockIn, QuantityChange = quantity,
                BalanceAfter = medicine.StockQuantity, ActorUserId = state.Pharmacist, Reason = "Nhập lô thuốc bổ sung", CreatedAt = receivedAt
            });
        }
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }

    private static async Task BalanceStockAsync(SurveyState state, CancellationToken ct)
    {
        var db = state.Db;
        await RestockAsync(state, state.Today.AddDays(-7), _ => 300, ct, onlyBelow: 30);
        var allocator = new MedicineBatchAllocator(db, state.Clock);
        var countedAt = RealisticDevelopmentSeed.At(state.Clock, PreviousWorkday(state.Today.AddDays(-2)), 16, 30);
        foreach (var (code, left) in LowStockLeft)
        {
            var medicine = await db.Medicines.SingleAsync(m => m.Code == code, ct);
            var usable = await db.Medicines.Where(m => m.Id == medicine.Id).WithUsableStock(db, state.Today).Select(s => s.Quantity).SingleAsync(ct);
            if (usable <= left) continue;
            await allocator.Deduct(medicine, usable - left, MedicineStockTransactionType.Adjustment, null, "Điều chỉnh tồn kho sau kiểm kê định kỳ", state.Pharmacist);
            foreach (var entry in db.MedicineStockTransactions.Local.Where(t => t.MedicineId == medicine.Id && t.Id == 0))
                entry.CreatedAt = countedAt;
        }
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }

    private static async Task WriteBillingAsync(SurveyState state, CancellationToken ct)
    {
        var db = state.Db;
        var packages = await WritePackageRegistrationsAsync(state, ct);
        var services = await db.DiagnosticServices.AsNoTracking().ToDictionaryAsync(s => s.Code, ct);
        var medicines = await db.Medicines.AsNoTracking().ToDictionaryAsync(m => m.Code, ct);
        var invoices = new List<Invoice>();
        var owners = new Dictionary<Invoice, SurveyBooking>();
        foreach (var booking in state.Bookings.Where(b => b.Status == AppointmentStatus.Completed))
        {
            var invoice = NewInvoice(state, booking.Patient.Id, InvoiceSourceType.Appointment, booking.CompletedAtUtc!.Value.AddMinutes(2));
            invoice.AppointmentId = booking.AppointmentId;
            invoice.PatientVisitId = booking.VisitId;
            var specialty = booking.Specialty;
            invoice.Items.Add(Item(specialty.SpecialtyCode, $"Phí khám {specialty.Name.ToLowerInvariant()}", specialty.ConsultationFee, 1, "Consultation", booking.VisitId));
            if (booking.OrderItemId is { } orderItem)
            {
                var service = services[booking.Case.ServiceCode!];
                invoice.Items.Add(Item(service.Code, service.Name, service.Price ?? 0, 1, "DiagnosticItem", orderItem));
            }
            if (booking.Dispensed)
                foreach (var prescribed in booking.Case.Medicines)
                {
                    var medicine = medicines[prescribed.Code];
                    invoice.Items.Add(Item(medicine.Code, medicine.Name, medicine.UnitPrice ?? 0, prescribed.Quantity, "PrescriptionItem:v2",
                        booking.PrescriptionId!.Value * 4294967296L + medicine.Id));
                }
            invoices.Add(invoice);
            owners[invoice] = booking;
        }
        invoices.AddRange(packages);
        foreach (var invoice in invoices.OrderBy(i => i.CreatedAtUtc))
        {
            invoice.Subtotal = invoice.TotalAmount = invoice.Items.Sum(i => i.LineTotal);
            invoice.Status = InvoiceStatus.Paid;
            invoice.PaidAtUtc = invoice.CreatedAtUtc.AddMinutes(state.Rng.Next(3, 16));
            invoice.PaidByUserId = invoice.CreatedByUserId;
            invoice.Payments.Add(new Payment
            {
                PaymentCode = Code(state, "PAY", DateOnly.FromDateTime(state.Vn(invoice.PaidAtUtc.Value)), 8), Amount = invoice.TotalAmount,
                Method = state.Rng.Next(3) == 0 ? PaymentMethod.ManualBankTransfer : PaymentMethod.Cash,
                ReceivedAtUtc = invoice.PaidAtUtc.Value, ReceivedByUserId = invoice.CreatedByUserId, Status = PaymentStatus.Succeeded
            });
            db.Invoices.Add(invoice);
            await db.SaveChangesAsync(ct);
            if (owners.TryGetValue(invoice, out var owner)) owner.InvoiceId = invoice.Id;
            db.ChangeTracker.Clear();
        }
    }

    private static async Task<List<Invoice>> WritePackageRegistrationsAsync(SurveyState state, CancellationToken ct)
    {
        var db = state.Db;
        var packages = await db.HealthPackages.AsNoTracking().Where(p => p.IsActive).OrderBy(p => p.Code).ToListAsync(ct);
        var purchases = await db.HealthPackageRegistrations.AsNoTracking().ToListAsync(ct);
        var patients = state.Patients.Where(p => p.Id != state.MainPatient.Id).ToList();
        var invoices = new List<Invoice>();
        int[] offsets = [-50, -37, -24, -12, -3, 4];
        for (var i = 0; i < offsets.Length && packages.Count > 0; i++)
        {
            var date = NextWorkday(state.Today.AddDays(offsets[i]));
            var package = packages[i % packages.Count];
            if (DemoRevenueDevelopmentSeed.FindPatient(patients, package, date, purchases, i * 7) is not { } patient) continue;
            var upcoming = date > state.Today;
            var registration = new HealthPackageRegistration
            {
                RegistrationCode = Code(state, "REG", date, 8), PatientId = patient.Id, HealthPackageId = package.Id, PackagePrice = package.Price, PreferredDate = date,
                ContactPhone = patient.PhoneNumber ?? "0900000000", Note = upcoming ? "Ưu tiên khám buổi sáng" : null,
                Status = upcoming ? HealthPackageRegistrationStatus.Pending : HealthPackageRegistrationStatus.Confirmed,
                CreatedAt = upcoming ? state.Utc(state.NowVn.AddHours(-5)) : RealisticDevelopmentSeed.At(state.Clock, date.AddDays(-3), 10, 15)
            };
            db.HealthPackageRegistrations.Add(registration);
            await db.SaveChangesAsync(ct);
            purchases.Add(registration);
            if (upcoming) continue;
            await AddPackageVisitAsync(state, registration, package.Code, date, ct);
            var invoice = NewInvoice(state, patient.Id, InvoiceSourceType.HealthPackageRegistration, RealisticDevelopmentSeed.At(state.Clock, date, 8, 20));
            invoice.HealthPackageRegistrationId = registration.Id;
            invoice.Items.Add(Item(package.Code, package.Name, package.Price, 1, "HealthPackage", registration.Id));
            invoices.Add(invoice);
        }
        db.ChangeTracker.Clear();
        return invoices;
    }

    private static readonly Dictionary<string, string> PackageDepartments = new()
    {
        ["PKG01"] = "KKB", ["PKG02"] = "KTM", ["PKG03"] = "KNHI", ["PKG04"] = "KPS", ["PKG05"] = "KCXK", ["PKG06"] = "KKB"
    };

    // Reception checks a package patient in like any arrival, so the package's revenue belongs to the visit's department.
    private static async Task AddPackageVisitAsync(SurveyState state, HealthPackageRegistration registration, string packageCode, DateOnly date,
        CancellationToken ct)
    {
        var db = state.Db;
        var departmentCode = PackageDepartments.GetValueOrDefault(packageCode, "KKB");
        var department = state.Departments.First(d => d.Code == departmentCode);
        var sequence = await db.DailyQueueSequences.SingleOrDefaultAsync(s =>
            s.FacilityId == state.Facility.Id && s.DepartmentId == department.Id && s.Date == date, ct);
        if (sequence == null)
        {
            sequence = new DailyQueueSequence { FacilityId = state.Facility.Id, DepartmentId = department.Id, Date = date };
            db.DailyQueueSequences.Add(sequence);
        }
        var queue = ++sequence.LastNumber;
        var code = $"VIS-{date:yyyyMMdd}-{queue:D4}";
        for (var suffix = 1; await db.PatientVisits.AnyAsync(v => v.VisitCode == code, ct); suffix++)
            code = $"VIS-{date:yyyyMMdd}-{queue:D4}-G{suffix}";
        var checkedIn = RealisticDevelopmentSeed.At(state.Clock, date, 8, 5);
        db.PatientVisits.Add(new PatientVisit
        {
            VisitCode = code, PatientId = registration.PatientId, HealthPackageRegistrationId = registration.Id, FacilityId = state.Facility.Id,
            DepartmentId = department.Id, VisitDate = date, ArrivalType = VisitArrivalType.HealthPackage, ChiefComplaint = "Khám theo gói đã đăng ký",
            QueueNumber = queue, Status = VisitStatus.Completed, CheckedInAtUtc = checkedIn, CreatedAtUtc = checkedIn,
            CreatedByUserId = state.Receptionists[registration.PatientId % state.Receptionists.Length],
            ConsultationStartedAtUtc = checkedIn.AddMinutes(30), CompletedAtUtc = checkedIn.AddHours(2), UpdatedAtUtc = checkedIn.AddHours(2)
        });
        await db.SaveChangesAsync(ct);
    }

    private static Invoice NewInvoice(SurveyState state, long patientId, InvoiceSourceType source, DateTime createdAtUtc) => new()
    {
        InvoiceCode = Code(state, "INV", DateOnly.FromDateTime(state.Vn(createdAtUtc)), 8), PatientId = patientId, SourceType = source,
        CreatedByUserId = state.Receptionists[patientId % state.Receptionists.Length], CreatedAtUtc = createdAtUtc
    };

    private static InvoiceItem Item(string code, string description, decimal price, int quantity, string referenceType, long referenceId) => new()
    {
        ItemCode = code, Description = description, Quantity = quantity, UnitPrice = price, LineTotal = price * quantity,
        ReferenceType = referenceType, ReferenceId = referenceId
    };
}
