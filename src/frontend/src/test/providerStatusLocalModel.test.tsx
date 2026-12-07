import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { ProviderStatus } from '../components/copilot/ProviderStatus';
import { LOCAL_MODEL_TOOLTIP } from '../components/copilot/copilotConfig';

const statusOf = (label: string | RegExp) => screen.getByText(label).closest('[data-provider-status]');

describe('provider status banner and tooltip', () => {
    it.each([
        ['NotCalled', 'Chế độ nội bộ', 'local', 'DeterministicFallback'],
        ['Disabled', 'Chế độ nội bộ', 'local', 'DeterministicFallback'],
        ['Online', 'Trực tuyến', 'online', 'ProviderAssisted'],
        ['Degraded', 'Đang dùng chế độ nội bộ', 'amber', 'DeterministicFallback'],
        ['Unavailable', 'Đang dùng chế độ nội bộ', 'amber', 'DeterministicFallback'],
        ['SafetyBlocked', 'Đã chặn vì an toàn', 'amber', 'ManualHandoff']
    ])('%s keeps its existing label, tone and tooltip', (state, label, tone, detail) => {
        render(<ProviderStatus state={state} detail={detail} />);
        const status = statusOf(label);
        expect(status).toHaveAttribute('data-state', state);
        expect(status).toHaveAttribute('data-tone', tone);
        expect(status).toHaveAttribute('title', detail);
    });

    it('labels a local LLM answer as internal, never as online', () => {
        render(<ProviderStatus state="LocalModel" detail="ProviderAssisted" />);
        const status = statusOf('Nội bộ (AI cục bộ)');
        expect(status).toHaveAttribute('data-state', 'LocalModel');
        expect(status).toHaveAttribute('data-tone', 'local');
        expect(status).toHaveAttribute('title', LOCAL_MODEL_TOOLTIP);
        expect(screen.queryByText('Trực tuyến')).not.toBeInTheDocument();
    });

    it('keeps the local LLM tooltip free of provider or external AI wording', () => {
        expect(LOCAL_MODEL_TOOLTIP).not.toMatch(/provider|nhà cung cấp|bên ngoài|gemini|trực tuyến|online/i);
    });

    it('shows the connection error state over a local LLM answer', () => {
        render(<ProviderStatus state="LocalModel" error="Không thể kết nối máy chủ lúc này." />);
        expect(statusOf(/Không thể kết nối/)).toHaveAttribute('data-tone', 'error');
    });
});
