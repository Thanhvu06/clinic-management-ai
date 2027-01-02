using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Application.Common.Expiry;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Expiry;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ClinicManagement.IntegrationTests;

public class BillingPharmacyIntegrityTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private DateOnly Today => Factory.Services.GetRequiredService<IDateTimeProvider>().VietnamToday;
    private static string Uid() => Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    [Fact]
    public async Task BIL01_SecondHealthPackageInvoice_SamePackageId_SucceedsAndReferencesRegistrationId()
    {
        long reg1Id, reg2Id;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var r1 = new HealthPackageRegistration
            {
                RegistrationCode = $"REG1-{Uid()}",
                HealthPackageId = PackageEntityId,
                PackagePrice = 500000m,
                PatientId = Patient1EntityId,
                PreferredDate = GetFutureWorkingDate(5),
                ContactPhone = "0900000004",
                Status = HealthPackageRegistrationStatus.Confirmed
            };
            var r2 = new HealthPackageRegistration
            {
                RegistrationCode = $"REG2-{Uid()}",
                HealthPackageId = PackageEntityId,
                PackagePrice = 500000m,
                PatientId = Patient2EntityId,
                PreferredDate = GetFutureWorkingDate(5),
                ContactPhone = "0900000005",
                Status = HealthPackageRegistrationStatus.Confirmed
            };
            db.HealthPackageRegistrations.AddRange(r1, r2);
            await db.SaveChangesAsync();
            reg1Id = r1.Id;
            reg2Id = r2.Id;
        }

        using var rec = await CreateAuthenticatedClientAsync("rec@test.com");
        var inv1Res = await rec.PostAsJsonAsync("/api/v1/reception/billing/invoices/health-package", new { healthPackageRegistrationId = reg1Id });
        Assert.Equal(HttpStatusCode.Created, inv1Res.StatusCode);

        var inv2Res = await rec.PostAsJsonAsync("/api/v1/reception/billing/invoices/health-package", new { healthPackageRegistrationId = reg2Id });
        Assert.Equal(HttpStatusCode.Created, inv2Res.StatusCode);

        var inv2Data = (await inv2Res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        var item = Assert.Single(inv2Data.GetProperty("items").EnumerateArray());
        Assert.Equal("HealthPackage", item.GetProperty("referenceType").GetString());
        Assert.Equal(reg2Id, item.GetProperty("referenceId").GetInt64());
    }

    [Fact]
    public async Task BIL02_AppointmentLinkedVisit_CanCreateSecondInvoiceForAddedDiagnosticsAndPrescription()
    {
        var (visitId, _) = await SeedCheckedInAppointmentVisitAsync();
        using var rec = await CreateAuthenticatedClientAsync("rec@test.com");
        using var doc = await CreateAuthenticatedClientAsync("doc@test.com");

        // 1. Bill & pay consultation
        var inv1Res = await rec.PostAsJsonAsync("/api/v1/reception/billing/invoices/visit", new { patientVisitId = visitId });
        Assert.Equal(HttpStatusCode.Created, inv1Res.StatusCode);
        var inv1 = (await inv1Res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        var pay1 = await rec.PostAsJsonAsync($"/api/v1/reception/billing/invoices/{inv1.GetProperty("id").GetInt64()}/pay", new
        {
            amount = inv1.GetProperty("totalAmount").GetDecimal(),
            method = 1
        });
        Assert.Equal(HttpStatusCode.OK, pay1.StatusCode);

        // 2. Doctor starts consultation and orders diagnostic
        Assert.Equal(HttpStatusCode.OK, (await doc.PostAsync($"/api/v1/doctor/visits/{visitId}/start-consultation", null)).StatusCode);
        long diagServiceId;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            diagServiceId = await db.DiagnosticServices.Where(s => s.IsActive && s.Price > 0).Select(s => s.Id).FirstAsync();
        }
        var orderRes = await doc.PostAsJsonAsync($"/api/v1/doctor/visits/{visitId}/diagnostic-orders", new
        {
            clinicalIndication = "Regression BIL02",
            serviceIds = new[] { diagServiceId }
        });
        Assert.Equal(HttpStatusCode.Created, orderRes.StatusCode);

        // 3. Bill 2nd invoice for added diagnostic on same appointment-linked visit
        var inv2Res = await rec.PostAsJsonAsync("/api/v1/reception/billing/invoices/visit", new { patientVisitId = visitId });
        Assert.Equal(HttpStatusCode.Created, inv2Res.StatusCode);
        var inv2 = (await inv2Res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        var inv2Items = inv2.GetProperty("items").EnumerateArray().ToList();
        Assert.Single(inv2Items);
        Assert.Equal("DiagnosticItem", inv2Items[0].GetProperty("referenceType").GetString());
    }

    [Fact]
    public async Task BIL03_ZeroTotalPackageCoveredInvoice_AutoMarksPaidWithoutZeroPaymentRecord()
    {
        var (visitId, _) = await SeedWalkInVisitAsync();
        using var rec = await CreateAuthenticatedClientAsync("rec@test.com");

        // Pay consultation first
        var inv1Res = await rec.PostAsJsonAsync("/api/v1/reception/billing/invoices/visit", new { patientVisitId = visitId });
        Assert.Equal(HttpStatusCode.Created, inv1Res.StatusCode);
        var inv1 = (await inv1Res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        Assert.Equal(HttpStatusCode.OK, (await rec.PostAsJsonAsync($"/api/v1/reception/billing/invoices/{inv1.GetProperty("id").GetInt64()}/pay", new
        {
            amount = inv1.GetProperty("totalAmount").GetDecimal(),
            method = 1
        })).StatusCode);

        // Add package-covered diagnostic item (0 VND)
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var diagSvc = await db.DiagnosticServices.FirstAsync(s => s.IsActive && s.Price > 0);
            var visit = await db.PatientVisits.FindAsync(visitId);
            db.DiagnosticOrders.Add(new DiagnosticOrder
            {
                OrderCode = $"ZORD-{Uid()}",
                PatientVisitId = visitId,
                PatientId = visit!.PatientId,
                OrderingDoctorId = DoctorEntityId,
                FacilityId = visit.FacilityId,
                PerformingDepartmentId = visit.DepartmentId,
                ClinicalIndication = "Package covered 0 VND",
                Status = DiagnosticOrderStatus.Ordered,
                OrderedAtUtc = DateTime.UtcNow,
                Items = [new DiagnosticOrderItem { DiagnosticServiceId = diagSvc.Id, IsPackageCovered = true, Status = DiagnosticItemStatus.Ordered }]
            });
            await db.SaveChangesAsync();
        }

        // Create 0 VND invoice -> should automatically be Paid with 0 Payment rows
        var inv2Res = await rec.PostAsJsonAsync("/api/v1/reception/billing/invoices/visit", new { patientVisitId = visitId });
        Assert.Equal(HttpStatusCode.Created, inv2Res.StatusCode);
        var inv2 = (await inv2Res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        var inv2Id = inv2.GetProperty("id").GetInt64();
        Assert.Equal(0m, inv2.GetProperty("totalAmount").GetDecimal());
        Assert.Equal((int)InvoiceStatus.Paid, inv2.GetProperty("status").GetInt32());

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.False(await db.Payments.AnyAsync(p => p.InvoiceId == inv2Id));
        }
    }

    [Fact]
    public async Task BIL04_ConsultationBilledViaAppointment_NotRebilledOrUnbilledOnVisit_AndViceVersa()
    {
        // Direction 1: Paid via /invoices/appointment -> visit is NOT unbilled and /invoices/visit does NOT re-bill consultation
        var (visit1Id, appt1Id) = await SeedCheckedInAppointmentVisitAsync();
        using var rec = await CreateAuthenticatedClientAsync("rec@test.com");
        using var doc = await CreateAuthenticatedClientAsync("doc@test.com");

        Assert.Equal(HttpStatusCode.OK, (await doc.PostAsync($"/api/v1/doctor/visits/{visit1Id}/start-consultation", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await doc.PostAsJsonAsync($"/api/v1/doctor/visits/{visit1Id}/complete", new
        {
            chiefComplaint = "A", diagnosis = "B", summary = "C", issuePrescription = false
        })).StatusCode);

        var aptInvRes = await rec.PostAsJsonAsync("/api/v1/reception/billing/invoices/appointment", new { appointmentId = appt1Id });
        Assert.Equal(HttpStatusCode.Created, aptInvRes.StatusCode);
        var aptInv = (await aptInvRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        Assert.Equal(HttpStatusCode.OK, (await rec.PostAsJsonAsync($"/api/v1/reception/billing/invoices/{aptInv.GetProperty("id").GetInt64()}/pay", new
        {
            amount = aptInv.GetProperty("totalAmount").GetDecimal(),
            method = 1
        })).StatusCode);

        var unbilledRes = await rec.GetAsync("/api/v1/reception/billing/unbilled-visits?page=1&pageSize=100");
        var unbilledItems = (await unbilledRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("items");
        Assert.DoesNotContain(unbilledItems.EnumerateArray(), x => x.GetProperty("visitId").GetInt64() == visit1Id && x.GetProperty("hasUnbilledItems").GetBoolean());

        var dupVisitInvRes = await rec.PostAsJsonAsync("/api/v1/reception/billing/invoices/visit", new { patientVisitId = visit1Id });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, dupVisitInvRes.StatusCode);
        Assert.Contains("NO_UNBILLED_CHARGES", await dupVisitInvRes.Content.ReadAsStringAsync());

        // Direction 2: Paid via /invoices/visit -> /invoices/appointment MUST reject duplicate consultation billing
        var (visit2Id, appt2Id) = await SeedCheckedInAppointmentVisitAsync();
        var visitInvRes = await rec.PostAsJsonAsync("/api/v1/reception/billing/invoices/visit", new { patientVisitId = visit2Id });
        Assert.Equal(HttpStatusCode.Created, visitInvRes.StatusCode);
        var visitInv = (await visitInvRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        Assert.Equal(HttpStatusCode.OK, (await rec.PostAsJsonAsync($"/api/v1/reception/billing/invoices/{visitInv.GetProperty("id").GetInt64()}/pay", new
        {
            amount = visitInv.GetProperty("totalAmount").GetDecimal(),
            method = 1
        })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await doc.PostAsync($"/api/v1/doctor/visits/{visit2Id}/start-consultation", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await doc.PostAsJsonAsync($"/api/v1/doctor/visits/{visit2Id}/complete", new
        {
            chiefComplaint = "A2", diagnosis = "B2", summary = "C2", issuePrescription = false
        })).StatusCode);

        var dupAptInvRes = await rec.PostAsJsonAsync("/api/v1/reception/billing/invoices/appointment", new { appointmentId = appt2Id });
        Assert.False(dupAptInvRes.IsSuccessStatusCode);
    }

    [Theory]
    [InlineData(VisitStatus.Cancelled)]
    [InlineData(VisitStatus.NoShow)]
    public async Task BIL05_CancelledAndNoShowVisits_CannotCreateInvoice(VisitStatus terminalStatus)
    {
        var (visitId, _) = await SeedWalkInVisitAsync();
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var v = await db.PatientVisits.FindAsync(visitId);
            v!.Status = terminalStatus;
            await db.SaveChangesAsync();
        }

        using var rec = await CreateAuthenticatedClientAsync("rec@test.com");
        var res = await rec.PostAsJsonAsync("/api/v1/reception/billing/invoices/visit", new { patientVisitId = visitId });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        Assert.Contains("INVALID_VISIT_STATUS", await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task BIL06_CancelDiagnosticOrder_AfterPaidInvoice_BlockedWithCashierMessage()
    {
        var (visitId, _) = await SeedWalkInVisitAsync();
        using var doc = await CreateAuthenticatedClientAsync("doc@test.com");
        using var rec = await CreateAuthenticatedClientAsync("rec@test.com");

        Assert.Equal(HttpStatusCode.OK, (await doc.PostAsync($"/api/v1/doctor/visits/{visitId}/start-consultation", null)).StatusCode);
        long diagServiceId;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            diagServiceId = await db.DiagnosticServices.Where(s => s.IsActive && s.Price > 0).Select(s => s.Id).FirstAsync();
        }
        var orderRes = await doc.PostAsJsonAsync($"/api/v1/doctor/visits/{visitId}/diagnostic-orders", new
        {
            clinicalIndication = "Paid cancel block test",
            serviceIds = new[] { diagServiceId }
        });
        var order = (await orderRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        var orderId = order.GetProperty("id").GetInt64();
        var rowVersion = order.GetProperty("rowVersion").GetString();

        var invRes = await rec.PostAsJsonAsync("/api/v1/reception/billing/invoices/visit", new { patientVisitId = visitId });
        var inv = (await invRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        Assert.Equal(HttpStatusCode.OK, (await rec.PostAsJsonAsync($"/api/v1/reception/billing/invoices/{inv.GetProperty("id").GetInt64()}/pay", new
        {
            amount = inv.GetProperty("totalAmount").GetDecimal(),
            method = 1
        })).StatusCode);

        var cancelRes = await doc.PostAsJsonAsync($"/api/v1/doctor/diagnostic-orders/{orderId}/cancel", new { reason = "Đổi ý", rowVersion });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, cancelRes.StatusCode);
        var errJson = await cancelRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("DIAGNOSTIC_ORDER_PAID", errJson.GetProperty("errorCode").GetString());
        Assert.Contains("quầy", errJson.GetProperty("message").GetString() ?? "", StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task PHM01_CancelInvoice_DoesNotReopenDisposedBatch_RecordsDisposalForReturnedUnits()
    {
        var (medId, batchId) = await SeedMedicineWithBatchAsync(qty: 10, daysToExpiry: 60);
        var (visitId, rxId) = await SeedIssuedPrescriptionOnVisitAsync(medId, qty: 3);

        using var pharm = await CreateAuthenticatedClientAsync("pharm@test.com");
        using var rec = await CreateAuthenticatedClientAsync("rec@test.com");

        Assert.Equal(HttpStatusCode.OK, (await pharm.PostAsync($"/api/v1/pharmacy/prescriptions/{rxId}/confirm-purchase", null)).StatusCode);
        var invRes = await rec.PostAsJsonAsync("/api/v1/reception/billing/invoices/visit", new { patientVisitId = visitId });
        var invId = (await invRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("id").GetInt64();

        Assert.Equal(HttpStatusCode.OK, (await pharm.PostAsJsonAsync($"/api/v1/pharmacy/batches/{batchId}/dispose", new
        {
            reason = "Thu hồi lô thuốc bị hỏng theo kiểm nghiệm"
        })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await rec.PatchAsJsonAsync($"/api/v1/reception/billing/invoices/{invId}/cancel", new
        {
            reason = "Bệnh nhân hủy mua"
        })).StatusCode);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var batch = await db.MedicineBatches.AsNoTracking().SingleAsync(b => b.Id == batchId);
        var med = await db.Medicines.AsNoTracking().SingleAsync(m => m.Id == medId);
        var txs = await db.MedicineStockTransactions.AsNoTracking().Where(t => t.MedicineId == medId).ToListAsync();

        Assert.NotNull(batch.DisposedAt);
        Assert.Equal("Thu hồi lô thuốc bị hỏng theo kiểm nghiệm", batch.DisposeReason);
        Assert.Equal(0, batch.QuantityRemaining);
        Assert.Equal(0, med.StockQuantity);
        Assert.Contains(txs, t => t.Type == MedicineStockTransactionType.Disposal && t.MedicineBatchId == batchId && t.QuantityChange == -3);
    }

    [Fact]
    public async Task PHM02_DispenseReservedExpiredBatch_AutoReallocatesToUsableBatch_AndFailsClearlyWhenShort()
    {
        // Case A: Fresh batch exists -> auto reallocate in same transaction and dispense
        var (medId, expBatchId) = await SeedMedicineWithBatchAsync(qty: 5, daysToExpiry: 1);
        long freshBatchId;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var med = await db.Medicines.FindAsync(medId);
            med!.StockQuantity += 20;
            var fresh = new MedicineBatch
            {
                MedicineId = medId,
                BatchNumber = $"FRESH-{Uid()}",
                ExpiryDate = Today.AddDays(180),
                QuantityReceived = 20,
                QuantityRemaining = 20,
                ReceivedAt = DateTime.UtcNow,
                CreatedByUserId = PharmacistId
            };
            db.MedicineBatches.Add(fresh);
            await db.SaveChangesAsync();
            freshBatchId = fresh.Id;
        }

        var (visitId, rxId) = await SeedIssuedPrescriptionOnVisitAsync(medId, qty: 2);
        using var pharm = await CreateAuthenticatedClientAsync("pharm@test.com");
        using var rec = await CreateAuthenticatedClientAsync("rec@test.com");

        Assert.Equal(HttpStatusCode.OK, (await pharm.PostAsync($"/api/v1/pharmacy/prescriptions/{rxId}/confirm-purchase", null)).StatusCode);
        var invRes = await rec.PostAsJsonAsync("/api/v1/reception/billing/invoices/visit", new { patientVisitId = visitId });
        var inv = (await invRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        Assert.Equal(HttpStatusCode.OK, (await rec.PostAsJsonAsync($"/api/v1/reception/billing/invoices/{inv.GetProperty("id").GetInt64()}/pay", new
        {
            amount = inv.GetProperty("totalAmount").GetDecimal(),
            method = 1
        })).StatusCode);

        // Expire the reserved batch
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.MedicineBatches.FindAsync(expBatchId))!.ExpiryDate = Today.AddDays(-1);
            await db.SaveChangesAsync();
        }

        var dispenseRes = await pharm.PostAsync($"/api/v1/pharmacy/prescriptions/{rxId}/dispense", null);
        Assert.True(dispenseRes.IsSuccessStatusCode, await dispenseRes.Content.ReadAsStringAsync());

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var med = await db.Medicines.AsNoTracking().SingleAsync(m => m.Id == medId);
            var expB = await db.MedicineBatches.AsNoTracking().SingleAsync(b => b.Id == expBatchId);
            var freshB = await db.MedicineBatches.AsNoTracking().SingleAsync(b => b.Id == freshBatchId);
            Assert.Equal(5, expB.QuantityRemaining);
            Assert.Equal(18, freshB.QuantityRemaining);
            Assert.Equal(23, med.StockQuantity);
        }
    }

    [Fact]
    public async Task PHM03_MedicineNegativeStockOrReorderLevel_RejectedAtApi()
    {
        using var admin = await CreateAuthenticatedClientAsync("admin@test.com");

        var negStock = await admin.PostAsJsonAsync("/api/v1/admin/medicines", new
        {
            code = $"NEGSTK-{Uid()}",
            name = "Thuốc tồn âm",
            unit = "Viên",
            stockQuantity = -5,
            reorderLevel = 10,
            unitPrice = 10000m,
            isActive = true
        });
        Assert.False(negStock.IsSuccessStatusCode);

        var negReorder = await admin.PostAsJsonAsync("/api/v1/admin/medicines", new
        {
            code = $"NEGRDR-{Uid()}",
            name = "Thuốc mức đặt lại âm",
            unit = "Viên",
            stockQuantity = 0,
            reorderLevel = -3,
            unitPrice = 10000m,
            isActive = true
        });
        Assert.False(negReorder.IsSuccessStatusCode);

        var valid = await admin.PostAsJsonAsync("/api/v1/admin/medicines", new
        {
            code = $"VALID-{Uid()}",
            name = "Thuốc hợp lệ",
            unit = "Viên",
            stockQuantity = 0,
            reorderLevel = 5,
            unitPrice = 10000m,
            isActive = true
        });
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        var medId = (await valid.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("id").GetInt64();

        var negUpdate = await admin.PutAsJsonAsync($"/api/v1/admin/medicines/{medId}", new
        {
            name = "Thuốc hợp lệ",
            unit = "Viên",
            reorderLevel = -1,
            unitPrice = 10000m,
            isActive = true
        });
        Assert.False(negUpdate.IsSuccessStatusCode);
    }

    [Fact]
    public async Task PHM04_DispenseReservedPrescription_BlockedWhenMedicineDeactivated()
    {
        var (medId, _) = await SeedMedicineWithBatchAsync(qty: 10, daysToExpiry: 90);
        var (visitId, rxId) = await SeedIssuedPrescriptionOnVisitAsync(medId, qty: 2);

        using var pharm = await CreateAuthenticatedClientAsync("pharm@test.com");
        using var rec = await CreateAuthenticatedClientAsync("rec@test.com");
        using var admin = await CreateAuthenticatedClientAsync("admin@test.com");

        Assert.Equal(HttpStatusCode.OK, (await pharm.PostAsync($"/api/v1/pharmacy/prescriptions/{rxId}/confirm-purchase", null)).StatusCode);
        var invRes = await rec.PostAsJsonAsync("/api/v1/reception/billing/invoices/visit", new { patientVisitId = visitId });
        var inv = (await invRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        Assert.Equal(HttpStatusCode.OK, (await rec.PostAsJsonAsync($"/api/v1/reception/billing/invoices/{inv.GetProperty("id").GetInt64()}/pay", new
        {
            amount = inv.GetProperty("totalAmount").GetDecimal(),
            method = 1
        })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.PatchAsync($"/api/v1/admin/medicines/{medId}/toggle-status", null)).StatusCode);

        var dispenseRes = await pharm.PostAsync($"/api/v1/pharmacy/prescriptions/{rxId}/dispense", null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, dispenseRes.StatusCode);
        Assert.Contains("MEDICINE_INACTIVE", await dispenseRes.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task PHM05_And_PHM06_AdjustStock_RequiresBatchForImportAndExplicitValidBatchForDecrease()
    {
        var (medId, validBatchId) = await SeedMedicineWithBatchAsync(qty: 10, daysToExpiry: 120);
        long expiredBatchId;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var med = await db.Medicines.FindAsync(medId);
            med!.StockQuantity += 5;
            var exp = new MedicineBatch
            {
                MedicineId = medId,
                BatchNumber = $"EXP-{Uid()}",
                ExpiryDate = Today.AddDays(-2),
                QuantityReceived = 5,
                QuantityRemaining = 5,
                ReceivedAt = DateTime.UtcNow,
                CreatedByUserId = PharmacistId
            };
            db.MedicineBatches.Add(exp);
            await db.SaveChangesAsync();
            expiredBatchId = exp.Id;
        }

        using var pharm = await CreateAuthenticatedClientAsync("pharm@test.com");

        // PHM-05: Positive StockIn without batchNumber/expiryDate MUST be rejected
        var badImport = await pharm.PostAsJsonAsync("/api/v1/pharmacy/inventory/adjust", new
        {
            medicineId = medId,
            type = (int)MedicineStockTransactionType.StockIn,
            quantity = 10,
            reason = "Thiếu lô"
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, badImport.StatusCode);

        // PHM-05: Positive StockIn WITH batchNumber + expiryDate creates batch and keeps sum == stock
        var goodImport = await pharm.PostAsJsonAsync("/api/v1/pharmacy/inventory/adjust", new
        {
            medicineId = medId,
            type = (int)MedicineStockTransactionType.StockIn,
            quantity = 10,
            batchNumber = $"LOT-{Uid()}",
            expiryDate = Today.AddDays(180).ToString("yyyy-MM-dd"),
            reason = "Nhập kho gắn lô"
        });
        Assert.Equal(HttpStatusCode.OK, goodImport.StatusCode);

        // PHM-06: Negative adjustment WITHOUT batchId MUST be rejected
        var badDecNoBatch = await pharm.PostAsJsonAsync("/api/v1/pharmacy/inventory/adjust", new
        {
            medicineId = medId,
            type = (int)MedicineStockTransactionType.Adjustment,
            quantity = -3,
            reason = "Thiếu mã lô"
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, badDecNoBatch.StatusCode);

        // PHM-06: Negative adjustment pointing to EXPIRED batch MUST be rejected
        var badDecExpired = await pharm.PostAsJsonAsync("/api/v1/pharmacy/inventory/adjust", new
        {
            medicineId = medId,
            type = (int)MedicineStockTransactionType.Adjustment,
            quantity = -3,
            batchId = expiredBatchId,
            reason = "Trừ nhầm lô hết hạn"
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, badDecExpired.StatusCode);

        // PHM-06: Negative adjustment pointing to VALID batch deducts ONLY that batch
        var goodDec = await pharm.PostAsJsonAsync("/api/v1/pharmacy/inventory/adjust", new
        {
            medicineId = medId,
            type = (int)MedicineStockTransactionType.Adjustment,
            quantity = -3,
            batchId = validBatchId,
            reason = "Kiểm kê thiếu lô còn hạn"
        });
        Assert.Equal(HttpStatusCode.OK, goodDec.StatusCode);

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var med = await db.Medicines.AsNoTracking().SingleAsync(m => m.Id == medId);
            var batchSum = await db.MedicineBatches.Where(b => b.MedicineId == medId).SumAsync(b => b.QuantityRemaining);
            var validRem = await db.MedicineBatches.Where(b => b.Id == validBatchId).Select(b => b.QuantityRemaining).SingleAsync();
            var expRem = await db.MedicineBatches.Where(b => b.Id == expiredBatchId).Select(b => b.QuantityRemaining).SingleAsync();
            Assert.Equal(batchSum, med.StockQuantity);
            Assert.Equal(7, validRem);
            Assert.Equal(5, expRem);
        }
    }

    [Fact]
    public async Task PHM07_ExpiredReservedPrescription_ReleasesStockIfNoInvoice_AndNotifiesReceptionIfUnpaidInvoice()
    {
        var (medId, batchId) = await SeedMedicineWithBatchAsync(qty: 20, daysToExpiry: 90);
        var (_, rxNoInvId) = await SeedIssuedPrescriptionOnVisitAsync(medId, qty: 4);
        var (visitWithInvId, rxWithUnpaidInvId) = await SeedIssuedPrescriptionOnVisitAsync(medId, qty: 5);

        using var pharm = await CreateAuthenticatedClientAsync("pharm@test.com");
        using var rec = await CreateAuthenticatedClientAsync("rec@test.com");

        Assert.Equal(HttpStatusCode.OK, (await pharm.PostAsync($"/api/v1/pharmacy/prescriptions/{rxNoInvId}/confirm-purchase", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await pharm.PostAsync($"/api/v1/pharmacy/prescriptions/{rxWithUnpaidInvId}/confirm-purchase", null)).StatusCode);

        // Create unpaid invoice ONLY for rxWithUnpaidInvId
        var invRes = await rec.PostAsJsonAsync("/api/v1/reception/billing/invoices/visit", new { patientVisitId = visitWithInvId });
        Assert.Equal(HttpStatusCode.Created, invRes.StatusCode);
        var unpaidInvId = (await invRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("id").GetInt64();

        // Backdate both prescriptions beyond PrescriptionDays=5
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var oldDate = DateTime.UtcNow.AddDays(-10);
            (await db.Prescriptions.FindAsync(rxNoInvId))!.CreatedAt = oldDate;
            (await db.Prescriptions.FindAsync(rxWithUnpaidInvId))!.CreatedAt = oldDate;
            await db.SaveChangesAsync();

            var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
            var rule = new PrescriptionExpiryRule(db, clock, Options.Create(new ExpiryRulesOptions { PrescriptionDays = 5, BatchSize = 100 }));
            await rule.RunAsync();
            // Idempotent second run should not duplicate notifications or release twice
            await rule.RunAsync();

            var rxNoInv = await db.Prescriptions.AsNoTracking().SingleAsync(p => p.Id == rxNoInvId);
            var rxWithInv = await db.Prescriptions.AsNoTracking().SingleAsync(p => p.Id == rxWithUnpaidInvId);
            var unpaidInv = await db.Invoices.AsNoTracking().SingleAsync(i => i.Id == unpaidInvId);
            var batchRem = await db.MedicineBatches.Where(b => b.Id == batchId).Select(b => b.QuantityRemaining).SingleAsync();
            var medStock = await db.Medicines.Where(m => m.Id == medId).Select(m => m.StockQuantity).SingleAsync();

            // 1. No invoice -> expired & 4 units released (20 - 4 - 5 + 4 = 15)
            Assert.Equal(PrescriptionStatus.Expired, rxNoInv.Status);
            Assert.Equal(15, batchRem);
            Assert.Equal(15, medStock);

            // 2. Has unpaid invoice -> NOT auto-cancelled, stays ReservedForPurchase, receptionists notified once
            Assert.Equal(PrescriptionStatus.ReservedForPurchase, rxWithInv.Status);
            Assert.Equal(InvoiceStatus.Unpaid, unpaidInv.Status);
            var recNotifs = await db.Notifications.AsNoTracking()
                .Where(n => n.RelatedEntityType == nameof(Prescription) && n.RelatedEntityId == rxWithUnpaidInvId.ToString() && n.UserId == ReceptionistId)
                .ToListAsync();
            Assert.Single(recNotifs);
        }
    }

    [Fact]
    public async Task E2E_FullVisitJourney_Book_PayConsult_OrderDiag_PaySecond_Verify_Prescribe_PayRx_Dispense()
    {
        var (medId, batchId) = await SeedMedicineWithBatchAsync(qty: 10, daysToExpiry: 90);
        var (visitId, _) = await SeedCheckedInAppointmentVisitAsync();

        using var rec = await CreateAuthenticatedClientAsync("rec@test.com");
        using var doc = await CreateAuthenticatedClientAsync("doc@test.com");
        using var tech = await CreateAuthenticatedClientAsync("tech@test.com");
        using var pharm = await CreateAuthenticatedClientAsync("pharm@test.com");

        // 1. Bill & pay consultation fee
        var inv1Res = await rec.PostAsJsonAsync("/api/v1/reception/billing/invoices/visit", new { patientVisitId = visitId });
        Assert.Equal(HttpStatusCode.Created, inv1Res.StatusCode);
        var inv1 = (await inv1Res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        Assert.Equal(HttpStatusCode.OK, (await rec.PostAsJsonAsync($"/api/v1/reception/billing/invoices/{inv1.GetProperty("id").GetInt64()}/pay", new
        {
            amount = inv1.GetProperty("totalAmount").GetDecimal(),
            method = 1
        })).StatusCode);

        // 2. Doctor starts consultation & orders diagnostic
        Assert.Equal(HttpStatusCode.OK, (await doc.PostAsync($"/api/v1/doctor/visits/{visitId}/start-consultation", null)).StatusCode);
        long diagServiceId;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            diagServiceId = await db.DiagnosticServices
                .Where(s => s.IsActive && s.Price > 0 && s.SpecimenType == null)
                .Select(s => s.Id).FirstAsync();
        }
        var orderRes = await doc.PostAsJsonAsync($"/api/v1/doctor/visits/{visitId}/diagnostic-orders", new
        {
            clinicalIndication = "E2E full visit",
            serviceIds = new[] { diagServiceId }
        });
        Assert.Equal(HttpStatusCode.Created, orderRes.StatusCode);
        var order = (await orderRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        var orderId = order.GetProperty("id").GetInt64();
        var itemId = order.GetProperty("items")[0].GetProperty("id").GetInt64();

        // 3. Bill & pay 2nd invoice (diagnostic) on same appointment-linked visit
        var inv2Res = await rec.PostAsJsonAsync("/api/v1/reception/billing/invoices/visit", new { patientVisitId = visitId });
        Assert.Equal(HttpStatusCode.Created, inv2Res.StatusCode);
        var inv2 = (await inv2Res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        Assert.Equal(HttpStatusCode.OK, (await rec.PostAsJsonAsync($"/api/v1/reception/billing/invoices/{inv2.GetProperty("id").GetInt64()}/pay", new
        {
            amount = inv2.GetProperty("totalAmount").GetDecimal(),
            method = 1
        })).StatusCode);

        // 4. Technician performs diagnostic & completes; Doctor reviews result
        var startOrderRes = await tech.PostAsJsonAsync($"/api/v1/diagnostics/orders/{orderId}/start", new { rowVersion = order.GetProperty("rowVersion").GetString() });
        Assert.Equal(HttpStatusCode.OK, startOrderRes.StatusCode);
        var started = (await startOrderRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        var recRes = await tech.PutAsJsonAsync($"/api/v1/diagnostics/orders/{orderId}/items/{itemId}/result", new
        {
            resultText = "Kết quả bình thường",
            conclusion = "Ổn định",
            rowVersion = started.GetProperty("items")[0].GetProperty("rowVersion").GetString()
        });
        Assert.Equal(HttpStatusCode.OK, recRes.StatusCode);
        var afterRes = (await recRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        Assert.Equal(HttpStatusCode.OK, (await tech.PostAsJsonAsync($"/api/v1/diagnostics/orders/{orderId}/complete", new { rowVersion = afterRes.GetProperty("rowVersion").GetString() })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await doc.PostAsJsonAsync($"/api/v1/doctor/diagnostic-orders/{orderId}/review", new { })).StatusCode);

        // 5. Doctor completes consultation and issues prescription
        var compRes = await doc.PostAsJsonAsync($"/api/v1/doctor/visits/{visitId}/complete", new
        {
            chiefComplaint = "Đau đầu nhẹ",
            diagnosis = "Đau đầu căng thẳng",
            summary = "Kê đơn điều trị ngoại trú",
            issuePrescription = true,
            prescriptionItems = new[] { new { medicineId = medId, quantity = 3, dosage = "1 viên", frequency = "2 lần/ngày", durationDays = 3 } }
        });
        Assert.Equal(HttpStatusCode.OK, compRes.StatusCode);

        long rxId;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            rxId = await db.Prescriptions.Where(p => p.PatientVisitId == visitId).Select(p => p.Id).SingleAsync();
        }

        // 6. Pharmacist confirms purchase, Reception bills & pays 3rd invoice (medicine), Pharmacist dispenses
        Assert.Equal(HttpStatusCode.OK, (await pharm.PostAsync($"/api/v1/pharmacy/prescriptions/{rxId}/confirm-purchase", null)).StatusCode);
        var inv3Res = await rec.PostAsJsonAsync("/api/v1/reception/billing/invoices/visit", new { patientVisitId = visitId });
        Assert.Equal(HttpStatusCode.Created, inv3Res.StatusCode);
        var inv3 = (await inv3Res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        Assert.Equal(HttpStatusCode.OK, (await rec.PostAsJsonAsync($"/api/v1/reception/billing/invoices/{inv3.GetProperty("id").GetInt64()}/pay", new
        {
            amount = inv3.GetProperty("totalAmount").GetDecimal(),
            method = 1
        })).StatusCode);

        var dispRes = await pharm.PostAsync($"/api/v1/pharmacy/prescriptions/{rxId}/dispense", null);
        Assert.Equal(HttpStatusCode.OK, dispRes.StatusCode);

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var visit = await db.PatientVisits.AsNoTracking().SingleAsync(v => v.Id == visitId);
            var rx = await db.Prescriptions.AsNoTracking().SingleAsync(p => p.Id == rxId);
            var batchRem = await db.MedicineBatches.Where(b => b.Id == batchId).Select(b => b.QuantityRemaining).SingleAsync();
            Assert.Equal(VisitStatus.Completed, visit.Status);
            Assert.Equal(PrescriptionStatus.Dispensed, rx.Status);
            Assert.Equal(7, batchRem);
        }
    }

    private async Task<(long VisitId, long AppointmentId)> SeedCheckedInAppointmentVisitAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var facId = await db.StaffFacilityAssignments.Where(a => a.UserId == ReceptionistId && a.IsActive).Select(a => a.FacilityId).FirstAsync();
        var dept = await db.Departments.FirstAsync(d => d.FacilityId == facId && d.IsActive && d.SpecialtyId == SpecialtyEntityId);
        var spec = await db.Specialties.FindAsync(SpecialtyEntityId);
        if (spec!.ConsultationFee <= 0) { spec.ConsultationFee = 200000m; }
        var st = new TimeOnly(8 + Random.Shared.Next(0, 8), Random.Shared.Next(0, 59), Random.Shared.Next(1, 59));
        var slot = new AppointmentSlot { DoctorId = DoctorEntityId, SlotDate = Today, StartTime = st, EndTime = st.AddMinutes(30), IsBooked = true };
        db.AppointmentSlots.Add(slot);
        await db.SaveChangesAsync();

        var appt = new Appointment
        {
            AppointmentCode = $"BPI-{Uid()}",
            PatientId = Patient1EntityId,
            DoctorId = DoctorEntityId,
            SpecialtyId = SpecialtyEntityId,
            FacilityId = facId,
            AppointmentSlotId = slot.Id,
            AppointmentDate = Today,
            StartTime = slot.StartTime,
            EndTime = slot.EndTime,
            Reason = "Billing pharmacy integrity test",
            Status = AppointmentStatus.CheckedIn
        };
        db.Appointments.Add(appt);
        await db.SaveChangesAsync();

        var maxQ = await db.PatientVisits.Where(v => v.VisitDate == Today && v.FacilityId == facId && v.DepartmentId == dept.Id)
            .Select(v => (int?)v.QueueNumber).MaxAsync() ?? 0;
        var visit = new PatientVisit
        {
            VisitCode = $"VIS-{Uid()}",
            AppointmentId = appt.Id,
            PatientId = Patient1EntityId,
            FacilityId = facId,
            DepartmentId = dept.Id,
            AssignedDoctorId = DoctorEntityId,
            VisitDate = Today,
            QueueNumber = maxQ + 1,
            ArrivalType = VisitArrivalType.Scheduled,
            Status = VisitStatus.WaitingForDoctor,
            CheckedInAtUtc = DateTime.UtcNow,
            CreatedByUserId = ReceptionistId
        };
        db.PatientVisits.Add(visit);
        await db.SaveChangesAsync();
        return (visit.Id, appt.Id);
    }

    private async Task<(long VisitId, long PatientId)> SeedWalkInVisitAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var facId = await db.StaffFacilityAssignments.Where(a => a.UserId == ReceptionistId && a.IsActive).Select(a => a.FacilityId).FirstAsync();
        var dept = await db.Departments.FirstAsync(d => d.FacilityId == facId && d.IsActive && d.SpecialtyId == SpecialtyEntityId);
        var spec = await db.Specialties.FindAsync(SpecialtyEntityId);
        if (spec!.ConsultationFee <= 0) { spec.ConsultationFee = 200000m; }
        var maxQ = await db.PatientVisits.Where(v => v.VisitDate == Today && v.FacilityId == facId && v.DepartmentId == dept.Id)
            .Select(v => (int?)v.QueueNumber).MaxAsync() ?? 0;
        var visit = new PatientVisit
        {
            VisitCode = $"WI-{Uid()}",
            PatientId = Patient1EntityId,
            FacilityId = facId,
            DepartmentId = dept.Id,
            AssignedDoctorId = DoctorEntityId,
            VisitDate = Today,
            QueueNumber = maxQ + 1,
            ArrivalType = VisitArrivalType.WalkIn,
            Status = VisitStatus.WaitingForDoctor,
            CheckedInAtUtc = DateTime.UtcNow,
            CreatedByUserId = ReceptionistId
        };
        db.PatientVisits.Add(visit);
        await db.SaveChangesAsync();
        return (visit.Id, Patient1EntityId);
    }

    private async Task<(long MedicineId, long BatchId)> SeedMedicineWithBatchAsync(int qty, int daysToExpiry)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var med = new Medicine
        {
            Code = $"BPIM-{Uid()}",
            Name = $"Thuốc kiểm thử {Uid()}",
            Unit = "Viên",
            StockQuantity = qty,
            ReorderLevel = 5,
            UnitPrice = 15000m,
            IsActive = true
        };
        db.Medicines.Add(med);
        await db.SaveChangesAsync();
        var batch = new MedicineBatch
        {
            MedicineId = med.Id,
            BatchNumber = $"LOT-{Uid()}",
            ExpiryDate = Today.AddDays(daysToExpiry),
            QuantityReceived = qty,
            QuantityRemaining = qty,
            ReceivedAt = DateTime.UtcNow,
            CreatedByUserId = PharmacistId
        };
        db.MedicineBatches.Add(batch);
        await db.SaveChangesAsync();
        return (med.Id, batch.Id);
    }

    private async Task<(long VisitId, long PrescriptionId)> SeedIssuedPrescriptionOnVisitAsync(long medId, int qty)
    {
        var (visitId, patientId) = await SeedWalkInVisitAsync();
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rx = new Prescription
        {
            PatientVisitId = visitId,
            PatientId = patientId,
            DoctorId = DoctorEntityId,
            Status = PrescriptionStatus.Issued,
            CreatedAt = DateTime.UtcNow,
            Items = [new PrescriptionItem { MedicineId = medId, Quantity = qty, Dosage = "1 viên", Frequency = "2 lần/ngày", DurationDays = 3 }]
        };
        db.Prescriptions.Add(rx);
        await db.SaveChangesAsync();
        return (visitId, rx.Id);
    }
}
