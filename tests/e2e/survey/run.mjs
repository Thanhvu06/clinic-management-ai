import { spawnSync } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { resolve } from 'node:path';
import { tmpdir } from 'node:os';
import { unlinkSync } from 'node:fs';

const root = fileURLToPath(new URL('../../../', import.meta.url));
const suite = 'tests/e2e/survey';
const env = { ...process.env, SURVEY_DB_NAME: 'ClinicManagement_Survey_' + randomUUID().replaceAll('-', '') };
env.SURVEY_STATE = resolve(tmpdir(), env.SURVEY_DB_NAME + '.json');
env.ASPNETCORE_TEST_CONTENTROOT_CLINICMANAGEMENT_API = resolve(root, 'src/backend/ClinicManagement.Api');
const cli = resolve(root, 'src/frontend/node_modules/@playwright/test/cli.js');
const host = resolve(root, suite, 'host/bin/Release/net10.0/SurveyHost.dll');
const options = { cwd: root, env, stdio: 'inherit', windowsHide: true };
let status = 1;
try {
    const browser = spawnSync(process.execPath, [cli, 'test', '--config', suite + '/playwright.config.mjs', ...process.argv.slice(2)], options);
    if (browser.error) throw browser.error;
    status = browser.status ?? 1;
} finally {
    try { unlinkSync(env.SURVEY_STATE); } catch (error) { if (error.code !== 'ENOENT') throw error; }
    if (!process.argv.includes('--list')) {
        const cleanup = spawnSync('dotnet', [host, '--cleanup'], options);
        if (cleanup.status !== 0) {
            console.error('Could not remove the isolated survey database ' + env.SURVEY_DB_NAME);
            status ||= 1;
        }
    }
}
process.exitCode = status;
