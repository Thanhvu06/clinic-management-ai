namespace ClinicManagement.Application.AI.Tools;

/// <summary>
/// Server-owned read-only tools for the authenticated workspaces. These tools
/// intentionally have no write equivalent in Phase 2; operational writes still
/// go through the existing domain endpoints and explicit human confirmation.
/// </summary>
public static class AiRoleToolCatalog
{
    private static readonly IReadOnlyList<AiToolArgumentDefinition> DoctorResourceSchema = new[]
    {
        Arg("appointmentId", AiToolArgumentType.Integer, serverBound: true),
        Arg("visitId", AiToolArgumentType.Integer, serverBound: true)
    };

    private static readonly AiToolResourceBinding DoctorResourceBinding = new()
    {
        ServerBoundArgumentNames = new[] { "visitId", "appointmentId" },
        RequiresCurrentResource = true
    };

    public static IReadOnlyList<AiToolDefinition> DeterministicReadDefinitions { get; } = new[]
    {
        RoleToolWithSchema("doctor.patient_allergies", "Xem dị ứng đã ghi nhận của bệnh nhân được phân công", AiActorRole.Doctor, AiActorCapability.ReadDoctorWorkspace,
            StaffLookupArguments(Arg("patient", AiToolArgumentType.String, required: true))),
        RoleToolWithSchema("doctor.case_reason", "Xem lý do khám và chẩn đoán của ca được phân công", AiActorRole.Doctor, AiActorCapability.ReadDoctorWorkspace,
            StaffLookupArguments()),
        RoleToolWithSchema("admin.list_leaves_by_date", "Liệt kê nghỉ phép đã duyệt hoặc đang chờ trong kỳ", AiActorRole.Admin, AiActorCapability.ReadAdminMetrics, StaffLookupArguments()),
        RoleToolWithSchema("admin.department_occupancy", "Xếp hạng chuyên khoa theo lịch hẹn và tỷ lệ lấp khung giờ", AiActorRole.Admin, AiActorCapability.ReadAdminMetrics, StaffLookupArguments()),
        RoleToolWithSchema("admin.count_new_patients", "Đếm hồ sơ bệnh nhân tạo trong kỳ và kỳ liền trước", AiActorRole.Admin, AiActorCapability.ReadAdminMetrics, StaffLookupArguments()),
        RoleToolWithSchema("doctor.list_cases_by_date", "Tra ca khám của bác sĩ theo ngày", AiActorRole.Doctor, AiActorCapability.ReadDoctorWorkspace,
            StaffLookupArguments(Arg("countOnly", AiToolArgumentType.Boolean))),
        RoleToolWithSchema("doctor.find_patient_history", "Tìm các lần khám của bệnh nhân với bác sĩ", AiActorRole.Doctor, AiActorCapability.ReadDoctorWorkspace,
            StaffLookupArguments(Arg("patient", AiToolArgumentType.String, required: true))),
        RoleToolWithSchema("doctor.period_stats", "Thống kê ca khám của chính bác sĩ theo kỳ và so với kỳ liền trước", AiActorRole.Doctor, AiActorCapability.ReadDoctorWorkspace,
            StaffLookupArguments()),
        RoleToolWithSchema("doctor.summarize_open_case", "Tóm tắt hồ sơ ca đang mở", AiActorRole.Doctor, AiActorCapability.ReadDoctorWorkspace,
            DoctorResourceSchema, DoctorResourceBinding),
        RoleToolWithSchema("doctor.summarize_case_by_code", "Tóm tắt ca được phân công theo mã lượt khám, lịch hẹn hoặc bệnh nhân",
            AiActorRole.Doctor, AiActorCapability.ReadDoctorWorkspace, StaffLookupArguments()),
        RoleToolWithSchema("reception.list_appointments_by_date", "Tra lịch hẹn theo ngày và bộ lọc", AiActorRole.Receptionist, AiActorCapability.ReadReceptionWorkspace,
            StaffLookupArguments(Arg("rank", AiToolArgumentType.Boolean), Arg("countOnly", AiToolArgumentType.Boolean))),
        RoleToolWithSchema("reception.find_patient_appointments", "Tra thông tin hành chính và lịch hẹn của bệnh nhân", AiActorRole.Receptionist, AiActorCapability.ReadReceptionWorkspace,
            StaffLookupArguments(Arg("patient", AiToolArgumentType.String, required: true))),
        RoleToolWithSchema("reception.list_available_slots", "Tra giờ khám còn trống", AiActorRole.Receptionist, AiActorCapability.ReadReceptionWorkspace, StaffLookupArguments()),
        RoleToolWithSchema("admin.compare_overview", "Tổng hợp chỉ số và so sánh kỳ trước", AiActorRole.Admin, AiActorCapability.ReadAdminMetrics, StaffLookupArguments()),
        RoleToolWithSchema("admin.count_appointments", "Đếm lịch hẹn theo kỳ (cả ngày tương lai), trạng thái và chuyên khoa", AiActorRole.Admin, AiActorCapability.ReadAdminMetrics,
            StaffLookupArguments(Arg("rank", AiToolArgumentType.Boolean))),
        RoleToolWithSchema("admin.compare_revenue", "So sánh doanh thu và giao dịch giữa hai kỳ", AiActorRole.Admin, AiActorCapability.ReadAdminMetrics, StaffLookupArguments()),
        RoleToolWithSchema("admin.list_open_visits", "Đếm và liệt kê lượt khám đang mở theo kỳ", AiActorRole.Admin, AiActorCapability.ReadAdminMetrics, StaffLookupArguments()),
        RoleToolWithSchema("admin.revenue_by_department", "Tổng hợp doanh thu theo kỳ và khoa", AiActorRole.Admin, AiActorCapability.ReadAdminMetrics,
            StaffLookupArguments(Arg("byDepartment", AiToolArgumentType.Boolean))),
        RoleToolWithSchema("admin.analyze_no_shows", "Tổng hợp vắng mặt theo chuyên khoa và giờ", AiActorRole.Admin, AiActorCapability.ReadAdminMetrics, StaffLookupArguments()),
        RoleToolWithSchema("admin.unanswered_questions", "Nhóm câu hỏi trợ lý chưa trả lời được trong kỳ (đã che dữ liệu cá nhân)", AiActorRole.Admin, AiActorCapability.ReadAdminMetrics, StaffLookupArguments()),
        RoleToolWithSchema("admin.operational_suggestions", "Gợi ý vận hành theo quy tắc từ số liệu trong kỳ", AiActorRole.Admin, AiActorCapability.ReadAdminMetrics, StaffLookupArguments()),
        RoleToolWithSchema("reception.search_patients", "Tìm bệnh nhân theo tên, số điện thoại hoặc mã bệnh án trong cơ sở được phân quyền", AiActorRole.Receptionist, AiActorCapability.ReadReceptionWorkspace,
            new[] { Arg("query", AiToolArgumentType.String, required: true) }),
        RoleTool("doctor.get_next_patient", "Xem đúng bệnh nhân tiếp theo trên bàn làm việc bác sĩ", AiActorRole.Doctor, AiActorCapability.ReadDoctorWorkspace),
        RoleTool("reception.get_pending_change_requests", "Đọc yêu cầu đổi/hủy lịch đang chờ theo phạm vi của màn hình xử lý yêu cầu", AiActorRole.Receptionist, AiActorCapability.ReadReceptionWorkspace),
        RoleTool("reception.get_unpaid_invoices", "Đọc hóa đơn chưa thanh toán theo phạm vi BillingService", AiActorRole.Receptionist, AiActorCapability.ReadReceptionWorkspace),
        RoleToolWithSchema("technician.get_service_guidance", "Đọc hướng dẫn chuẩn bị và loại bệnh phẩm đã cấu hình của dịch vụ", AiActorRole.DiagnosticTechnician, AiActorCapability.ReadDiagnosticWorkspace,
            new[] { Arg("query", AiToolArgumentType.String, required: true) }),
        RoleToolWithSchema("pharmacist.get_medicine_stock", "Tra tồn khả dụng của thuốc theo tên/mã, không tính lô hết hạn", AiActorRole.Pharmacist, AiActorCapability.ReadPharmacyWorkspace,
            new[] { Arg("query", AiToolArgumentType.String, required: true) }),
        RoleToolWithSchema("pharmacist.get_medicine_batches", "Đọc lô sắp hết hạn hoặc hết hạn từ service lô thuốc", AiActorRole.Pharmacist, AiActorCapability.ReadPharmacyWorkspace,
            new[] { Arg("status", AiToolArgumentType.String, required: true) }),
        RoleToolWithSchema("admin.get_revenue_report", "Đọc doanh thu và giao dịch thành công cùng nguồn/phạm vi Báo cáo doanh thu; period: today, yesterday, this_week, this_month, last_month, last_N_days (1–366), range:yyyy-MM-dd:yyyy-MM-dd", AiActorRole.Admin, AiActorCapability.ReadAdminMetrics,
            new[] { Arg("period", AiToolArgumentType.String, required: true) }),
        RoleTool("admin.get_active_doctors", "Đếm và liệt kê bác sĩ đang hoạt động", AiActorRole.Admin, AiActorCapability.ReadAdminMetrics),
        RoleTool("admin.get_pending_leave_requests", "Đọc danh sách nghỉ phép đang chờ từ service quản trị nghỉ phép", AiActorRole.Admin, AiActorCapability.ReadAdminMetrics),
    };

