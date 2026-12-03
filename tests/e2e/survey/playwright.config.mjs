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
        baseURL: 'http://127.0.0.1:5175',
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
            timeout: 90000,
            reuseExistingServer: false,
            gracefulShutdown: { signal: 'SIGTERM', timeout: 5000 }
        },
        {
            command: 'node node_modules/vite/bin/vite.js --host 127.0.0.1 --port 5175 --strictPort',
            cwd: frontend,
            env: { VITE_API_BASE_URL: 'http://127.0.0.1:5260' },
            url: 'http://127.0.0.1:5175',
            timeout: 90000,
            reuseExistingServer: false
        }
    ]
});
