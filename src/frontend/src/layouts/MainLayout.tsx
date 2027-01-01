import React, { useState } from 'react';
import { Outlet, Link, useNavigate, useLocation } from 'react-router-dom';
import { Layout, Menu } from 'antd';
import type { MenuProps } from 'antd';
import { useAuth } from '../auth/AuthContext';
import styles from './MainLayout.module.css';
import {
    LayoutDashboard, CalendarDays, CalendarCheck,
    History, Users, Stethoscope,
    ShieldPlus, LogOut, Menu as MenuIcon, X, ShieldAlert, Pill, Package, Calendar,
    Receipt, TrendingUp, FlaskConical, Building2, UserPlus, Timer, MessageSquareWarning, KeyRound
} from 'lucide-react';
import type { LucideIcon } from 'lucide-react';
import { NotificationBell } from '../components/common/NotificationBell';
import { WorkRemindersProvider } from '../components/notifications/WorkRemindersProvider';
import { RoleCopilotPanel } from '../components/RoleCopilotPanel';
import { COPILOT_ROLE_CONFIG } from '../components/copilot/copilotConfig';
import { CopilotResourceProvider } from '../components/copilot/copilotResourceContext';
import { layout } from '../theme/tokens';
import { ChangePasswordModal } from '../components/account/ChangePasswordModal';

interface NavEntry {
    to: string;
    icon: LucideIcon;
    label: string;
}

// Thứ tự, nhãn và route theo vai trò giữ nguyên như sidebar cũ.
const NAV_BY_ROLE: Record<string, NavEntry[]> = {
    Doctor: [
        { to: '/doctor', icon: LayoutDashboard, label: 'Bàn làm việc' },
        { to: '/doctor/queue', icon: Users, label: 'Hàng đợi khám' },
        { to: '/doctor/schedule', icon: CalendarCheck, label: 'Lịch trực & ca khám' },
        { to: '/doctor/appointments', icon: CalendarDays, label: 'Danh sách lịch khám' },
        { to: '/doctor/leave-requests', icon: History, label: 'Yêu cầu nghỉ phép' },
    ],
    Receptionist: [
        { to: '/reception', icon: LayoutDashboard, label: 'Bàn làm việc' },
        { to: '/reception/walk-in', icon: UserPlus, label: 'Tiếp nhận người bệnh' },
        { to: '/reception/appointments', icon: CalendarCheck, label: 'Quản lý lịch hẹn' },
        { to: '/reception/package-registrations', icon: Package, label: 'Đăng ký gói khám' },
        { to: '/reception/billing', icon: Receipt, label: 'Thu ngân & hóa đơn' },
        { to: '/reception/change-requests', icon: History, label: 'Yêu cầu đổi/hủy lịch' },
    ],
    Admin: [
        { to: '/admin', icon: LayoutDashboard, label: 'Tổng quan' },
        { to: '/admin/facilities', icon: Building2, label: 'Mạng lưới cơ sở' },
        { to: '/admin/billing', icon: TrendingUp, label: 'Doanh thu & biểu phí' },
        { to: '/lab/tat', icon: Timer, label: 'Báo cáo trả kết quả' },
        { to: '/admin/accounts', icon: ShieldAlert, label: 'Quản lý tài khoản' },
        { to: '/admin/specialties', icon: Stethoscope, label: 'Quản lý chuyên khoa' },
        { to: '/admin/doctors', icon: Users, label: 'Quản lý bác sĩ' },
        { to: '/admin/packages', icon: Package, label: 'Gói khám sức khỏe' },
        { to: '/admin/medicines', icon: Pill, label: 'Danh mục thuốc' },
        { to: '/admin/work-schedules', icon: CalendarCheck, label: 'Lịch trực & khung giờ' },
        { to: '/admin/leaves', icon: CalendarDays, label: 'Duyệt nghỉ phép' },
        { to: '/admin/audit-logs', icon: History, label: 'Nhật ký hệ thống' },
        { to: '/admin/ai-unanswered', icon: MessageSquareWarning, label: 'Câu hỏi chưa trả lời được' },
    ],
    Pharmacist: [
        { to: '/pharmacy', icon: LayoutDashboard, label: 'Bàn làm việc' },
        { to: '/pharmacy/prescriptions', icon: CalendarCheck, label: 'Đơn thuốc chờ cấp' },
        { to: '/pharmacy/medicines', icon: Pill, label: 'Danh mục thuốc' },
        { to: '/pharmacy/inventory', icon: History, label: 'Lịch sử kho' },
        { to: '/pharmacy/batches', icon: Package, label: 'Lô thuốc & hạn dùng' },
    ],
    DiagnosticTechnician: [
        { to: '/diagnostics', icon: FlaskConical, label: 'Hàng đợi chỉ định' },
    ],
    LabSupervisor: [
        { to: '/lab', icon: FlaskConical, label: 'Tổng quan xét nghiệm' },
        { to: '/lab/tat', icon: Timer, label: 'Thời gian trả kết quả' },
    ],
};