    private static AiToolArgumentDefinition[] StaffLookupArguments(params AiToolArgumentDefinition[] additional) =>
        [Arg("query", AiToolArgumentType.String, required: true), Arg("page", AiToolArgumentType.Integer), .. additional];

    public static IReadOnlyList<AiToolDefinition> Definitions { get; } = new[]
    {
        RoleToolWithSchema("admin.get_revenue_summary", "Đọc doanh thu và giao dịch thành công cùng nguồn/phạm vi Báo cáo doanh thu; period: today, yesterday, last_7_days, this_month, last_month", AiActorRole.Admin, AiActorCapability.ReadAdminMetrics,
            new[] { Arg("period", AiToolArgumentType.String, required: true) }),
        RoleTool("reception.get_pending_payments", "Xem tối đa 50 hóa đơn chưa thanh toán của cơ sở được phân quyền", AiActorRole.Receptionist, AiActorCapability.ReadReceptionWorkspace),
        RoleTool("doctor.get_my_appointments_today", "Xem lịch hẹn hôm nay chưa hủy/hoàn tất của chính bác sĩ tại cơ sở được phân quyền", AiActorRole.Doctor, AiActorCapability.ReadDoctorWorkspace),
        RoleTool("technician.get_completed_today", "Xem chỉ định hoàn tất hôm nay trong phạm vi cơ sở của màn hình cận lâm sàng", AiActorRole.DiagnosticTechnician, AiActorCapability.ReadDiagnosticWorkspace),
        RoleTool("pharmacist.get_low_stock", "Xem tối đa 100 thuốc hoạt động có tồn kho không vượt mức đặt lại; tồn kho toàn hệ thống, chưa tách theo cơ sở", AiActorRole.Pharmacist, AiActorCapability.ReadPharmacyWorkspace),
        RoleTool("reception.get_today_appointments", "Xem lịch hẹn trong ngày của cơ sở được phân quyền", AiActorRole.Receptionist, AiActorCapability.ReadReceptionWorkspace),
        RoleTool("reception.get_upcoming_appointments", "Xem tối đa 100 lịch hẹn còn giữ chỗ từ ngày mai đến hết 7 ngày tới của cơ sở được phân quyền", AiActorRole.Receptionist, AiActorCapability.ReadReceptionWorkspace),
        RoleTool("reception.get_queue", "Xem hàng đợi tiếp nhận của cơ sở được phân quyền", AiActorRole.Receptionist, AiActorCapability.ReadReceptionWorkspace),
        RoleToolWithSchema("reception.lookup_appointment", "Tra cứu lịch hẹn bằng mã đối soát", AiActorRole.Receptionist, AiActorCapability.ReadReceptionWorkspace,
            new[] { Arg("appointmentCode", AiToolArgumentType.String, required: true) }),
        RoleTool("doctor.get_my_queue", "Xem hàng đợi bệnh nhân được phân công", AiActorRole.Doctor, AiActorCapability.ReadDoctorWorkspace),
        RoleToolWithSchema("doctor.get_patient_summary", "Xem tóm tắt bệnh nhân trong encounter được phân công", AiActorRole.Doctor, AiActorCapability.ReadDoctorWorkspace,
            DoctorResourceSchema, DoctorResourceBinding),
        RoleToolWithSchema("doctor.get_diagnostic_orders", "Xem chỉ định cận lâm sàng của ca được phân công", AiActorRole.Doctor, AiActorCapability.ReadDoctorWorkspace,
            DoctorResourceSchema, DoctorResourceBinding),
        RoleToolWithSchema("doctor.get_prescription_status", "Xem trạng thái đơn thuốc của ca được phân công", AiActorRole.Doctor, AiActorCapability.ReadDoctorWorkspace,
            DoctorResourceSchema, DoctorResourceBinding),
        RoleTool("technician.get_worklist", "Xem danh sách chỉ định cận lâm sàng được phân công", AiActorRole.DiagnosticTechnician, AiActorCapability.ReadDiagnosticWorkspace),
        RoleTool("pharmacist.get_prescription_queue", "Xem đơn thuốc đủ điều kiện xử lý", AiActorRole.Pharmacist, AiActorCapability.ReadPharmacyWorkspace),
        RoleToolWithSchema("pharmacist.get_prescription_payment_status", "Đối chiếu thanh toán theo từng dòng của đơn thuốc đang mở", AiActorRole.Pharmacist, AiActorCapability.ReadPharmacyWorkspace,
            new[] { Arg("prescriptionId", AiToolArgumentType.Integer, serverBound: true) },
            new AiToolResourceBinding { ServerBoundArgumentNames = new[] { "prescriptionId" }, RequiresCurrentResource = true }),
        RoleTool("pharmacist.get_inventory_status", "Xem tồn kho toàn hệ thống (mô hình hiện tại chưa phân tách theo cơ sở; vẫn yêu cầu phân công Pharmacist hợp lệ)", AiActorRole.Pharmacist, AiActorCapability.ReadPharmacyWorkspace),
        RoleTool("admin.get_dashboard_metrics", "Xem chỉ số tổng hợp không chứa dữ liệu lâm sàng", AiActorRole.Admin, AiActorCapability.ReadAdminMetrics),
        RoleTool("admin.get_ai_health", "Xem chỉ số hoạt động AI đã được khử định danh", AiActorRole.Admin, AiActorCapability.ReadAdminMetrics),
        RoleToolWithSchema("clinic.search_knowledge", "Tra cứu kiến thức phòng khám đã được phê duyệt và có nguồn", AiActorRole.Patient, AiActorCapability.ReadClinicCatalog,
            new[]
            {
                Arg("entity", AiToolArgumentType.String), Arg("query", AiToolArgumentType.String, required: true),
                Arg("specialtyQuery", AiToolArgumentType.String), Arg("facilityQuery", AiToolArgumentType.String),
                Arg("limit", AiToolArgumentType.Integer)
            },
            AiToolResourceBinding.None,
            AiActorRole.Receptionist, AiActorRole.Doctor, AiActorRole.DiagnosticTechnician, AiActorRole.Pharmacist, AiActorRole.Admin)
    };

