import { BrowserRouter as Router, Routes, Route } from 'react-router-dom';
import { AuthProvider } from './auth/AuthContext';
import { PublicLayout } from './layouts/PublicLayout';
import { PublicRoute, ProtectedRoute, RoleRoute } from './routes/guards';
import { ChatConsultationRedirect, ChatRouteHistory } from './components/chat/ChatConsultationRedirect';
import { ChatProvider } from './contexts/ChatContext';
import { DialogProvider } from './contexts/DialogContext';
import { PatientChatBoundary } from './layouts/PatientChatBoundary';
import { lazyPage } from './routes/lazyPage';

const MainLayout = lazyPage(() => import('./layouts/MainLayout').then(m => m.MainLayout), '100vh');
const Login = lazyPage(() => import('./pages/Login').then(m => m.Login));
const Register = lazyPage(() => import('./pages/Register').then(m => m.Register));
const AdminDashboard = lazyPage(() => import('./pages/admin/AdminDashboard').then(m => m.AdminDashboard));
const ForbiddenPage = lazyPage(() => import('./pages/Dashboards').then(m => m.ForbiddenPage));
const NotFoundPage = lazyPage(() => import('./pages/Dashboards').then(m => m.NotFoundPage));
const PublicLanding = lazyPage(() => import('./pages/public/PublicLanding').then(m => m.PublicLanding));
const MedicineDetail = lazyPage(() => import('./pages/public/MedicineDetail').then(m => m.MedicineDetail));
const MedicinePrices = lazyPage(() => import('./pages/public/MedicinePrices').then(m => m.MedicinePrices));
const SpecialtiesList = lazyPage(() => import('./pages/public/SpecialtiesList').then(m => m.SpecialtiesList));
const SpecialtyDetail = lazyPage(() => import('./pages/public/SpecialtyDetail').then(m => m.SpecialtyDetail));
const DoctorsList = lazyPage(() => import('./pages/public/DoctorsList').then(m => m.DoctorsList));
const DoctorDetail = lazyPage(() => import('./pages/public/DoctorDetail').then(m => m.DoctorDetail));
const HealthPackagesList = lazyPage(() => import('./pages/public/HealthPackagesList').then(m => m.HealthPackagesList));
const HealthPackageDetail = lazyPage(() => import('./pages/public/HealthPackageDetail').then(m => m.HealthPackageDetail));
const LocationsList = lazyPage(() => import('./pages/public/LocationsList').then(m => m.LocationsList));
const SearchResults = lazyPage(() => import('./pages/public/SearchResults').then(m => m.SearchResults));
const AboutPage = lazyPage(() => import('./pages/public/AboutPage').then(m => m.AboutPage));
const HealthGuidesList = lazyPage(() => import('./pages/public/guides/HealthGuidesList').then(m => m.HealthGuidesList));
const HealthGuideDetail = lazyPage(() => import('./pages/public/guides/HealthGuideDetail').then(m => m.HealthGuideDetail));
const AssistantPage = lazyPage(() => import('./pages/assistant/AssistantPage').then(m => m.AssistantPage));
const BookAppointment = lazyPage(() => import('./pages/patient/BookAppointment').then(m => m.BookAppointment));
const PackageRegistration = lazyPage(() => import('./pages/patient/PackageRegistration').then(m => m.PackageRegistration));
const PatientPackageRegistrations = lazyPage(() => import('./pages/patient/PatientPackageRegistrations').then(m => m.PatientPackageRegistrations));
const PatientAppointments = lazyPage(() => import('./pages/patient/PatientAppointments').then(m => m.PatientAppointments));
const PatientProfile = lazyPage(() => import('./pages/patient/PatientProfile').then(m => m.PatientProfile));
const PatientRevisit = lazyPage(() => import('./pages/patient/PatientRevisit').then(m => m.PatientRevisit));
const PatientPrescriptions = lazyPage(() => import('./pages/patient/PatientPrescriptions').then(m => m.PatientPrescriptions));
const PatientInvoices = lazyPage(() => import('./pages/patient/PatientInvoices').then(m => m.PatientInvoices));
const ReceptionAppointments = lazyPage(() => import('./pages/reception/ReceptionAppointments').then(m => m.ReceptionAppointments));
const ReceptionPackageRegistrations = lazyPage(() => import('./pages/reception/ReceptionPackageRegistrations').then(m => m.ReceptionPackageRegistrations));
const ReceptionChangeRequests = lazyPage(() => import('./pages/reception/ReceptionChangeRequests').then(m => m.ReceptionChangeRequests));
const ReceptionBilling = lazyPage(() => import('./pages/reception/ReceptionBilling').then(m => m.ReceptionBilling));
const WalkInPatientRegistration = lazyPage(() => import('./pages/reception/WalkInPatientRegistration').then(m => m.WalkInPatientRegistration));
const ReceptionWorkspace = lazyPage(() => import('./pages/reception/ReceptionWorkspace').then(m => m.ReceptionWorkspace));
const DoctorDashboard = lazyPage(() => import('./pages/doctor/DoctorDashboard').then(m => m.DoctorDashboard));
const DoctorQueue = lazyPage(() => import('./pages/doctor/DoctorQueue').then(m => m.DoctorQueue));
const DoctorSchedule = lazyPage(() => import('./pages/doctor/DoctorSchedule').then(m => m.DoctorSchedule));
const DoctorAppointments = lazyPage(() => import('./pages/doctor/DoctorAppointments').then(m => m.DoctorAppointments));
const DoctorAppointmentDetail = lazyPage(() => import('./pages/doctor/DoctorAppointmentDetail').then(m => m.DoctorAppointmentDetail));
const DoctorExaminationPage = lazyPage(() => import('./pages/doctor/DoctorExaminationPage').then(m => m.DoctorExaminationPage));
const DoctorLeaveRequests = lazyPage(() => import('./pages/doctor/DoctorLeaveRequests').then(m => m.DoctorLeaveRequests));
const AdminUsers = lazyPage(() => import('./pages/admin/AdminUsers').then(m => m.AdminUsers));
const AdminSpecialties = lazyPage(() => import('./pages/admin/AdminSpecialties').then(m => m.AdminSpecialties));
const AdminDoctors = lazyPage(() => import('./pages/admin/AdminDoctors').then(m => m.AdminDoctors));
const AdminLeaves = lazyPage(() => import('./pages/admin/AdminLeaves').then(m => m.AdminLeaves));
const AdminWorkSchedules = lazyPage(() => import('./pages/admin/AdminWorkSchedules').then(m => m.AdminWorkSchedules));
const AdminHealthPackages = lazyPage(() => import('./pages/admin/AdminHealthPackages').then(m => m.AdminHealthPackages));
const AdminMedicines = lazyPage(() => import('./pages/admin/AdminMedicines').then(m => m.AdminMedicines));
const AdminAuditLogs = lazyPage(() => import('./pages/admin/AdminAuditLogs').then(m => m.AdminAuditLogs));
const AdminAiUnanswered = lazyPage(() => import('./pages/admin/AdminAiUnanswered').then(m => m.AdminAiUnanswered));
const AdminBilling = lazyPage(() => import('./pages/admin/AdminBilling').then(m => m.AdminBilling));
const AdminFacilities = lazyPage(() => import('./pages/admin/AdminFacilities').then(m => m.AdminFacilities));
const PharmacyDashboard = lazyPage(() => import('./pages/pharmacy/PharmacyDashboard').then(m => m.PharmacyDashboard));
const PharmacyPrescriptions = lazyPage(() => import('./pages/pharmacy/PharmacyPrescriptions').then(m => m.PharmacyPrescriptions));
const PharmacyInventory = lazyPage(() => import('./pages/pharmacy/PharmacyInventory').then(m => m.PharmacyInventory));
const PharmacyBatches = lazyPage(() => import('./pages/pharmacy/PharmacyBatches').then(m => m.PharmacyBatches));
const NotificationsPage = lazyPage(() => import('./pages/common/NotificationsPage').then(m => m.NotificationsPage));
const DiagnosticOrderPrint = lazyPage(() => import('./pages/doctor/DiagnosticOrderPrint').then(m => m.DiagnosticOrderPrint));
const TechnicianDashboard = lazyPage(() => import('./pages/technician/TechnicianDashboard').then(m => m.TechnicianDashboard));
const TechnicianOrderDetail = lazyPage(() => import('./pages/technician/TechnicianOrderDetail').then(m => m.TechnicianOrderDetail));
const SpecimenLabelPrint = lazyPage(() => import('./pages/technician/SpecimenLabelPrint').then(m => m.SpecimenLabelPrint));
const VerificationQueueRoute = lazyPage(() => import('./layouts/VerificationQueueRoute').then(m => m.VerificationQueueRoute));
const DiagnosticResultPrint = lazyPage(() => import('./pages/common/DiagnosticResultPrint').then(m => m.DiagnosticResultPrint));
const LabSupervisorDashboard = lazyPage(() => import('./pages/lab/LabSupervisorDashboard').then(m => m.LabSupervisorDashboard));
const LabTurnaroundRoute = lazyPage(() => import('./pages/lab/LabTurnaroundRoute').then(m => m.LabTurnaroundRoute));
const DiagnosticVerificationReview = lazyPage(() => import('./pages/common/DiagnosticVerificationReview').then(m => m.DiagnosticVerificationReview));
const VerificationResultPrint = lazyPage(() => import('./pages/common/DiagnosticVerificationReview').then(m => m.VerificationResultPrint));
const DoctorDiagnosticVerification = lazyPage(() => import('./pages/doctor/DoctorDiagnosticVerification').then(m => m.DoctorDiagnosticVerification));
const PatientDiagnosticResults = lazyPage(() => import('./pages/patient/PatientDiagnosticResults').then(m => m.PatientDiagnosticResults));
const Forbidden = lazyPage(() => import('./pages/Forbidden').then(m => m.Forbidden));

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
                                <Route path="/gioi-thieu" element={<AboutPage />} />
                                <Route path="/cam-nang" element={<HealthGuidesList />} />
                                <Route path="/cam-nang/:slug" element={<HealthGuideDetail />} />
                                <Route path="/tro-ly" element={<AssistantPage />} />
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
