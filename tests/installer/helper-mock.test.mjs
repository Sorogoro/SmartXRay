// Tests for the embedded Python API helper of deploy/install.sh against a local
// mock of the Jellyfin 12.4 REST API. No real Jellyfin, no network required.
import assert from 'node:assert/strict';
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import {
  MANIFEST_URL,
  MOCK_TOKEN,
  countRequests,
  extractHelper,
  findPython,
  makeTempDir,
  readJsonl,
  runHelper,
  startMock,
} from './helpers.mjs';

const python = findPython().path;
const tmp = makeTempDir('sxr-helper-test-');
const helper = extractHelper(join(tmp, 'helper'));
let checks = 0;
const sensitiveOutputs = [];

function check(condition, message) {
  assert.ok(condition, message);
  checks += 1;
}

function eq(actual, expected, message) {
  assert.deepEqual(actual, expected, message);
  checks += 1;
}

function call(mock, action, options = {}) {
  const result = runHelper({
    python,
    helper,
    action,
    url: mock.url,
    args: options.args || [],
    token: options.token,
    password: options.password,
  });
  sensitiveOutputs.push(result.stdout, result.stderr);
  return result;
}

function pluginDir(stateDir, version = '0.2.0.0', name = 'Smart X-Ray') {
  return join(stateDir, 'data', 'plugins', `${name}_${version}`);
}

async function writeRepos(stateDir, repos) {
  mkdirSync(stateDir, { recursive: true });
  writeFileSync(join(stateDir, 'repos.json'), JSON.stringify(repos, null, 2));
}

