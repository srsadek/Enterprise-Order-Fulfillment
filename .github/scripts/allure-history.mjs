import { existsSync, mkdirSync, readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

const temp = process.env.RUNNER_TEMP;
const historyDir = join(temp, 'history');
const file = join(historyDir, 'history.jsonl');
const cutoff = Date.now() - 30 * 24 * 60 * 60 * 1000;
const runs = existsSync(file)
    ? readFileSync(file, 'utf8').split(/\r?\n/).filter(Boolean).map(line => JSON.parse(line))
        .filter(run => run.timestamp >= cutoff)
    : [];

if (process.argv[2] === 'prepare') {
    mkdirSync(historyDir, { recursive: true });
    writeFileSync(file, runs.map(run => JSON.stringify(run) + '\n').join(''));
    console.log(`Found ${runs.length} previous runs in the last 30 days.`);

    // Give the three validation examples distinct titles without exposing the request parameters.
    const results = join(temp, 'allure-results');
    for (const entry of readdirSync(results).filter(name => name.endsWith('-result.json'))) {
        const path = join(results, entry);
        const result = JSON.parse(readFileSync(path, 'utf8'));
        if (!result.name.includes('<problem>')) continue;
        const problem = result.parameters?.find(parameter => parameter.name === 'problem');
        if (problem) {
            result.name = result.name.replace('<problem>', problem.value.replace(/^"|"$/g, ''));
            writeFileSync(path, JSON.stringify(result));
        }
    }
} else if (process.argv[2] === 'summary') {
    const { stats } = JSON.parse(readFileSync(join(temp, 'allure-report', 'summary.json'), 'utf8'));
    console.log('### Reqnroll E2E results');
    console.log(`Total ${stats.total} | Passed ${stats.passed ?? 0} | Failed ${stats.failed ?? 0} | Broken ${stats.broken ?? 0} | Skipped ${stats.skipped ?? 0}`);
    console.log(`\n[Download standalone Allure report](${process.env.REPORT_URL})`);

    // Each history key identifies a scenario and its example parameters. Ignore retries within a run.
    const scenarios = new Map();
    for (const run of runs) {
        for (const [id, test] of Object.entries(run.testResults)) {
            const row = scenarios.get(id) ?? { passed: 0, failed: 0, broken: 0, skipped: 0, unknown: 0 };
            row.name = test.name.replace(/[\r\n|<>`]/g, ' ');
            const status = ['passed', 'failed', 'broken', 'skipped'].includes(test.status) ? test.status : 'unknown';
            row[status]++;
            scenarios.set(id, row);
        }
    }

    console.log(`\n### Last 30 days including this run (${runs.length} runs)\n`);
    console.log('| Scenario | Passed | Failed | Broken | Skipped | Unknown |');
    console.log('| --- | ---: | ---: | ---: | ---: | ---: |');
    const rows = [...scenarios.values()].sort((a, b) => b.failed - a.failed || b.broken - a.broken || a.name.localeCompare(b.name));
    for (const row of rows) {
        console.log(`| ${row.name} | ${row.passed} | ${row.failed} | ${row.broken} | ${row.skipped} | ${row.unknown} |`);
    }
}