// Trang gốc theo vai trò chỉ sáng khi khớp chính xác, không khớp theo tiền tố.
const ROLE_HOME_ROUTES = new Set(['/doctor', '/admin', '/reception', '/pharmacy', '/diagnostics', '/lab']);

const isNavActive = (to: string, pathname: string) =>
    pathname === to || (!ROLE_HOME_ROUTES.has(to) && pathname.startsWith(to));

export const MainLayout: React.FC = () => {
    const { user, logout } = useAuth();
    const navigate = useNavigate();
    const location = useLocation();
    const [isMobileMenuOpen, setIsMobileMenuOpen] = useState(false);
    const [isChangePasswordOpen, setIsChangePasswordOpen] = useState(false);
    const [copilotSlot, setCopilotSlot] = useState<HTMLElement | null>(null);

    const handleLogout = () => {
        logout();
        navigate('/login');
    };

    const getInitials = (name?: string) => {
        if (!name) return 'U';
        const parts = name.trim().split(' ');
        if (parts.length === 1) return parts[0].substring(0, 2).toUpperCase();
        return (parts[0][0] + parts[parts.length - 1][0]).toUpperCase();
    };

    const getRoleName = (role?: string) => {
        switch (role) {
            case 'Doctor': return 'Bác sĩ';
            case 'Receptionist': return 'Lễ tân';
            case 'Admin': return 'Quản trị viên';
            case 'Pharmacist': return 'Dược sĩ';
            case 'DiagnosticTechnician': return 'Kỹ thuật viên CLS';
            case 'LabSupervisor': return 'Trưởng khoa xét nghiệm';
            case 'Patient': return 'Bệnh nhân';
            default: return role || 'Người dùng';
        }
    };

    // Format current date in Vietnamese
    const todayFormatted = new Intl.DateTimeFormat('vi-VN', {
        weekday: 'long',
        day: '2-digit',
        month: '2-digit',
        year: 'numeric'
    }).format(new Date());

    const navEntries = (user?.role && NAV_BY_ROLE[user.role]) || [];
    const hasCopilot = Boolean(user?.role && Object.hasOwn(COPILOT_ROLE_CONFIG, user.role));
    const menuItems: MenuProps['items'] = navEntries.map(({ to, icon: Icon, label }) => ({
        key: to,
        icon: <Icon size={18} />,
        label: (
            <Link to={to} onClick={() => setIsMobileMenuOpen(false)}>
                {label}
            </Link>
        ),
    }));
    const queueExamination = location.pathname.endsWith('/examination')
        && (location.state?.fromDoctorQueue === true || location.pathname.startsWith('/doctor/visits/'));
    const selectedPath = queueExamination ? '/doctor/queue' : location.pathname;
    const selectedKeys = navEntries.filter(entry => isNavActive(entry.to, selectedPath)).map(entry => entry.to);

    return (
        <WorkRemindersProvider key={user?.userId} role={user?.role}>
        <Layout className={styles.layout}>
            {/* Mobile Backdrop Overlay */}
            {isMobileMenuOpen && (
                <div className={styles.mobileOverlay} onClick={() => setIsMobileMenuOpen(false)} />
            )}

            {/* Sidebar Navigation */}
            <Layout.Sider
                width={layout.sidebarWidth}
                trigger={null}
                className={`${styles.sidebar} ${isMobileMenuOpen ? styles.sidebarOpen : ''}`}
            >
                <div className={styles.sidebarHeader}>
                    <div className={styles.logoBadge}>
                        <ShieldPlus size={22} />
                    </div>
                    <div>
                        <div className={styles.logoText}>ClinicCare AI</div>
                    </div>
                </div>

                <nav className={styles.nav}>
                    <Menu
                        mode="inline"
                        theme="dark"
                        selectedKeys={selectedKeys}
                        items={menuItems}
                        className={styles.menu}
                    />
                </nav>

                {/* User Profile Footer Card */}
                <div className={styles.userCard}>
                    <div className={styles.userAvatar}>
                        {getInitials(user?.fullName)}
                    </div>
                    <div className={styles.userInfo}>
                        <div className={styles.userName} title={user?.fullName}>
                            {user?.fullName || 'Người dùng'}
                        </div>
                        <div className={styles.userRole}>
                            {getRoleName(user?.role)}
                        </div>
                    </div>
                    <button
                        type="button"
                        className={styles.accountBtn}
                        onClick={() => setIsChangePasswordOpen(true)}
                        title="Đổi mật khẩu"
                        aria-label="Đổi mật khẩu"
                    >
                        <KeyRound size={16} />
                    </button>
                    <button
                        type="button"
                        className={styles.logoutBtn}
                        onClick={handleLogout}
                        title="Đăng xuất khỏi hệ thống"
                    >
                        <LogOut size={16} />
                    </button>
                </div>
            </Layout.Sider>

            {/* Main Content Area */}
            <Layout className={styles.main}>
                {/* Mobile Top Bar */}
                <div className={styles.mobileHeader}>
                    <div className={styles.mobileLogo}>
                        <div className={`${styles.logoBadge} ${styles.logoBadgeSmall}`}>
                            <ShieldPlus size={20} />
                        </div>
                        <span>ClinicCare AI</span>
                    </div>
                    <button
                        type="button"
                        className={styles.hamburgerBtn}
                        onClick={() => setIsMobileMenuOpen(!isMobileMenuOpen)}
                        aria-label="Mở/đóng menu"
                    >
                        {isMobileMenuOpen ? <X size={24} /> : <MenuIcon size={24} />}
                    </button>
                </div>

                {/* Desktop Topbar Header */}
                <Layout.Header className={styles.header}>
                    <div className={styles.headerRight}>
                        {hasCopilot && <div ref={setCopilotSlot} className={styles.copilotSlot} />}
                        <NotificationBell />
                        <div className={`${styles.currentDateBadge} ${styles.desktopOnly}`}>
                            <Calendar size={14} className={styles.currentDateIcon} />
                            <span>{todayFormatted}</span>
                        </div>
                        <div className={`${styles.headerRoleBadge} ${styles.desktopOnly}`}>
                            {getRoleName(user?.role)}
                        </div>
                        <div className={`${styles.userAvatar} ${styles.userAvatarSmall} ${styles.desktopOnly}`}>
                            {getInitials(user?.fullName)}
                        </div>
                    </div>
                </Layout.Header>

                {/* Page Outlet */}
                <CopilotResourceProvider key={`${location.pathname}${location.search}`}>
                    <Layout.Content className={styles.content}>
                        <Outlet />
                    </Layout.Content>
                    {hasCopilot && <RoleCopilotPanel launcherSlot={copilotSlot} />}
                </CopilotResourceProvider>
                {isChangePasswordOpen && <ChangePasswordModal open onClose={() => setIsChangePasswordOpen(false)} />}
            </Layout>
        </Layout>
        </WorkRemindersProvider>
    );
};
