#!/usr/bin/env node
// Run all installer checks sequentially:
//   1. bash -n (deploy/install.sh, test stubs)
//   2. embedded API helper against the Jellyfin mock
//   3. full bash orchestration in a sandbox (stubbed systemd/docker/Jellyfin)
//   4. embedded API helper against a real local Jellyfin 12.4 (optional; skipped
//      automatically when the binary is missing, or with --no-real)
//
// Usage: node tests/installer/run-all.mjs [--no-real]
import { spawnSync } from 'node:child_process';
import { existsSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { HERE, INSTALLER, STUBS, findBash, toMsys } from './helpers.mjs';

const noReal = process.argv.includes('--no-real') || process.env.SXR_SKIP_REAL_JELLYFIN === '1';
const bash = findBash();
const results = [];

function run(name, command, commandArgs, timeout = 300000) {
  console.log(`\n=== ${name} ===`);
  const started = Date.now();
  const result = spawnSync(command, commandArgs, { stdio: 'inherit', env: process.env, timeout });
  const passed = result.status === 0;
  if (result.error) console.error(`  ${result.error.message}`);
  if (result.signal) console.error(`  terminated by signal ${result.signal}`);
  console.log(`${passed ? 'PASS' : 'FAIL'} ${name} (${((Date.now() - started) / 1000).toFixed(1)}s)`);
  results.push({ name, passed });
  return passed;
}

for (const script of [INSTALLER, ...readdirSync(STUBS).map((name) => join(STUBS, name))]) {
  run(`bash -n ${script.replace(`${HERE}/`, '').replace(/\\/g, '/')}`, bash, ['-n', toMsys(script)]);
}

for (const test of ['helper-mock.test.mjs', 'e2e-sandbox.mjs']) {
  run(test, process.execPath, [join(HERE, test)], 300000);
}

if (noReal) {
  console.log('\n=== api-real-jellyfin.mjs (übersprungen: --no-real) ===');
  results.push({ name: 'api-real-jellyfin.mjs (skipped)', passed: true });
} else {
  run('api-real-jellyfin.mjs', process.execPath, [join(HERE, 'api-real-jellyfin.mjs')], 600000);
}

const failed = results.filter((entry) => !entry.passed);
console.log('\n================ SUMMARY ================');
for (const entry of results) console.log(`${entry.passed ? 'ok  ' : 'FAIL'} ${entry.name}`);
console.log(`${results.length - failed.length}/${results.length} checks passed`);
if (failed.length > 0) process.exitCode = 1;