async function scenarioOne() {
  const stateDir = join(tmp, 's1');
  const faceHome = join(tmp, 's1-face');
  await writeRepos(stateDir, [
    { Name: 'Jellyfin Stable', Url: 'https://repo.jellyfin.org/files/plugin/manifest.json', Enabled: true },
    { Name: 'Other Repo', Url: 'https://example.invalid/other.json', Enabled: false },
  ]);
  const mock = await startMock({ stateDir, faceHome });
  try {
    let r = call(mock, 'public-info');
    eq(r.status, 0, 'public-info exits 0');
    eq(r.kv.VERSION, '12.4.0.0', 'public-info Version');
    eq(r.kv.WIZARD_COMPLETED, '1', 'public-info wizard completed');

    r = call(mock, 'login', { args: ['--username', 'admin'] });
    eq(r.status, 1, 'login without password fails');
    eq(r.kv.ERROR, 'usage', 'login without password -> usage');

    r = call(mock, 'login', { args: ['--username', 'admin'], password: 'wrong-password-abc' });
    eq(r.status, 1, 'login with wrong password fails');
    eq(r.kv.ERROR, 'auth', 'login with wrong password -> auth');
    check(!r.stdout.includes('wrong-password-abc') && !r.stderr.includes('wrong-password-abc'), 'wrong password is not echoed');

    r = call(mock, 'login', { args: ['--username', 'admin'], password: 'secret' });
    eq(r.status, 0, 'login works');
    eq(r.kv.TOKEN, MOCK_TOKEN, 'login returns token');
    const token = r.kv.TOKEN;

    r = call(mock, 'plugins');
    eq(r.status, 1, 'plugins without token fails');
    eq(r.kv.ERROR, 'auth', 'plugins without token -> auth');

    r = call(mock, 'plugins', { token });
    eq(r.status, 0, 'plugins works');
    eq(r.kv.INSTALLED, '0', 'no plugin installed initially');

    // Dry-run planning: no POST /Repositories.
    r = call(mock, 'ensure-repo', { token, args: ['--manifest-url', MANIFEST_URL, '--dry-run'] });
    eq(r.status, 0, 'ensure-repo dry-run works');
    eq(r.kv.CHANGED, '1', 'dry-run reports changed');
    eq(r.kv.REPO_URL, MANIFEST_URL, 'dry-run effective repo URL');
    eq(countRequests(stateDir, (q) => q.method === 'POST' && q.url === '/Repositories'), 0, 'dry-run does not POST repositories');

    r = call(mock, 'ensure-repo', { token, args: ['--manifest-url', MANIFEST_URL] });
    eq(r.status, 0, 'ensure-repo works');
    eq(r.kv.CHANGED, '1', 'ensure-repo adds missing repository');
    eq(r.kv.REPO_COUNT, '3', 'ensure-repo appends to existing list');
    r = call(mock, 'ensure-repo', { token, args: ['--manifest-url', MANIFEST_URL] });
    eq(r.status, 0, 'ensure-repo second call works');
    eq(r.kv.CHANGED, '0', 'ensure-repo is idempotent');
    eq(countRequests(stateDir, (q) => q.method === 'POST' && q.url === '/Repositories'), 1, 'repository POST happens exactly once');

    const repos = JSON.parse(readFileSync(join(stateDir, 'repos.json'), 'utf8'));
    eq(repos.length, 3, 'existing repositories preserved');
    eq(repos[0], { Name: 'Jellyfin Stable', Url: 'https://repo.jellyfin.org/files/plugin/manifest.json', Enabled: true }, 'first existing repository unchanged');
    eq(repos[1], { Name: 'Other Repo', Url: 'https://example.invalid/other.json', Enabled: false }, 'disabled existing repository unchanged');
    eq(repos[2], { Name: 'Smart X-Ray', Url: MANIFEST_URL, Enabled: true }, 'Smart X-Ray repository appended');

    r = call(mock, 'catalog', { token, args: ['--manifest-url', MANIFEST_URL] });
    eq(r.status, 0, 'catalog works');
    eq(r.kv.FOUND, '1', 'catalog finds Smart X-Ray');
    eq(r.kv.VERSION, '0.2.0.0', 'catalog version');
    eq(r.kv.TARGET_ABI, '12.4.0.0', 'catalog targetAbi');
    eq(r.kv.PACKAGE_NAME, 'Smart X-Ray', 'catalog package name');
    eq(r.kv.REPOSITORY_URL, MANIFEST_URL, 'catalog repository URL');
    eq(r.kv.GUID.toLowerCase(), '1ab62c65-6afb-488d-b0ba-72bba8a91f90', 'catalog GUID');

    r = call(mock, 'catalog', { token, args: ['--manifest-url', MANIFEST_URL, '--version', '0.9.9.9'] });
    eq(r.status, 0, 'catalog with missing pin exits 0');
    eq(r.kv.FOUND, '0', 'catalog with missing pin not found');
    eq(r.kv.REASON, 'pinned_missing', 'catalog pin reason');

    r = call(mock, 'install', { token, args: ['--manifest-url', MANIFEST_URL, '--version', '0.9.9.9'] });
    eq(r.status, 1, 'install with missing pin fails');
    eq(r.kv.ERROR, 'not_found', 'install missing pin -> not_found');
    eq(r.kv.REASON, 'pinned_missing', 'install missing pin reason');

    r = call(mock, 'install', { token, args: ['--manifest-url', MANIFEST_URL, '--version', '0.2.0.0', '--dry-run'] });
    eq(r.status, 0, 'install dry-run works');
    eq(r.kv.WOULD_INSTALL, '1', 'install dry-run reports would install');
    eq(countRequests(stateDir, (q) => q.method === 'POST' && q.url.startsWith('/Packages/Installed/')), 0, 'install dry-run does not POST');
    check(!existsSync(pluginDir(stateDir)), 'install dry-run creates no plugin directory');

    r = call(mock, 'install', { token, args: ['--manifest-url', MANIFEST_URL, '--version', '0.2.0.0'] });
    eq(r.status, 0, 'install works');
    eq(r.kv.INSTALLED, '1', 'install reports success');
    eq(r.kv.VERSION, '0.2.0.0', 'install version');
    const installPosts = readJsonl(join(stateDir, 'requests.jsonl')).filter((q) => q.method === 'POST' && q.url.startsWith('/Packages/Installed/'));
    eq(installPosts.length, 1, 'one install POST');
    const installUrl = installPosts[0].url;
    check(installUrl.startsWith('/Packages/Installed/Smart%20X-Ray?'), `install URL encodes package name: ${installUrl}`);
    check(installUrl.includes('assemblyGuid=1ab62c65-6afb-488d-b0ba-72bba8a91f90'), 'install passes assemblyGuid');
    check(installUrl.includes('version=0.2.0.0'), 'install passes version');
    check(installUrl.includes(`repositoryUrl=${encodeURIComponent(MANIFEST_URL)}`), 'install passes repositoryUrl');
    check(existsSync(join(pluginDir(stateDir), 'Jellyfin.Plugin.SmartXRay.dll')), 'install creates plugin DLL');
    check(existsSync(join(pluginDir(stateDir), 'face-worker', 'setup.sh')), 'install creates face-worker/setup.sh');

    // Before "restart" the plugin is pending; after the marker it is Active.
    r = call(mock, 'plugins', { token });
    eq(r.status, 0, 'plugins after install works');
    eq(r.kv.INSTALLED, '1', 'plugin visible after install');
    eq(r.kv.STATUS, 'Restart', 'plugin status before restart');
    writeFileSync(join(stateDir, 'restarted'), '');
    r = call(mock, 'plugins', { token });
    eq(r.kv.STATUS, 'Active', 'plugin status after restart');
    eq(r.kv.VERSION, '0.2.0.0', 'installed plugin version');

    r = call(mock, 'admin', { token });
    eq(r.status, 0, 'admin endpoint reachable');
    eq(r.kv.FACE_READY, '0', 'faceReady false without face files');
    mkdirSync(join(faceHome, 'venv', 'bin'), { recursive: true });
    mkdirSync(join(faceHome, 'models'), { recursive: true });
    writeFileSync(join(faceHome, 'venv', 'bin', 'python'), '');
    writeFileSync(join(faceHome, 'models', 'face_detection_yunet_2023mar.onnx'), 'x');
    writeFileSync(join(faceHome, 'models', 'face_recognition_sface_2021dec.onnx'), 'x');
    r = call(mock, 'admin', { token });
    eq(r.status, 0, 'admin endpoint reachable with face files');
    eq(r.kv.FACE_READY, '1', 'faceReady true with venv and models');

    r = call(mock, 'logout', { token });
    eq(r.status, 0, 'logout works');
    eq(r.kv.LOGGED_OUT, '1', 'logout reports success');
    r = call(mock, 'plugins', { token });
    eq(r.status, 1, 'token invalid after logout');
    eq(r.kv.ERROR, 'auth', 'token invalid after logout -> auth');
  } finally {
    await mock.stop();
  }
}

