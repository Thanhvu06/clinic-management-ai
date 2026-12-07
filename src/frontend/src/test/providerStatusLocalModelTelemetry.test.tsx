import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { ProviderStatus } from '../components/copilot/ProviderStatus';
import { LOCAL_MODEL_TOOLTIP } from '../components/copilot/copilotConfig';
import { validateChatMessageSchema } from '../contexts/ChatContext';

const statusOf = (label: string | RegExp) => screen.getByText(label).closest('[data-provider-status]');

describe('local LLM execution mode telemetry', () => {
    it.each(['LocalModelAssisted', 'ProviderAssisted'])('keeps the local LLM banner and tooltip when executionMode is %s', (detail) => {
        render(<ProviderStatus state="LocalModel" detail={detail} />);
        const status = statusOf('Nội bộ (AI cục bộ)');
        expect(status).toHaveAttribute('data-state', 'LocalModel');
        expect(status).toHaveAttribute('data-tone', 'local');
        expect(status).toHaveAttribute('title', LOCAL_MODEL_TOOLTIP);
        expect(screen.queryByText('Trực tuyến')).not.toBeInTheDocument();
    });

    it('keeps the degraded extractive banner unchanged', () => {
        render(<ProviderStatus state="Degraded" detail="DeterministicFallback" />);
        const status = statusOf('Đang dùng chế độ nội bộ');
        expect(status).toHaveAttribute('data-tone', 'amber');
        expect(status).toHaveAttribute('title', 'DeterministicFallback');
    });

    it('restores a stored local LLM turn with the new telemetry fields', () => {
        expect(validateChatMessageSchema({
            role: 'model', content: 'Nên nhịn ăn 8 tiếng.', providerState: 'LocalModel',
            executionMode: 'LocalModelAssisted', providerWasCalled: false, localModelStatus: 'Success'
        })).toBe(true);
    });
});
