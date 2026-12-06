import { BrowserRouter as Router, Routes, Route } from 'react-router-dom';
import { AuthProvider } from './auth/AuthContext';
import { MainLayout } from './layouts/MainLayout';
import { PublicLayout } from './layouts/PublicLayout';
import { PublicRoute, ProtectedRoute, RoleRoute } from './routes/guards';
import { Login } from './pages/Login';
import { Register } from './pages/Register';
import { AdminDashboard, ForbiddenPage, NotFoundPage } from './pages/Dashboards';
import { PublicLanding } from './pages/public/PublicLanding';
import { MedicineDetail } from './pages/public/MedicineDetail';
import { MedicinePrices } from './pages/public/MedicinePrices';
import { SpecialtiesList } from './pages/public/SpecialtiesList';
import { SpecialtyDetail } from './pages/public/SpecialtyDetail';
import { DoctorsList } from './pages/public/DoctorsList';
import { DoctorDetail } from './pages/public/DoctorDetail';
import { HealthPackagesList } from './pages/public/HealthPackagesList';
import { HealthPackageDetail } from './pages/public/HealthPackageDetail';
import { LocationsList } from './pages/public/LocationsList';
import { SearchResults } from './pages/public/SearchResults';
import { BookAppointment } from './pages/patient/BookAppointment';
import { PackageRegistration } from './pages/patient/PackageRegistration';
import { PatientPackageRegistrations } from './pages/patient/PatientPackageRegistrations';
import { PatientAppointments } from './pages/patient/PatientAppointments';
import { PatientProfile } from './pages/patient/PatientProfile';
import { PatientRevisit } from './pages/patient/PatientRevisit';
import { PatientPrescriptions } from './pages/patient/PatientPrescriptions';
import { PatientInvoices } from './pages/patient/PatientInvoices';
import { ChatConsultationRedirect, ChatRouteHistory } from './components/chat/ChatConsultationRedirect';
import { ReceptionAppointments } from './pages/reception/ReceptionAppointments';
import { ReceptionPackageRegistrations } from './pages/reception/ReceptionPackageRegistrations';
import { ReceptionChangeRequests } from './pages/reception/ReceptionChangeRequests';
import { ReceptionBilling } from './pages/reception/ReceptionBilling';
import { WalkInPatientRegistration } from './pages/reception/WalkInPatientRegistration';
import { ReceptionWorkspace } from './pages/reception/ReceptionWorkspace';
import { DoctorDashboard } from './pages/doctor/DoctorDashboard';
import { DoctorQueue } from './pages/doctor/DoctorQueue';
import { DoctorSchedule } from './pages/doctor/DoctorSchedule';
import { DoctorAppointments } from './pages/doctor/DoctorAppointments';
import { DoctorAppointmentDetail } from './pages/doctor/DoctorAppointmentDetail';
import { DoctorExaminationPage } from './pages/doctor/DoctorExaminationPage';
import { DoctorLeaveRequests } from './pages/doctor/DoctorLeaveRequests';
import { AdminUsers } from './pages/admin/AdminUsers';
import { AdminSpecialties } from './pages/admin/AdminSpecialties';
import { AdminDoctors } from './pages/admin/AdminDoctors';
import { AdminLeaves } from './pages/admin/AdminLeaves';
import { AdminWorkSchedules } from './pages/admin/AdminWorkSchedules';
import { AdminHealthPackages } from './pages/admin/AdminHealthPackages';
import { AdminMedicines } from './pages/admin/AdminMedicines';
import { AdminAuditLogs } from './pages/admin/AdminAuditLogs';
import { AdminAiUnanswered } from './pages/admin/AdminAiUnanswered';
import { AdminBilling } from './pages/admin/AdminBilling';
import { AdminFacilities } from './pages/admin/AdminFacilities';
import { PharmacyDashboard } from './pages/pharmacy/PharmacyDashboard';
import { PharmacyPrescriptions } from './pages/pharmacy/PharmacyPrescriptions';
import { PharmacyInventory } from './pages/pharmacy/PharmacyInventory';
import { PharmacyBatches } from './pages/pharmacy/PharmacyBatches';
import { NotificationsPage } from './pages/common/NotificationsPage';
import { DiagnosticOrderPrint } from './pages/doctor/DiagnosticOrderPrint';
import { TechnicianDashboard } from './pages/technician/TechnicianDashboard';
import { TechnicianOrderDetail } from './pages/technician/TechnicianOrderDetail';
import { SpecimenLabelPrint } from './pages/technician/SpecimenLabelPrint';
import { VerificationQueueRoute } from './layouts/VerificationQueueRoute';
import { DiagnosticResultPrint } from './pages/common/DiagnosticResultPrint';
import { LabSupervisorDashboard } from './pages/lab/LabSupervisorDashboard';
import { LabTurnaroundRoute } from './pages/lab/LabTurnaroundRoute';
import { DiagnosticVerificationReview, VerificationResultPrint } from './pages/common/DiagnosticVerificationReview';
import { DoctorDiagnosticVerification } from './pages/doctor/DoctorDiagnosticVerification';
import { PatientDiagnosticResults } from './pages/patient/PatientDiagnosticResults';
import { ChatProvider } from './contexts/ChatContext';
import { DialogProvider } from './contexts/DialogContext';
import { PatientChatBoundary } from './layouts/PatientChatBoundary';
import { Forbidden } from './pages/Forbidden';

