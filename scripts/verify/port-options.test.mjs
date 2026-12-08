import assert from 'node:assert/strict';
import { test } from 'node:test';
import { resolvePortOptions } from './port-options.mjs';

const defaults = { backend: 5328, frontend: 5428 };

test('keeps the default ports when nothing is configured', () => {
    const resolved = resolvePortOptions(['--only', '/admin'], {}, 'VERIFY_UI', defaults);
    assert.equal(resolved.backendPort, 5328);
    assert.equal(resolved.frontendPort, 5428);
    assert.deepEqual(resolved.rest, ['--only', '/admin']);
});

test('reads ports from environment variables', () => {
    const resolved = resolvePortOptions([], { E2E_BACKEND_PORT: '5348', E2E_FRONTEND_PORT: '5448' }, 'E2E', { backend: 5318, frontend: 5418 });
    assert.deepEqual([resolved.backendPort, resolved.frontendPort], [5348, 5448]);
    assert.deepEqual(resolved.sources, { backend: 'E2E_BACKEND_PORT', frontend: 'E2E_FRONTEND_PORT' });
});

test('command-line flags override environment variables and are removed from the remaining arguments', () => {
    const resolved = resolvePortOptions(['--backend-port', '5338', '--skip-build', '--frontend-port=5438'],
        { VERIFY_UI_BACKEND_PORT: '6000' }, 'VERIFY_UI', defaults);
    assert.deepEqual([resolved.backendPort, resolved.frontendPort], [5338, 5438]);
    assert.deepEqual(resolved.rest, ['--skip-build']);
});

test('rejects invalid, missing or clashing ports', () => {
    assert.throws(() => resolvePortOptions(['--backend-port', 'abc'], {}, 'E2E', defaults), /--backend-port must be a port number/);
    assert.throws(() => resolvePortOptions(['--frontend-port'], {}, 'E2E', defaults), /requires a port number/);
    assert.throws(() => resolvePortOptions([], { E2E_FRONTEND_PORT: '80' }, 'E2E', defaults), /E2E_FRONTEND_PORT must be a port number/);
    assert.throws(() => resolvePortOptions(['--backend-port', '5428'], {}, 'E2E', defaults), /must differ/);
});
