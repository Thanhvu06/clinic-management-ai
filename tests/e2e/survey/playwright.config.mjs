import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';
import { resolve } from 'node:path';
import { tmpdir } from 'node:os';

const root = fileURLToPath(new URL('../../../', import.meta.url));
const frontend = resolve(root, 'src/frontend');
const { defineConfig } = createRequire(resolve(frontend, 'package.json'))('@playwright/test');

// All runs start on Tuesday morning in Vietnam. Keep the browser and API on the same clinical day.
const today = new Date(Date.now() + 7 * 60 * 60 * 1000).toISOString().slice(0, 10);
const tuesday = new Date(today + 'T01:00:00Z');
tuesday.setUTCDate(tuesday.getUTCDate() - (tuesday.getUTCDay() + 5) % 7);
if (tuesday.getUTCDate() === 1) tuesday.setUTCDate(tuesday.getUTCDate() - 7);
process.env.SURVEY_NOW = tuesday.toISOString();
process.env.SURVEY_WEB_PORT ??= '5175';
process.env.SURVEY_API_PORT ??= '5260';
const web = 'http://127.0.0.1:' + process.env.SURVEY_WEB_PORT;
// Each run creates, migrates and seeds a new database; under a loaded machine that alone has taken over 90 seconds.
const startup = 180000;
const evidence = resolve(process.env.SURVEY_EVIDENCE ?? resolve(tmpdir(), 'cliniccare-survey-results'));

export default defineConfig({
    testDir: './specs',
    outputDir: resolve(evidence, 'test-results'),
    reporter: [['list'], ['html', { outputFolder: resolve(evidence, 'html'), open: 'never' }]],
    workers: 1,
    retries: 0,
    forbidOnly: true,
    timeout: 90000,
    expect: { timeout: 9000 },
    use: {
        baseURL: web,
        timezoneId: 'Asia/Ho_Chi_Minh',
        viewport: { width: 1440, height: 900 },
        trace: 'retain-on-failure',
        screenshot: 'only-on-failure',
        channel: process.env.SURVEY_CHROMIUM_CHANNEL || undefined
    },
    webServer: [
        {
            command: 'dotnet run --no-build --no-launch-profile -c Release --project tests/e2e/survey/host/SurveyHost.csproj',
            cwd: root,
            wait: { stdout: /SURVEY_API_READY/ },
            stdout: 'pipe',
            timeout: startup,
            reuseExistingServer: false,
            gracefulShutdown: { signal: 'SIGTERM', timeout: 5000 }
        },
        {
            command: 'node node_modules/vite/bin/vite.js --host 127.0.0.1 --port ' + process.env.SURVEY_WEB_PORT + ' --strictPort',
            cwd: frontend,
            env: { VITE_API_BASE_URL: 'http://127.0.0.1:' + process.env.SURVEY_API_PORT },
            url: web,
            timeout: startup,
            reuseExistingServer: false
        }
    ]
});
