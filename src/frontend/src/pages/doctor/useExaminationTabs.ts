import { useState } from 'react';

type ExaminationTab = 'encounter' | 'vitals' | 'diagnostics' | 'prescription' | 'history';

export function useExaminationTabs() {
    const [activeTab, setActiveTab] = useState<ExaminationTab>(() => {
        const requested = new URLSearchParams(window.location.search).get('tab');
        return requested === 'history' || requested === 'diagnostics' ? requested : 'encounter';
    });
    const handleViewDiagnosticResultsNow = () => {
        setActiveTab('diagnostics');
        setTimeout(() => document.getElementById('diagnostic-orders-section')?.scrollIntoView({ behavior: 'smooth', block: 'start' }), 50);
    };
    return { activeTab, setActiveTab, handleViewDiagnosticResultsNow };
}