    private static AiToolDefinition RoleTool(string name, string description, AiActorRole role, AiActorCapability capability, params AiActorRole[] additionalRoles) => new()
    {
        Name = name,
        Version = "1.0",
        Description = description,
        AccessMode = AiToolAccessMode.RoleRestricted,
        RiskLevel = AiToolRiskLevel.Low,
        Confirmation = AiToolConfirmationRequirement.None,
        AllowedRoles = new HashSet<AiActorRole>(new[] { role }.Concat(additionalRoles)),
        Capabilities = new HashSet<AiActorCapability> { capability },
        DataSources = new[] { new AiToolDataSource("ClinicCare domain database", "database") }
    };

    private static AiToolDefinition RoleToolWithSchema(
        string name,
        string description,
        AiActorRole role,
        AiActorCapability capability,
        IReadOnlyList<AiToolArgumentDefinition> schema,
        AiToolResourceBinding? binding = null,
        params AiActorRole[] additionalRoles) => new()
    {
        Name = name,
        Version = "1.0",
        Description = description,
        AccessMode = AiToolAccessMode.RoleRestricted,
        RiskLevel = AiToolRiskLevel.Low,
        Confirmation = AiToolConfirmationRequirement.None,
        AllowedRoles = new HashSet<AiActorRole>(new[] { role }.Concat(additionalRoles)),
        Capabilities = new HashSet<AiActorCapability> { capability },
        DataSources = new[] { new AiToolDataSource("ClinicCare domain database", "database") },
        ArgumentSchema = schema,
        ResourceBinding = binding ?? AiToolResourceBinding.None
    };

    private static AiToolArgumentDefinition Arg(string name, AiToolArgumentType type, bool required = false, bool serverBound = false) =>
        new(name, type, required, serverBound);

}