async function scenarioTwo() {
  // Existing repository with same URL ignoring trailing slash and case, disabled.
  const stateDir = join(tmp, 's2');
  await writeRepos(stateDir, [{ Name: 'Smart X-Ray Mirror', Url: `${MANIFEST_URL}/`, Enabled: false }]);
  const mock = await startMock({ stateDir });
  try {
    let r = call(mock, 'login', { args: ['--username', 'admin'], password: 'secret' });
    eq(r.status, 0, 's2 login');
    const token = r.kv.TOKEN;
    r = call(mock, 'ensure-repo', { token, args: ['--manifest-url', MANIFEST_URL] });
    eq(r.status, 0, 's2 ensure-repo');
    eq(r.kv.CHANGED, '1', 'disabled matching repository is enabled');
    eq(r.kv.REPO_COUNT, '1', 'no duplicate repository added');
    eq(r.kv.REPO_URL, `${MANIFEST_URL}/`, 'effective URL is the configured URL');
    const repos = JSON.parse(readFileSync(join(stateDir, 'repos.json'), 'utf8'));
    eq(repos[0].Enabled, true, 'existing repository enabled');
    eq(repos[0].Name, 'Smart X-Ray Mirror', 'existing repository name preserved');
    r = call(mock, 'ensure-repo', { token, args: ['--manifest-url', MANIFEST_URL] });
    eq(r.kv.CHANGED, '0', 'second ensure-repo is a no-op');
    r = call(mock, 'catalog', { token, args: ['--manifest-url', MANIFEST_URL] });
    eq(r.status, 0, 's2 catalog');
    eq(r.kv.FOUND, '1', 's2 catalog found');
    eq(r.kv.REPOSITORY_URL, `${MANIFEST_URL}/`, 's2 catalog uses effective URL');
    r = call(mock, 'install', { token, args: ['--manifest-url', MANIFEST_URL, '--version', '0.2.0.0'] });
    eq(r.status, 0, 's2 install works with effective URL');
    eq(r.kv.INSTALLED, '1', 's2 install success');
  } finally {
    await mock.stop();
  }
}