function App() {
    return (
        <DialogProvider>
            <AuthProvider>
                <ChatProvider>
                    <Router>
                        <ChatRouteHistory>
                        <PatientChatBoundary />
                        <Routes>
                            {/* Public Website Layout (No Sidebar) */}
                            <Route element={<PublicLayout />}>
                                <Route path="/" element={<PublicLanding />} />
                                <Route path="/medicines" element={<MedicinePrices />} />
                                <Route path="/medicines/:id" element={<MedicineDetail />} />
                                <Route path="/specialties" element={<SpecialtiesList />} />
                                <Route path="/specialties/:id" element={<SpecialtyDetail />} />
                                <Route path="/doctors" element={<DoctorsList />} />
                                <Route path="/doctors/:id" element={<DoctorDetail />} />
                                <Route path="/health-packages" element={<HealthPackagesList />} />
                                <Route path="/health-packages/:id" element={<HealthPackageDetail />} />
                                <Route path="/locations" element={<LocationsList />} />
                                <Route path="/search" element={<SearchResults />} />
                                <Route path="/patient/ai-consultation" element={<ChatConsultationRedirect />} />
                                
                                <Route element={<PublicRoute />}>
                                    <Route path="/login" element={<Login />} />
                                    <Route path="/register" element={<Register />} />
                                </Route>
                                
                                <Route path="/forbidden" element={<Forbidden />} />
                                <Route path="/403" element={<Forbidden />} />

                                {/* Patient Protected Routes (Still in Public Layout) */}
                                <Route element={<ProtectedRoute />}>
                                    <Route element={<RoleRoute roles={['Patient']} />}>
                                        <Route path="/patient" element={<PatientProfile />} />
                                        <Route path="/patient/profile" element={<PatientProfile />} />
                                        <Route path="/patient/book" element={<BookAppointment />} />
                                        <Route path="/patient/health-packages/:id/register" element={<PackageRegistration />} />
                                        <Route path="/patient/health-package-registrations" element={<PatientPackageRegistrations />} />
                                        <Route path="/patient/appointments" element={<PatientAppointments />} />
                                        <Route path="/patient/revisit" element={<PatientRevisit />} />
                                        <Route path="/patient/prescriptions" element={<PatientPrescriptions />} />
                                        <Route path="/patient/diagnostic-results" element={<PatientDiagnosticResults />} />
                                        <Route path="/patient/invoices" element={<PatientInvoices />} />
                                        <Route path="/patient/notifications" element={<NotificationsPage />} />
                                    </Route>
                                </Route>
                            </Route>

                            {/* Staff Dashboard Layout (With Sidebar) */}
                            <Route element={<ProtectedRoute />}>
                                <Route element={<MainLayout />}>
                                    <Route path="/notifications" element={<NotificationsPage />} />
                                    {/* Receptionist Routes */}
                                    <Route element={<RoleRoute roles={['Receptionist']} />}>
                                        <Route path="/reception" element={<ReceptionWorkspace />} />
                                        <Route path="/reception/walk-in" element={<WalkInPatientRegistration />} />
                                        <Route path="/reception/appointments" element={<ReceptionAppointments />} />
                                        <Route path="/reception/package-registrations" element={<ReceptionPackageRegistrations />} />
                                        <Route path="/reception/billing" element={<ReceptionBilling />} />
                                    </Route>

                                    <Route element={<RoleRoute roles={['Receptionist', 'Admin']} />}>
                                        <Route path="/reception/change-requests" element={<ReceptionChangeRequests />} />
                                    </Route>

                                    {/* Doctor Routes */}
                                    <Route element={<RoleRoute roles={['Doctor']} />}>
                                        <Route path="/doctor" element={<DoctorDashboard />} />
                                        <Route path="/doctor/queue" element={<DoctorQueue />} />
                                        <Route path="/doctor/schedule" element={<DoctorSchedule />} />
                                        <Route path="/doctor/appointments" element={<DoctorAppointments />} />
                                        <Route path="/doctor/appointments/:id" element={<DoctorAppointmentDetail />} />
                                        <Route path="/doctor/appointments/:id/examination" element={<DoctorExaminationPage />} />
                                        <Route path="/doctor/visits/:visitId/examination" element={<DoctorExaminationPage />} />
                                        <Route path="/doctor/diagnostic-orders/:id/print" element={<DiagnosticOrderPrint />} />
                                        <Route path="/doctor/diagnostic-orders/:id/result-print" element={<DiagnosticResultPrint actor="doctor" />} />
                                        <Route path="/doctor/diagnostic-verification" element={<DoctorDiagnosticVerification />} />
                                        <Route path="/doctor/diagnostic-verification/:id" element={<DiagnosticVerificationReview />} />
                                        <Route path="/doctor/leave-requests" element={<DoctorLeaveRequests />} />
                                    </Route>

                                    {/* Admin Routes */}
                                    <Route element={<RoleRoute roles={['Admin']} />}>
                                        <Route path="/admin" element={<AdminDashboard />} />
                                        <Route path="/admin/facilities" element={<AdminFacilities />} />
                                        <Route path="/admin/billing" element={<AdminBilling />} />
                                        <Route path="/admin/accounts" element={<AdminUsers />} />
                                        <Route path="/admin/specialties" element={<AdminSpecialties />} />
                                        <Route path="/admin/doctors" element={<AdminDoctors />} />
                                        <Route path="/admin/packages" element={<AdminHealthPackages />} />
                                        <Route path="/admin/medicines" element={<AdminMedicines />} />
                                        <Route path="/admin/leaves" element={<AdminLeaves />} />
                                        <Route path="/admin/work-schedules" element={<AdminWorkSchedules />} />
                                        <Route path="/admin/audit-logs" element={<AdminAuditLogs />} />
                                        <Route path="/admin/ai-unanswered" element={<AdminAiUnanswered />} />
                                    </Route>
                                    
                                    {/* Pharmacist Routes */}
                                    <Route element={<RoleRoute roles={['Pharmacist', 'Admin']} />}>
                                        <Route path="/pharmacy/batches" element={<PharmacyBatches />} />
                                    </Route>
                                    <Route element={<RoleRoute roles={['Pharmacist']} />}>
                                        <Route path="/pharmacy" element={<PharmacyDashboard />} />
                                        <Route path="/pharmacy/prescriptions" element={<PharmacyPrescriptions />} />
                                        <Route path="/pharmacy/medicines" element={<AdminMedicines />} />
                                        <Route path="/pharmacy/inventory" element={<PharmacyInventory />} />
                                    </Route>

                                    {/* Diagnostic Technician Routes */}
                                    <Route element={<RoleRoute roles={['LabSupervisor']} />}>
                                        <Route path="/lab" element={<LabSupervisorDashboard />} />
                                        <Route path="/lab/orders/:id" element={<DiagnosticVerificationReview />} />
                                    </Route>
                                    <Route element={<RoleRoute roles={['LabSupervisor', 'Admin']} />}>
                                        <Route path="/lab/tat" element={<LabTurnaroundRoute />} />
                                    </Route>
                                    <Route element={<RoleRoute roles={['LabSupervisor', 'DiagnosticTechnician', 'Doctor']} />}>
                                        <Route path="/diagnostic-verification/orders/:id/result-print" element={<VerificationResultPrint />} />
                                    </Route>
                                    <Route element={<RoleRoute roles={['LabSupervisor', 'DiagnosticTechnician']} />}><Route path="/diagnostics/verification" element={<VerificationQueueRoute />} /></Route>
                                    <Route element={<RoleRoute roles={['DiagnosticTechnician']} />}>
                                        <Route path="/diagnostics" element={<TechnicianDashboard />} />
                                        <Route path="/diagnostics/orders/:id" element={<TechnicianOrderDetail />} />
                                        <Route path="/diagnostics/orders/:id/labels" element={<SpecimenLabelPrint />} />
                                        <Route path="/diagnostics/orders/:id/result-print" element={<DiagnosticResultPrint />} />
                                    </Route>
                                </Route>
                            </Route>

                            <Route path="/403" element={<ForbiddenPage />} />

                            {/* 404 Not Found */}
                            <Route path="*" element={<NotFoundPage />} />
                        </Routes>
                        </ChatRouteHistory>
                    </Router>
                </ChatProvider>
            </AuthProvider>
        </DialogProvider>
    );
}

export default App;
