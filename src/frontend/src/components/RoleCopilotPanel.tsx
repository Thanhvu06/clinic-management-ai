import React from 'react';
import { UnifiedCopilotPanel } from './copilot/UnifiedCopilotPanel';

export const RoleCopilotPanel: React.FC<{ launcherSlot?: HTMLElement | null }> = ({ launcherSlot }) => <UnifiedCopilotPanel launcherSlot={launcherSlot} />;
