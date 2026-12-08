import { render } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { renderCopilotCardData } from '../components/copilot/copilotDataRenderers';

describe('admin AI health card', () => {
    it('shows the patient chat model without exposing key metadata values', () => {
        const view = render(<>{renderCopilotCardData({
            type: 'admin_ai_health',
            title: 'Sức khỏe AI',
            data: { pendingActions: 0, auditEvents: 3, patientModelName: 'gemini-4-hydrogen', keyConfigured: true, apiKey: 'KEY-SECRET' }
        })}</>);

        expect(view.container.textContent).toContain('Model chat bệnh nhân:');
        expect(view.container.textContent).toContain('gemini-4-hydrogen');
        expect(view.container.textContent).not.toContain('KEY-SECRET');
    });

    it('omits the model line when the backend does not report one', () => {
        const view = render(<>{renderCopilotCardData({ type: 'admin_ai_health', title: 'Sức khỏe AI', data: { pendingActions: 1, auditEvents: 5 } })}</>);

        expect(view.container.textContent).not.toContain('Model chat bệnh nhân');
    });
});
