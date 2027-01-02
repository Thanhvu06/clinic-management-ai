import { useState } from 'react';
import { Skeleton } from 'antd';
import { AppointmentLookupModal } from '../../components/AppointmentLookupModal';
import { LandingHero } from './landing/LandingHero';
import { LandingAbout } from './landing/LandingAbout';
import { LandingHighlights } from './landing/LandingHighlights';
import { LandingShowcaseCarousel } from './landing/LandingShowcaseCarousel';
import { SpecialtySection } from './landing/SpecialtySection';
import { LandingServices } from './landing/LandingServices';
import { PackageSection } from './landing/PackageSection';
import { DoctorSection } from './landing/DoctorSection';
import { LandingAssistantBand } from './landing/LandingAssistantBand';
import { VisitSteps } from './landing/VisitSteps';
import { MedicineSection } from './landing/MedicineSection';
import { LocationSection } from './landing/LocationSection';
import { LandingGuides } from './landing/LandingGuides';
import { LandingFaq } from './landing/LandingFaq';
import { LandingCta } from './landing/LandingCta';
import { useLandingData } from './landing/useLandingData';
import styles from './PublicLanding.module.css';

export function PublicLanding() {
    const data = useLandingData();
    const [isLookupModalOpen, setIsLookupModalOpen] = useState(false);

    return (
        <main className={styles.mainContainer}>
            <AppointmentLookupModal isOpen={isLookupModalOpen} onClose={() => setIsLookupModalOpen(false)} />
            <LandingHero {...data} location={data.locations[0]} onLookup={() => setIsLookupModalOpen(true)} />
            <LandingAbout specialtyCount={data.specialties.length} doctorCount={data.doctors.length} />
            <LandingHighlights />
            <LandingShowcaseCarousel specialties={data.specialties} packages={data.healthPackages} />
            {data.loading ? (
                <div className={styles.pending} role="status" aria-label="Đang tải thông tin phòng khám">
                    <Skeleton active paragraph={{ rows: 4 }} />
                </div>
            ) : (
                <>
                    <SpecialtySection specialties={data.specialties} />
                    <LandingServices specialtyCount={data.specialties.length} />
                    <PackageSection packages={data.healthPackages} />
                    <DoctorSection doctors={data.doctors} />
                </>
            )}
            <LandingAssistantBand />
            <VisitSteps />
            <MedicineSection medicines={data.medicines} />
            <LocationSection locations={data.locations} />
            <LandingGuides />
            <LandingFaq />
            <LandingCta onLookup={() => setIsLookupModalOpen(true)} />
        </main>
    );
}