async function scenarioThree() {
  // Server too old for targetAbi 12.4.0.0.
  const stateDir = join(tmp, 's3');
  await writeRepos(stateDir, [{ Name: 'Smart X-Ray', Url: MANIFEST_URL, Enabled: true }]);
  const mock = await startMock({ stateDir, serverVersion: '12.3.0.0' });
  try {
    let r = call(mock, 'login', { args: ['--username', 'admin'], password: 'secret' });
    const token = r.kv.TOKEN;
    r = call(mock, 'catalog', { token, args: ['--manifest-url', MANIFEST_URL] });
    eq(r.status, 0, 's3 catalog exits 0');
    eq(r.kv.FOUND, '0', 'incompatible ABI not offered');
    eq(r.kv.REASON, 'no_compatible', 'incompatible ABI reason');
    r = call(mock, 'install', { token, args: ['--manifest-url', MANIFEST_URL] });
    eq(r.status, 1, 's3 install fails');
    eq(r.kv.ERROR, 'not_found', 's3 install not_found');
    eq(r.kv.REASON, 'no_compatible', 's3 install reason');
  } finally {
    await mock.stop();
  }
}

async function scenarioFour() {
  // Repository not configured yet: catalog/install must not invent data.
  const stateDir = join(tmp, 's4');
  await writeRepos(stateDir, []);
  const mock = await startMock({ stateDir });
  try {
    let r = call(mock, 'login', { args: ['--username', 'admin'], password: 'secret' });
    const token = r.kv.TOKEN;
    r = call(mock, 'catalog', { token, args: ['--manifest-url', MANIFEST_URL] });
    eq(r.status, 0, 's4 catalog exits 0');
    eq(r.kv.FOUND, '0', 's4 catalog not found');
    eq(r.kv.REASON, 'no_repo', 's4 catalog reason');
    r = call(mock, 'install', { token, args: ['--manifest-url', MANIFEST_URL] });
    eq(r.status, 1, 's4 install fails');
    eq(r.kv.ERROR, 'not_found', 's4 install not_found');
    eq(r.kv.REASON, 'no_repo', 's4 install reason');
  } finally {
    await mock.stop();
  }
}

async function scenarioFive() {
  // Incomplete startup wizard is visible through public-info.
  const stateDir = join(tmp, 's5');
  await writeRepos(stateDir, []);
  const mock = await startMock({ stateDir, wizardIncomplete: true });
  try {
    const r = call(mock, 'public-info');
    eq(r.status, 0, 's5 public-info');
    eq(r.kv.WIZARD_COMPLETED, '0', 'wizard incomplete reported');
  } finally {
    await mock.stop();
  }
}

try {
  await scenarioOne();
  await scenarioTwo();
  await scenarioThree();
  await scenarioFour();
  await scenarioFive();
  // The installer never prints credentials; the helper must not print the
  // password anywhere either (tokens are only returned to the caller on stdout).
  for (const output of sensitiveOutputs) {
    check(!output.includes('wrong-password-abc'), 'test password never appears in helper output');
  }
  check(!readFileSync(join(tmp, 's1', 'requests.jsonl'), 'utf8').includes('secret'), 'request log contains no password');
  console.log(`HELPER_MOCK_TESTS_OK (${checks} checks)`);
} catch (error) {
  console.error('HELPER_MOCK_TESTS_FAILED:', error && error.stack ? error.stack : error);
  console.error('Temporary directory:', tmp);
  process.exitCode = 1;
}
