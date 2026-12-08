import { Suspense, lazy } from 'react';
import { useAuth } from '../auth/AuthContext';
import { ChunkErrorBoundary } from '../routes/ChunkErrorBoundary';
import { loadWithReload } from '../routes/chunkReload';

// The chat widget pulls in the copilot renderers and the table bundle, so it loads after the page instead of with /login.
const MedicalChatWidget = lazy(() => loadWithReload(() => import('../components/MedicalChatWidget')).then(m => ({ default: m.MedicalChatWidget })));

export function PatientChatBoundary() {
    const { user, loading } = useAuth();
    if (loading || (user && user.role !== 'Patient')) return null;
    return (
        <ChunkErrorBoundary silent>
            <Suspense fallback={null}>
                <MedicalChatWidget />
            </Suspense>
        </ChunkErrorBoundary>
    );
}
