import { useChatContext } from '../contexts/ChatContext';
import React, { useState, useEffect, useRef, useCallback } from 'react';
import { Outlet, Link, NavLink, useNavigate, useLocation } from 'react-router-dom';
import { useAuth } from '../auth/AuthContext';
import { getRoleDashboardPath } from '../utils/roleRoutes';
import { PublicClinicFooter } from './PublicClinicFooter';
import { getPublicLocations } from '../api/publicLocationsApi';
import { getPublicSpecialties, type PublicSpecialtySummary } from '../api/publicSpecialtiesApi';
import type { ClinicLocationDto } from '../types';
import { getApiErrorMessage } from '../utils/apiError';
import { InlineError } from '../components/common/InlineError';
import { UpcomingClosedDaysNote } from '../components/common/UpcomingClosedDaysNote';
import styles from './PublicLayout.module.css';
import headerStyles from './PublicHeader.module.css';
import footerStyles from './PublicFooter.module.css';
import { AppointmentLookupModal } from '../components/AppointmentLookupModal';
import {
    ShieldPlus, Menu, X, Phone, Clock3, MapPin, ArrowRight,
    UserCircle, Calendar, FileText, Pill, LogOut, ChevronDown, PackageCheck, Bell, Receipt,
    FlaskConical, KeyRound
} from 'lucide-react';
import { NotificationBell } from '../components/common/NotificationBell';
import { LinkButton } from '../components/common/LinkButton';
import { ASSISTANT_PATH } from '../components/assistant/assistantPath';
import { ChangePasswordModal } from '../components/account/ChangePasswordModal';

type DesktopDropdown = 'specialties' | 'services' | null;

function formatCompactOpeningHours(raw: string): string {
    const trimmed = raw.trim();
    if (trimmed.length <= 48) return trimmed;
    const compact = trimmed
        .replace(/Thứ\s*2\s*[–-]\s*Thứ\s*6\s*:?\s*/gi, 'T2–T6 ')
        .replace(/Thứ\s*7\s*:?\s*/gi, 'T7 ')
        .replace(/\s*·\s*Chủ\s*nhật\s*nghỉ\s*$/i, '')
        .replace(/\s+/g, ' ')
        .trim();
    return compact || trimmed;
}

export const PublicLayout: React.FC = () => {
    const { isAuthenticated, user, logout } = useAuth();
    const { openChat } = useChatContext();
    const navigate = useNavigate();
    const location = useLocation();
    const [isDropdownOpen, setIsDropdownOpen] = useState(false);
    const [isMobileMenuOpen, setIsMobileMenuOpen] = useState(false);
    const [isLookupModalOpen, setIsLookupModalOpen] = useState(false);
    const [isStaffAiModalOpen, setIsStaffAiModalOpen] = useState(false);
    const [isChangePasswordOpen, setIsChangePasswordOpen] = useState(false);
    const [openNavMenu, setOpenNavMenu] = useState<DesktopDropdown>(null);
    const [mobileSection, setMobileSection] = useState<DesktopDropdown>(null);
    const [scrolled, setScrolled] = useState(false);
    const [ribbonLocation, setRibbonLocation] = useState<ClinicLocationDto | null>(null);
    const [specialties, setSpecialties] = useState<PublicSpecialtySummary[]>([]);
    const [specialtiesState, setSpecialtiesState] = useState<'idle' | 'loading' | 'loaded' | 'error'>('idle');
    const [specialtiesError, setSpecialtiesError] = useState<string | null>(null);

    const dropdownRef = useRef<HTMLDivElement>(null);
    const navRef = useRef<HTMLElement>(null);
    const specialtiesTriggerRef = useRef<HTMLButtonElement>(null);
    const servicesTriggerRef = useRef<HTMLButtonElement>(null);

    const loadSpecialties = useCallback(async (force = false) => {
        if (!force && (specialtiesState === 'loading' || specialtiesState === 'loaded')) return;
        setSpecialtiesState('loading');
        setSpecialtiesError(null);
        try {
            const response = await getPublicSpecialties();
            if (!response?.success || !Array.isArray(response.data)) {
                throw new Error('Không thể tải danh sách chuyên khoa.');
            }
            setSpecialties(response.data);
            setSpecialtiesState('loaded');
        } catch (err) {
            setSpecialtiesError(getApiErrorMessage(err, 'Không thể tải danh sách chuyên khoa.'));
            setSpecialtiesState('error');
        }
    }, [specialtiesState]);

    useEffect(() => {
        let active = true;
        void getPublicLocations()
            .then(response => {
                if (!active || !response?.success || !Array.isArray(response.data)) return;
                setRibbonLocation(response.data[0] ?? null);
            })
            .catch(() => {
                if (active) setRibbonLocation(null);
            });
        return () => { active = false; };
    }, []);

    useEffect(() => {
        const onScroll = () => setScrolled(window.scrollY > 24);
        onScroll();
        window.addEventListener('scroll', onScroll, { passive: true });
        return () => window.removeEventListener('scroll', onScroll);
    }, []);

    const handleLogout = () => {
        logout();
        navigate('/login');
    };

    const isPatient = user?.role === 'Patient';
    const isStaff = Boolean(user && user.role !== 'Patient');

    const assistantTo = isPatient ? ASSISTANT_PATH : '/patient/ai-consultation';
    const handleAiConsultationClick = (e: React.MouseEvent) => {
        if (isPatient) return;
        e.preventDefault();
        if (isStaff) {
            setIsStaffAiModalOpen(true);
        } else {
            openChat();
        }
    };

    const openLookup = () => {
        setOpenNavMenu(null);
        setIsMobileMenuOpen(false);
        setIsLookupModalOpen(true);
    };

    useEffect(() => {
        setIsDropdownOpen(false);
        setIsMobileMenuOpen(false);
        setOpenNavMenu(null);
        setMobileSection(null);
    }, [location.pathname]);

    useEffect(() => {
        const handleKeyDown = (e: KeyboardEvent) => {
            if (e.key === 'Escape') {
                if (openNavMenu === 'specialties') specialtiesTriggerRef.current?.focus();
                if (openNavMenu === 'services') servicesTriggerRef.current?.focus();
                setOpenNavMenu(null);
                setIsDropdownOpen(false);
                setIsMobileMenuOpen(false);
            }
        };

        const handleClickOutside = (e: MouseEvent) => {
            if (dropdownRef.current && !dropdownRef.current.contains(e.target as Node)) {
                setIsDropdownOpen(false);
            }
            if (navRef.current && !navRef.current.contains(e.target as Node)) {
                setOpenNavMenu(null);
            }
        };

        window.addEventListener('keydown', handleKeyDown);
        document.addEventListener('mousedown', handleClickOutside);
        return () => {
            window.removeEventListener('keydown', handleKeyDown);
            document.removeEventListener('mousedown', handleClickOutside);
        };
    }, [openNavMenu]);

    const openDesktopMenu = (menu: Exclude<DesktopDropdown, null>) => {
        setOpenNavMenu(menu);
        if (menu === 'specialties') void loadSpecialties();
    };

    const toggleDesktopMenu = (menu: Exclude<DesktopDropdown, null>) => {
        if (openNavMenu === menu) {
            setOpenNavMenu(null);
            return;
        }
        openDesktopMenu(menu);
    };

    const toggleMobileSection = (section: Exclude<DesktopDropdown, null>) => {
        const next = mobileSection === section ? null : section;
        setMobileSection(next);
        if (next === 'specialties') void loadSpecialties();
    };

    const canHover = () => typeof window !== 'undefined' && Boolean(window.matchMedia?.('(hover: hover)').matches);

    const desktopLinkClass = ({ isActive }: { isActive: boolean }) =>
        isActive ? `${headerStyles.navLink} ${headerStyles.navLinkActive}` : headerStyles.navLink;

    const mobileLinkClass = ({ isActive }: { isActive: boolean }) =>
        isActive ? `${styles.navLink} ${styles.active}` : styles.navLink;

    const isSpecialtiesActive = location.pathname.startsWith('/specialties');
    const isServicesActive = location.pathname.startsWith('/health-packages') || location.pathname.startsWith('/medicines');
    const closedDays = ribbonLocation?.upcomingClosedDays ?? [];
    const hasRibbonInfo = Boolean(ribbonLocation && (ribbonLocation.phone || ribbonLocation.openingHours || ribbonLocation.address));

    return (
        <div className={styles.layout}>
            <AppointmentLookupModal isOpen={isLookupModalOpen} onClose={() => setIsLookupModalOpen(false)} />

            {hasRibbonInfo && ribbonLocation && (
                <div className={headerStyles.clinicRibbon}>
                    <div className={headerStyles.clinicRibbonInner}>
                        {ribbonLocation.phone && (
                            <a href={`tel:${ribbonLocation.phone.replace(/\s+/g, '')}`} className={headerStyles.ribbonPhone}>
                                <Phone size={14} aria-hidden="true" />
                                <span>{ribbonLocation.phone}</span>
                            </a>
                        )}
                        {ribbonLocation.openingHours && (
                            <span
                                className={`${headerStyles.ribbonItem} ${headerStyles.ribbonMuted} ${headerStyles.ribbonHours}`}
                                aria-label={ribbonLocation.openingHours}
                                title={ribbonLocation.openingHours}
                            >
                                <Clock3 size={14} aria-hidden="true" />
                                <span aria-hidden="true">{formatCompactOpeningHours(ribbonLocation.openingHours)}</span>
                            </span>
                        )}
                        {closedDays.length > 0 && (
                            <div className={headerStyles.ribbonClosed}>
                                <UpcomingClosedDaysNote days={closedDays} variant="inline" />
                            </div>
                        )}
                        {ribbonLocation.address && (
                            <span className={`${headerStyles.ribbonItem} ${headerStyles.ribbonMuted} ${headerStyles.ribbonAddress}`}>
                                <MapPin size={14} aria-hidden="true" />
                                <span className={headerStyles.ribbonAddressText}>{ribbonLocation.address}</span>
                            </span>
                        )}
                    </div>
                </div>
            )}

            <header className={headerStyles.siteHeader} data-scrolled={scrolled ? 'true' : undefined}>
                <div className={headerStyles.headerInner}>
                    <Link to="/" className={headerStyles.logoArea}>
                        <ShieldPlus size={24} aria-hidden="true" />
                        ClinicCare AI
                    </Link>

                    <nav ref={navRef} className={headerStyles.nav} aria-label="Điều hướng chính">
                        <NavLink to="/gioi-thieu" className={desktopLinkClass}>Giới thiệu</NavLink>
                        <div
                            className={headerStyles.navItem}
                            onMouseEnter={() => { if (canHover()) openDesktopMenu('specialties'); }}
                            onMouseLeave={() => { if (canHover()) setOpenNavMenu(curr => (curr === 'specialties' ? null : curr)); }}
                            onBlur={event => {
                                if (!event.currentTarget.contains(event.relatedTarget as Node | null)) {
                                    setOpenNavMenu(curr => (curr === 'specialties' ? null : curr));
                                }
                            }}
                        >
                            <button
                                ref={specialtiesTriggerRef}
                                type="button"
                                className={`${headerStyles.navTrigger} ${openNavMenu === 'specialties' ? headerStyles.navTriggerOpen : ''} ${isSpecialtiesActive ? headerStyles.navLinkActive : ''}`.trim()}
                                aria-expanded={openNavMenu === 'specialties'}
                                aria-controls="public-nav-specialties"
                                onClick={() => toggleDesktopMenu('specialties')}
                                onKeyDown={event => {
                                    if (event.key === 'ArrowDown') {
                                        event.preventDefault();
                                        openDesktopMenu('specialties');
                                    }
                                }}
                            >
                                <span>Chuyên khoa</span>
                                <ChevronDown size={15} className={headerStyles.caret} aria-hidden="true" />
                            </button>

                            {openNavMenu === 'specialties' && (
                                <div id="public-nav-specialties" className={`${headerStyles.dropdownPanel} ${headerStyles.dropdownPanelWide}`}>
                                    {specialtiesState === 'loading' && (
                                        <p className={headerStyles.dropdownStatus}>Đang tải danh sách chuyên khoa...</p>
                                    )}
                                    {specialtiesState === 'error' && specialtiesError && (
                                        <div className={headerStyles.dropdownError}>
                                            <InlineError message={specialtiesError} onRetry={() => void loadSpecialties(true)} />
                                        </div>
                                    )}
                                    {specialtiesState === 'loaded' && specialties.length > 0 && (
                                        <div className={headerStyles.specialtyGrid}>
                                            {specialties.map(spec => (
                                                <Link
                                                    key={spec.id}
                                                    to={`/specialties/${spec.id}`}
                                                    className={headerStyles.dropdownLink}
                                                    onClick={() => setOpenNavMenu(null)}
                                                >
                                                    <span>{spec.specialtyName || spec.name}</span>
                                                </Link>
                                            ))}
                                        </div>
                                    )}
                                    {specialtiesState === 'loaded' && specialties.length === 0 && (
                                        <p className={headerStyles.dropdownStatus}>Chưa có chuyên khoa nào.</p>
                                    )}
                                    <div className={headerStyles.dropdownFooter}>
                                        <Link to="/specialties" className={headerStyles.dropdownAllLink} onClick={() => setOpenNavMenu(null)}>
                                            <span>Xem tất cả chuyên khoa</span>
                                            <ArrowRight size={15} aria-hidden="true" />
                                        </Link>
                                    </div>
                                </div>
                            )}
                        </div>

                        <NavLink to="/doctors" className={desktopLinkClass}>Bác sĩ</NavLink>

                        <div
                            className={headerStyles.navItem}
                            onMouseEnter={() => { if (canHover()) openDesktopMenu('services'); }}
                            onMouseLeave={() => { if (canHover()) setOpenNavMenu(curr => (curr === 'services' ? null : curr)); }}
                            onBlur={event => {
                                if (!event.currentTarget.contains(event.relatedTarget as Node | null)) {
                                    setOpenNavMenu(curr => (curr === 'services' ? null : curr));
                                }
                            }}
                        >
                            <button
                                ref={servicesTriggerRef}
                                type="button"
                                className={`${headerStyles.navTrigger} ${openNavMenu === 'services' ? headerStyles.navTriggerOpen : ''} ${isServicesActive ? headerStyles.navLinkActive : ''}`.trim()}
                                aria-expanded={openNavMenu === 'services'}
                                aria-controls="public-nav-services"
                                onClick={() => toggleDesktopMenu('services')}
                                onKeyDown={event => {
                                    if (event.key === 'ArrowDown') {
                                        event.preventDefault();
                                        openDesktopMenu('services');
                                    }
                                }}
                            >
                                <span>Dịch vụ</span>
                                <ChevronDown size={15} className={headerStyles.caret} aria-hidden="true" />
                            </button>

                            {openNavMenu === 'services' && (
                                <div id="public-nav-services" className={headerStyles.dropdownPanel}>
                                    <Link to="/health-packages" className={headerStyles.dropdownLink} onClick={() => setOpenNavMenu(null)}>
                                        <span>Gói khám</span>
                                    </Link>
                                    <Link to="/medicines" className={headerStyles.dropdownLink} onClick={() => setOpenNavMenu(null)}>
                                        <span>Bảng giá thuốc</span>
                                    </Link>
                                    <button type="button" className={headerStyles.dropdownButton} onClick={openLookup}>
                                        <span>Tra cứu lịch hẹn</span>
                                    </button>
                                </div>
                            )}
                        </div>

                        <NavLink to="/locations" className={desktopLinkClass}>Cơ sở khám</NavLink>
                        <NavLink to="/cam-nang" className={desktopLinkClass}>Cẩm nang</NavLink>
                        <NavLink to={assistantTo} className={desktopLinkClass} onClick={handleAiConsultationClick}>Trợ lý AI</NavLink>
                    </nav>

                    <div className={headerStyles.authArea}>
                        {!isAuthenticated ? (
                            <>
                                <button type="button" onClick={openLookup} className={headerStyles.textLink}>
                                    Tra cứu lịch hẹn
                                </button>
                                <Link to="/login" className={headerStyles.textLink}>Đăng nhập</Link>
                                <Link to="/register" className={headerStyles.textLink}>Đăng ký</Link>
                            </>
                        ) : (
                            <>
                                <NotificationBell />
                                <div className={styles.userDropdown} ref={dropdownRef}>
                                    <button
                                        className={styles.userToggle}
                                        onClick={() => setIsDropdownOpen(!isDropdownOpen)}
                                        aria-expanded={isDropdownOpen}
                                        aria-haspopup="true"
                                    >
                                        <div className={styles.avatar}>
                                            {user?.fullName?.charAt(0).toUpperCase() || 'U'}
                                        </div>
                                        <span className={styles.userName}>
                                            {user?.fullName}
                                        </span>
                                        <ChevronDown size={16} color="var(--cc-color-text-secondary)" />
                                    </button>

                                    {isDropdownOpen && (
                                        <div className={styles.dropdownMenu}>
                                            {isPatient ? (
                                                <>
                                                    <Link to="/patient/profile" className={styles.dropdownItem} onClick={() => setIsDropdownOpen(false)}>
                                                        <UserCircle size={18} /> Hồ sơ cá nhân
                                                    </Link>
                                                    <Link to="/patient/notifications" className={styles.dropdownItem} onClick={() => setIsDropdownOpen(false)}>
                                                        <Bell size={18} /> Thông báo của tôi
                                                    </Link>
                                                    <Link to="/patient/appointments" className={styles.dropdownItem} onClick={() => setIsDropdownOpen(false)}>
                                                        <Calendar size={18} /> Lịch hẹn của tôi
                                                    </Link>
                                                    <Link to="/patient/health-package-registrations" className={styles.dropdownItem} onClick={() => setIsDropdownOpen(false)}>
                                                        <PackageCheck size={18} /> Gói khám đã đăng ký
                                                    </Link>
                                                    <Link to="/patient/revisit" className={styles.dropdownItem} onClick={() => setIsDropdownOpen(false)}>
                                                        <FileText size={18} /> Lịch tái khám
                                                    </Link>
                                                    <Link to="/patient/prescriptions" className={styles.dropdownItem} onClick={() => setIsDropdownOpen(false)}>
                                                        <Pill size={18} /> Đơn thuốc của tôi
                                                    </Link>
                                                    <Link to="/patient/diagnostic-results" className={styles.dropdownItem} onClick={() => setIsDropdownOpen(false)}>
                                                        <FlaskConical size={18} /> Kết quả cận lâm sàng
                                                    </Link>
                                                    <Link to="/patient/invoices" className={styles.dropdownItem} onClick={() => setIsDropdownOpen(false)}>
                                                        <Receipt size={18} /> Hóa đơn của tôi
                                                    </Link>
                                                </>
                                            ) : (
                                                <Link
                                                    to={getRoleDashboardPath(user?.role)}
                                                    className={styles.dropdownItem}
                                                    onClick={() => setIsDropdownOpen(false)}
                                                >
                                                    <UserCircle size={18} /> Về bàn làm việc
                                                </Link>
                                            )}
                                            <button type="button" className={styles.dropdownItem}
                                                onClick={() => { setIsDropdownOpen(false); setIsChangePasswordOpen(true); }}>
                                                <KeyRound size={18} /> Đổi mật khẩu
                                            </button>
                                            <button onClick={handleLogout} className={`${styles.dropdownItem} ${styles.logout}`}>
                                                <LogOut size={18} /> Đăng xuất
                                            </button>
                                        </div>
                                    )}
                                </div>
                            </>
                        )}
                        {!isStaff && (
                            <LinkButton type="primary" to="/patient/book" className={headerStyles.bookButton}>
                                Đặt lịch khám
                            </LinkButton>
                        )}
                    </div>

                    <button
                        type="button"
                        className={headerStyles.hamburger}
                        onClick={() => setIsMobileMenuOpen(!isMobileMenuOpen)}
                        aria-label="Mở thực đơn điều hướng"
                        aria-expanded={isMobileMenuOpen}
                    >
                        {isMobileMenuOpen ? <X size={24} /> : <Menu size={24} />}
                    </button>
                </div>

                <div
                    className={`${styles.backdrop} ${isMobileMenuOpen ? styles.open : ''}`}
                    onClick={() => setIsMobileMenuOpen(false)}
                />

                <div className={`${styles.mobileMenu} ${isMobileMenuOpen ? styles.open : ''}`} data-site-menu={isMobileMenuOpen ? 'open' : undefined}>
                    <div className={styles.mobileMenuHeader}>
                        <div className={headerStyles.logoArea}>
                            <ShieldPlus size={22} aria-hidden="true" />
                            ClinicCare AI
                        </div>
                        <button
                            type="button"
                            className={styles.closeMobileBtn}
                            onClick={() => setIsMobileMenuOpen(false)}
                            aria-label="Đóng thực đơn"
                        >
                            <X size={22} />
                        </button>
                    </div>

                    {!isStaff && (
                        <LinkButton type="primary" block to="/patient/book" className={styles.mobilePrimary} onClick={() => setIsMobileMenuOpen(false)}>
                            Đặt lịch khám
                        </LinkButton>
                    )}
                    <NavLink to="/" end className={mobileLinkClass} onClick={() => setIsMobileMenuOpen(false)}>Trang chủ</NavLink>
                    <NavLink to="/gioi-thieu" className={mobileLinkClass} onClick={() => setIsMobileMenuOpen(false)}>Giới thiệu</NavLink>

                    <button
                        type="button"
                        className={headerStyles.mobileAccordionBtn}
                        aria-expanded={mobileSection === 'specialties'}
                        onClick={() => toggleMobileSection('specialties')}
                    >
                        <span>Chuyên khoa</span>
                        <ChevronDown size={18} className={headerStyles.caret} aria-hidden="true" />
                    </button>
                    {mobileSection === 'specialties' && (
                        <div className={headerStyles.mobileSubList}>
                            <Link to="/specialties" className={headerStyles.mobileSubLink} onClick={() => setIsMobileMenuOpen(false)}>
                                Tất cả chuyên khoa
                            </Link>
                            {specialtiesState === 'loading' && <p className={headerStyles.dropdownStatus}>Đang tải...</p>}
                            {specialtiesState === 'error' && specialtiesError && (
                                <InlineError message={specialtiesError} onRetry={() => void loadSpecialties(true)} />
                            )}
                            {specialties.map(spec => (
                                <Link
                                    key={spec.id}
                                    to={`/specialties/${spec.id}`}
                                    className={headerStyles.mobileSubLink}
                                    onClick={() => setIsMobileMenuOpen(false)}
                                >
                                    {spec.specialtyName || spec.name}
                                </Link>
                            ))}
                        </div>
                    )}

                    <NavLink to="/doctors" className={mobileLinkClass} onClick={() => setIsMobileMenuOpen(false)}>Bác sĩ</NavLink>

                    <button
                        type="button"
                        className={headerStyles.mobileAccordionBtn}
                        aria-expanded={mobileSection === 'services'}
                        onClick={() => toggleMobileSection('services')}
                    >
                        <span>Dịch vụ</span>
                        <ChevronDown size={18} className={headerStyles.caret} aria-hidden="true" />
                    </button>
                    {mobileSection === 'services' && (
                        <div className={headerStyles.mobileSubList}>
                            <Link to="/health-packages" className={headerStyles.mobileSubLink} onClick={() => setIsMobileMenuOpen(false)}>Gói khám</Link>
                            <Link to="/medicines" className={headerStyles.mobileSubLink} onClick={() => setIsMobileMenuOpen(false)}>Bảng giá thuốc</Link>
                            <button type="button" className={headerStyles.mobileSubBtn} onClick={openLookup}>Tra cứu lịch hẹn</button>
                        </div>
                    )}

                    <NavLink to="/locations" className={mobileLinkClass} onClick={() => setIsMobileMenuOpen(false)}>Cơ sở khám</NavLink>
                    <NavLink to="/cam-nang" className={mobileLinkClass} onClick={() => setIsMobileMenuOpen(false)}>Cẩm nang</NavLink>
                    <NavLink to={assistantTo} className={mobileLinkClass} onClick={(e) => {
                        setIsMobileMenuOpen(false);
                        handleAiConsultationClick(e);
                    }}>Trợ lý AI</NavLink>
                    <button type="button" onClick={openLookup} className={`${styles.navLink} ${styles.mobileLookup}`}>
                        Tra cứu lịch hẹn
                    </button>

                    <div className={styles.mobileAuth}>
                        {!isAuthenticated ? (
                            <>
                                <Link to="/login" className={styles.navLink} onClick={() => setIsMobileMenuOpen(false)}>Đăng nhập</Link>
                                <Link to="/register" className={styles.navLink} onClick={() => setIsMobileMenuOpen(false)}>Đăng ký</Link>
                            </>
                        ) : (
                            isPatient ? (
                                <>
                                    <Link to="/patient/profile" className={styles.navLink} onClick={() => setIsMobileMenuOpen(false)}>Hồ sơ cá nhân</Link>
                                    <Link to="/patient/appointments" className={styles.navLink} onClick={() => setIsMobileMenuOpen(false)}>Lịch hẹn của tôi</Link>
                                    <Link to="/patient/health-package-registrations" className={styles.navLink} onClick={() => setIsMobileMenuOpen(false)}>Gói khám đã đăng ký</Link>
                                    <Link to="/patient/revisit" className={styles.navLink} onClick={() => setIsMobileMenuOpen(false)}>Lịch tái khám</Link>
                                    <Link to="/patient/prescriptions" className={styles.navLink} onClick={() => setIsMobileMenuOpen(false)}>Đơn thuốc của tôi</Link>
                                    <Link to="/patient/diagnostic-results" className={styles.navLink} onClick={() => setIsMobileMenuOpen(false)}>Kết quả cận lâm sàng</Link>
                                    <Link to="/patient/invoices" className={styles.navLink} onClick={() => setIsMobileMenuOpen(false)}>Hóa đơn của tôi</Link>
                                    <button onClick={handleLogout} className={`${styles.navLink} ${styles.mobileLogout}`}>Đăng xuất</button>
                                </>
                            ) : (
                                <>
                                    <Link to={getRoleDashboardPath(user?.role)} className={styles.navLink} onClick={() => setIsMobileMenuOpen(false)}>Về bàn làm việc</Link>
                                    <button onClick={handleLogout} className={`${styles.navLink} ${styles.mobileLogout}`}>Đăng xuất</button>
                                </>
                            )
                        )}
                    </div>
                </div>
            </header>

            <main className={`${styles.mainContent} ${location.pathname.startsWith('/patient') ? '' : headerStyles.publicMain}`.trim()}>
                <Outlet />
            </main>

            <footer className={footerStyles.navyFooter}>
                <div className={footerStyles.navyFooterContainer}>
                    <div className={footerStyles.navyFooterCol}>
                        <div className={footerStyles.navyFooterBrand}>
                            <ShieldPlus size={22} aria-hidden="true" />
                            <span>ClinicCare AI</span>
                        </div>
                        <PublicClinicFooter />
                    </div>
                    <div className={footerStyles.navyFooterCol}>
                        <h3>Khám bệnh</h3>
                        <Link to="/patient/book" className={footerStyles.navyFooterLink}>Đặt lịch khám</Link>
                        <Link to="/specialties" className={footerStyles.navyFooterLink}>Chuyên khoa</Link>
                        <Link to="/doctors" className={footerStyles.navyFooterLink}>Bác sĩ</Link>
                        <Link to="/health-packages" className={footerStyles.navyFooterLink}>Gói khám sức khỏe</Link>
                        <Link to={assistantTo} className={footerStyles.navyFooterLink} onClick={handleAiConsultationClick}>Hỏi trợ lý AI</Link>
                    </div>
                    <div className={footerStyles.navyFooterCol}>
                        <h3>Tra cứu</h3>
                        <button type="button" onClick={openLookup} className={footerStyles.navyFooterLink}>Tra cứu lịch hẹn</button>
                        <Link to="/gioi-thieu" className={footerStyles.navyFooterLink}>Giới thiệu</Link>
                        <Link to="/cam-nang" className={footerStyles.navyFooterLink}>Cẩm nang sức khỏe</Link>
                        <Link to="/medicines" className={footerStyles.navyFooterLink}>Bảng giá thuốc</Link>
                        <Link to="/locations" className={footerStyles.navyFooterLink}>Cơ sở khám</Link>
                    </div>
                    <div className={footerStyles.navyFooterCol}>
                        <h3>Chính sách</h3>
                        <span className={footerStyles.navyFooterText}>Chính sách bảo mật dữ liệu y tế</span>
                        <span className={footerStyles.navyFooterText}>Điều khoản sử dụng</span>
                    </div>
                </div>
                <div className={footerStyles.navyFooterBottomWrap}>
                    <div className={footerStyles.navyFooterBottom}>
                        <span>© 2026 ClinicCare AI</span>
                        <span>Trợ lý AI chỉ gợi ý chuyên khoa để tham khảo, không thay thế chẩn đoán của bác sĩ.</span>
                    </div>
                </div>
            </footer>

            {isAuthenticated && isChangePasswordOpen && <ChangePasswordModal open onClose={() => setIsChangePasswordOpen(false)} />}

            {isStaffAiModalOpen && (
                <div className={styles.overlay1}>
                    <div className={styles.surface1} role="dialog" aria-modal="true" aria-labelledby="staff-ai-title">
                        <div className={styles.flexLayout1}>
                            <span>Trợ lý AI đặt lịch</span>
                            <button
                                type="button"
                                onClick={() => setIsStaffAiModalOpen(false)}
                                className={styles.button1}
                                aria-label="Đóng"
                            >
                                <X size={20} />
                            </button>
                        </div>
                        <div className={styles.spacing1}>
                            <h3 id="staff-ai-title" className={styles.heading1}>
                                Tính năng dành cho người bệnh
                            </h3>
                            <p className={styles.paragraph1}>
                                Bạn đang đăng nhập bằng tài khoản nhân viên <strong>{user?.fullName}</strong>.
                            </p>
                            <p className={styles.paragraph2}>
                                Trợ lý AI đặt lịch chỉ dành cho tài khoản người bệnh. Nhân viên dùng trợ lý trong bàn làm việc của mình.
                            </p>
                            <div className={styles.stackLayout1}>
                                <button
                                    type="button"
                                    onClick={() => {
                                        setIsStaffAiModalOpen(false);
                                        navigate(getRoleDashboardPath(user?.role));
                                    }}
                                    className={styles.button2}
                                >
                                    Về bàn làm việc
                                </button>
                                <button
                                    type="button"
                                    onClick={() => setIsStaffAiModalOpen(false)}
                                    className={styles.button3}
                                >
                                    Đóng
                                </button>
                            </div>
                        </div>
                    </div>
                </div>
            )}
        </div>
    );
};
