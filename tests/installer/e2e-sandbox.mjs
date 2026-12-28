// End-to-end sandbox test of deploy/install.sh.
//
// The installer runs under Git Bash (or any bash) on this machine while its
// system-facing commands (systemctl, runuser, flock, docker) are stubbed and
// system paths are redirected with SXR_INSTALLER_TEST_ROOT. Jellyfin itself is
// mocked (tests/installer/mock_jellyfin.mjs). This exercises the complete bash
// orchestration: login via a TTY fixture, repository merge, install request,
// setup.sh execution from the installed plugin directory, drop-in, restarts,
// verification, stale-folder backup, TMDb detection, idempotency and dry-run.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { randomBytes } from 'node:crypto';
import {
  chmodSync,
  existsSync,
  mkdirSync,
  readFileSync,
  readdirSync,
  statSync,
  writeFileSync,
} from 'node:fs';
import { delimiter, join } from 'node:path';
import {
  INSTALLER,
  MANIFEST_URL,
  MOCK_TOKEN,
  copyStubs,
  findBash,
  findPython,
  makeTempDir,
  readJsonl,
  startMock,
  toMsys,
} from './helpers.mjs';

const bash = findBash();
const python = findPython().path;
const pyMsys = toMsys(python);
const tmpRoot = makeTempDir('sxr-e2e-');
let checks = 0;

function ok(condition, message) {
  assert.ok(condition, message);
  checks += 1;
}

function eq(actual, expected, message) {
  assert.deepEqual(actual, expected, message);
  checks += 1;
}

function writeFile(path, content, mode) {
  mkdirSync(join(path, '..'), { recursive: true });
  writeFileSync(path, content);
  if (mode !== undefined) chmodSync(path, mode);
}

function readLines(file) {
  if (!existsSync(file)) return [];
  return readFileSync(file, 'utf8').split(/\r?\n/).filter(Boolean);
}

function walkFiles(dir) {
  const out = [];
  if (!existsSync(dir)) return out;
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    const full = join(dir, entry.name);
    if (entry.isDirectory()) out.push(...walkFiles(full));
    else if (entry.isFile()) out.push(full);
  }
  return out;
}

function walkDirsNamed(dir, name) {
  const out = [];
  if (!existsSync(dir)) return out;
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    if (!entry.isDirectory()) continue;
    const full = join(dir, entry.name);
    if (entry.name === name) out.push(full);
    out.push(...walkDirsNamed(full, name));
  }
  return out;
}

function makeSandbox(name, options = {}) {
  const sandbox = makeTempDir(`sxr-e2e-${name}-`);
  const ttyDir = makeTempDir('sxr-e2e-tty-');
  const password = options.password || `e2e-admin-${randomBytes(8).toString('hex')}`;
  const ttyFile = join(ttyDir, 'tty');
  writeFileSync(ttyFile, `admin\n${password}\n`, { mode: 0o600 });
  const binDir = join(sandbox, 'bin');
  copyStubs(binDir);
  for (const rel of ['etc/systemd/system', 'etc/jellyfin', 'etc/default', 'data/plugins', 'var/log', 'run', 'opt']) {
    mkdirSync(join(sandbox, rel), { recursive: true });
  }
  writeFileSync(join(sandbox, 'etc', 'os-release'), 'ID=ubuntu\nVERSION_ID="24.04"\nID_LIKE=debian\nPRETTY_NAME="Ubuntu 24.04 LTS (test sandbox)"\n');
  writeFileSync(
    join(sandbox, 'etc', 'default', 'jellyfin'),
    `JELLYFIN_DATA_DIR="${toMsys(join(sandbox, 'data'))}"\nJELLYFIN_CONFIG_DIR="${toMsys(join(sandbox, 'etc', 'jellyfin'))}"\n`,
  );
  writeFileSync(join(sandbox, 'etc', 'default', 'unrelated'), 'KEEP=1\n');
  if (options.unitPresent !== false) writeFileSync(join(sandbox, 'unit-present'), '');
  if (options.serviceActive !== false) writeFileSync(join(sandbox, 'service-active'), '');
  if (options.dockerRunning) writeFileSync(join(sandbox, 'docker-running'), '');
  const initialRepos = options.repos || [
    { Name: 'Jellyfin Stable', Url: 'https://repo.jellyfin.org/files/plugin/manifest.json', Enabled: true },
    { Name: 'Other Repo', Url: 'https://example.invalid/other.json', Enabled: false },
  ];
  writeFileSync(join(sandbox, 'repos.json'), `${JSON.stringify(initialRepos, null, 2)}\n`);
  if (options.oldPlugin) {
    const oldDir = join(sandbox, 'data', 'plugins', 'SmartXRay_0.1.0.0');
    writeFile(join(oldDir, 'Jellyfin.Plugin.SmartXRay.dll'), 'old-plugin-dll\n');
    writeFile(join(oldDir, 'meta.json'), '{"guid":"1ab62c65-6afb-488d-b0ba-72bba8a91f90","version":"0.1.0.0"}\n');
    writeFileSync(join(sandbox, 'restarted'), '');
  }
  return {
    sandbox,
    ttyDir,
    ttyFile,
    binDir,
    password,
    faceHomeWindows: join(sandbox, 'opt', 'smart-xray', 'face'),
    faceHomeMsys: toMsys(join(sandbox, 'opt', 'smart-xray', 'face')),
    dataDirWindows: join(sandbox, 'data'),
    dropinWindows: join(sandbox, 'etc', 'systemd', 'system', 'jellyfin.service.d', 'smart-xray.conf'),
  };
}

function commonArgs() {
  return ['--python', pyMsys, '--apt', 'no', '--yes'];
}

function setNetworkXml(ctx, port) {
  writeFileSync(
    join(ctx.sandbox, 'etc', 'jellyfin', 'network.xml'),
    `<NetworkConfiguration><InternalHttpPort>${port}</InternalHttpPort><LocalNetworkAddresses><string>127.0.0.1</string></LocalNetworkAddresses><AutoDiscovery>false</AutoDiscovery><EnableRemoteAccess>false</EnableRemoteAccess><EnableUPnP>false</EnableUPnP></NetworkConfiguration>\n`,
  );
}

function runInstaller(ctx, args, extraEnv = {}) {
  const env = {
    ...process.env,
    SXR_INSTALLER_TEST_ROOT: toMsys(ctx.sandbox),
    SXR_INSTALLER_TTY: toMsys(ctx.ttyFile),
    SXR_TEST_STATE: toMsys(ctx.sandbox),
    PATH: `${ctx.binDir}${delimiter}${process.env.PATH || ''}`,
    NO_COLOR: '1',
    ...extraEnv,
  };
  delete env.SXR_JELLYFIN_TOKEN;
  delete env.SXR_ADMIN_PASSWORD;
  const result = spawnSync(bash, [toMsys(INSTALLER), ...args], {
    encoding: 'utf8',
    env,
    timeout: 240000,
    cwd: process.cwd(),
  });
  return {
    status: result.status,
    signal: result.signal,
    stdout: result.stdout || '',
    stderr: result.stderr || '',
    output: `${result.stdout || ''}${result.stderr || ''}`,
    error: result.error,
  };
}

async function startSandboxMock(ctx, options = {}) {
  return startMock({
    stateDir: ctx.sandbox,
    dataDir: join(ctx.sandbox, 'data'),
    faceHome: ctx.faceHomeWindows,
    manifestUrl: MANIFEST_URL,
    adminUser: 'admin',
    adminPassword: ctx.password,
    serverVersion: '12.4.0.0',
    pluginVersion: '0.2.0.0',
    pluginName: 'Smart X-Ray',
    ...options,
  });
}

function logFile(ctx) {
  return join(ctx.sandbox, 'var', 'log', 'smart-xray-installer.log');
}

function requestCount(ctx, predicate) {
  return readJsonl(join(ctx.sandbox, 'requests.jsonl')).filter(predicate).length;
}

function backupDirs(ctx) {
  return walkDirsNamed(join(ctx.sandbox, 'var', 'backups', 'smart-xray-installer'), 'SmartXRay_0.1.0.0');
}

function assertNoSecrets(ctx, result, secrets, label) {
  const log = existsSync(logFile(ctx)) ? readFileSync(logFile(ctx), 'utf8') : '';
  for (const [name, secret] of Object.entries(secrets)) {
    ok(!result.output.includes(secret), `${label}: stdout/stderr does not contain ${name}`);
    ok(!log.includes(secret), `${label}: log does not contain ${name}`);
  }
  // No installer-written file inside the sandbox may contain credentials.
  for (const file of walkFiles(ctx.sandbox)) {
    const content = readFileSync(file, 'utf8');
    for (const [name, secret] of Object.entries(secrets)) {
      ok(!content.includes(secret), `${label}: ${file} does not contain ${name}`);
    }
  }
}

function dropinPath(ctx) {
  return join(ctx.sandbox, 'etc', 'systemd', 'system', 'jellyfin.service.d', 'smart-xray.conf');
}

async function testFullFlow() {
  const ctx = makeSandbox('full', { oldPlugin: true });
  const mock = await startSandboxMock(ctx);
  setNetworkXml(ctx, mock.port);
  try {
    const r1 = runInstaller(ctx, commonArgs());
    if (r1.status !== 0) {
      console.error('--- first run output ---\n', r1.output);
      console.error('--- installer log ---\n', existsSync(logFile(ctx)) ? readFileSync(logFile(ctx), 'utf8') : '(none)');
    }
    eq(r1.status, 0, 'first run exits 0');
    ok(r1.output.includes('Admin-Anmeldung erfolgreich'), 'admin login succeeded');
    ok(r1.output.includes('Plugin-Repository ergänzt/aktiviert'), 'repository was added');
    ok(r1.output.includes('Plugin-Dateien vorhanden'), 'plugin files were found');
    ok(r1.output.includes('faceReady=true'), 'faceReady verified');
    ok(r1.output.includes('Worker-Smoke-Test als Dienstbenutzer'), 'worker smoke test ran as service user');
    ok(r1.output.includes('TMDb-API-Schlüssel gefunden: nein'), 'TMDb result (no key) printed');
    ok(r1.output.includes('Zusammenfassung'), 'summary printed');

    // Repository merge preserved existing entries.
    const repos = JSON.parse(readFileSync(join(ctx.sandbox, 'repos.json'), 'utf8'));
    eq(repos.length, 3, 'repository list appended');
    eq(repos[0], { Name: 'Jellyfin Stable', Url: 'https://repo.jellyfin.org/files/plugin/manifest.json', Enabled: true }, 'existing enabled repo preserved');
    eq(repos[1], { Name: 'Other Repo', Url: 'https://example.invalid/other.json', Enabled: false }, 'existing disabled repo preserved');
    eq(repos[2], { Name: 'Smart X-Ray', Url: MANIFEST_URL, Enabled: true }, 'Smart X-Ray repo added');

    // Plugin installed into the Jellyfin API target folder; old folder backed up.
    const targetDir = join(ctx.sandbox, 'data', 'plugins', 'Smart X-Ray_0.2.0.0');
    ok(existsSync(join(targetDir, 'Jellyfin.Plugin.SmartXRay.dll')), 'new plugin version installed');
    ok(existsSync(join(targetDir, 'face-worker', 'setup.sh')), 'installed package contains face-worker/setup.sh');
    ok(!existsSync(join(ctx.sandbox, 'data', 'plugins', 'SmartXRay_0.1.0.0')), 'old plugin folder removed from plugins');
    const backups = backupDirs(ctx);
    eq(backups.length, 1, 'old plugin folder moved to backup');
    ok(existsSync(join(backups[0], 'Jellyfin.Plugin.SmartXRay.dll')), 'backup contains old plugin');

    // Face setup ran from the installed plugin folder into the configured target.
    ok(existsSync(join(ctx.faceHomeWindows, 'venv', 'bin', 'python')), 'face venv (mock) created');
    ok(existsSync(join(ctx.faceHomeWindows, 'models', 'face_detection_yunet_2023mar.onnx')), 'yunet model (mock) present');
    ok(existsSync(join(ctx.faceHomeWindows, 'models', 'face_recognition_sface_2021dec.onnx')), 'sface model (mock) present');

    // Drop-in content and effective environment.
    const dropin = readFileSync(dropinPath(ctx), 'utf8');
    ok(dropin.includes('[Service]'), 'drop-in has [Service]');
    ok(dropin.includes(`Environment="SMARTXRAY_FACE_HOME=${ctx.faceHomeMsys}"`), 'drop-in sets SMARTXRAY_FACE_HOME to the face target');
    eq(readFileSync(join(ctx.sandbox, 'effective-env'), 'utf8').trim(), ctx.faceHomeMsys, 'service environment after restart');
    ok(r1.output.includes('SMARTXRAY_FACE_HOME ist im Jellyfin-Dienst wirksam'), 'effective env verified');

    // systemd/system interaction counts.
    const restarts = readLines(join(ctx.sandbox, 'restarts.log'));
    eq(restarts.length, 2, 'two restarts: after repo change and after install/drop-in');
    ok(restarts.every((line) => line.includes('jellyfin.service')), 'restarts target jellyfin.service');
    const systemctlLog = readFileSync(join(ctx.sandbox, 'systemctl.log'), 'utf8');
    ok(systemctlLog.includes('daemon-reload'), 'daemon-reload called');
    const runuserLog = readFileSync(join(ctx.sandbox, 'runuser.log'), 'utf8');
    ok(runuserLog.includes('face-worker/worker.py') && runuserLog.includes('--threads 1 --memory-mb 512'), 'worker smoke test ran as service user with expected arguments');
    ok(runuserLog.includes('test -x'), 'service-user read/execute checks ran');

    // API request counts.
    eq(requestCount(ctx, (q) => q.method === 'POST' && q.url === '/Repositories'), 1, 'one POST /Repositories');
    eq(requestCount(ctx, (q) => q.method === 'POST' && q.url.startsWith('/Packages/Installed/')), 1, 'one install POST');
    const installPost = readJsonl(join(ctx.sandbox, 'requests.jsonl')).find((q) => q.method === 'POST' && q.url.startsWith('/Packages/Installed/'));
    ok(installPost.url.startsWith('/Packages/Installed/Smart%20X-Ray?'), 'install endpoint and encoded name used');
    ok(installPost.url.includes('version=0.2.0.0') && installPost.url.includes('repositoryUrl='), 'install query includes version and repositoryUrl');
    // The installer must not enable face recognition or change any plugin setting.
    eq(requestCount(ctx, (q) => q.method === 'POST' && (q.url.startsWith('/SmartXRay') || q.url.includes('/Configuration'))), 0, 'installer never changes Smart X-Ray settings');
    eq(requestCount(ctx, (q) => q.method === 'POST' && q.url.startsWith('/Plugins/')), 0, 'installer never enables/disables plugins via settings endpoints');

    // No secrets anywhere: password, session token.
    assertNoSecrets(ctx, r1, { password: ctx.password, token: MOCK_TOKEN }, 'first run');
    if (process.platform !== 'win32') {
      eq(statSync(logFile(ctx)).mode & 0o077, 0, 'log file is not accessible to group/others (0640 or stricter)');
    }

    // --- second run: idempotent, no restart, TMDb key detected in read-only mode ---
    const tmdbSecret = `tmdb-secret-${randomBytes(6).toString('hex')}`;
    writeFile(
      join(ctx.sandbox, 'data', 'plugins', 'configurations', 'Jellyfin.Plugin.Tmdb.xml'),
      `<?xml version="1.0" encoding="utf-8"?>\n<PluginConfiguration><TmdbApiKey>${tmdbSecret}</TmdbApiKey><Language>de</Language></PluginConfiguration>\n`,
    );
    const dropinBefore = readFileSync(dropinPath(ctx), 'utf8');
    const requestsBefore = readJsonl(join(ctx.sandbox, 'requests.jsonl')).length;
    const restartsBefore = readLines(join(ctx.sandbox, 'restarts.log')).length;
    const backupsBefore = backupDirs(ctx).length;
    const logSizeBefore = statSync(logFile(ctx)).size;

    const r2 = runInstaller(ctx, commonArgs());
    if (r2.status !== 0) console.error('--- second run output ---\n', r2.output);
    eq(r2.status, 0, 'second run exits 0');
    ok(r2.output.includes('bereits installiert'), 'second run reports plugin already installed');
    ok(r2.output.includes('Kein Neustart erforderlich'), 'second run requires no restart');
    ok(r2.output.includes('TMDb-API-Schlüssel gefunden: ja'), 'TMDb key detected (ja)');
    ok(!r2.output.includes(tmdbSecret), 'TMDb key value never printed');
    ok(!r2.output.includes('Jellyfin.Plugin.Tmdb.xml'), 'TMDb config file path is not printed');
    eq(readJsonl(join(ctx.sandbox, 'requests.jsonl')).filter((q) => q.method === 'POST' && q.url === '/Repositories').length, 1, 'second run does not POST /Repositories');
    eq(readJsonl(join(ctx.sandbox, 'requests.jsonl')).filter((q) => q.method === 'POST' && q.url.startsWith('/Packages/Installed/')).length, 1, 'second run does not install again');
    eq(readLines(join(ctx.sandbox, 'restarts.log')).length, restartsBefore, 'second run does not restart');
    eq(backupDirs(ctx).length, backupsBefore, 'second run creates no new backup');
    eq(readFileSync(dropinPath(ctx), 'utf8'), dropinBefore, 'second run leaves drop-in unchanged');
    ok(statSync(logFile(ctx)).size > logSizeBefore, 'second run appends to log');
    const log2 = readFileSync(logFile(ctx), 'utf8');
    ok(log2.includes('TMDb-API-Schlüssel gefunden: ja'), 'TMDb result is logged without the value');
    ok(!log2.includes(tmdbSecret), 'TMDb key value never logged');
    ok(!log2.includes('Jellyfin.Plugin.Tmdb.xml'), 'TMDb config file path never logged');
    // The key exists only in its own plugin configuration file (test fixture),
    // nowhere else in the sandbox; the installer must not copy or log it.
    for (const file of walkFiles(ctx.sandbox)) {
      if (file.endsWith('Jellyfin.Plugin.Tmdb.xml')) continue;
      ok(!readFileSync(file, 'utf8').includes(tmdbSecret), `TMDb key not copied to ${file}`);
    }
    assertNoSecrets(ctx, r2, { password: ctx.password, token: MOCK_TOKEN }, 'second run');

    // --- third run: dry-run is read-only ---
    const tmdbXml = join(ctx.sandbox, 'data', 'plugins', 'configurations', 'Jellyfin.Plugin.Tmdb.xml');
    const tmdbXmlBefore = readFileSync(tmdbXml, 'utf8');
    const dropinBeforeDry = readFileSync(dropinPath(ctx), 'utf8');
    const dryCounts = {
      requests: readJsonl(join(ctx.sandbox, 'requests.jsonl')).length,
      restarts: readLines(join(ctx.sandbox, 'restarts.log')).length,
      backups: backupDirs(ctx).length,
      log: statSync(logFile(ctx)).size,
    };
    const r3 = runInstaller(ctx, [...commonArgs(), '--dry-run']);
    if (r3.status !== 0) console.error('--- dry-run output ---\n', r3.output);
    eq(r3.status, 0, 'dry-run exits 0');
    ok(r3.output.includes('Trockenlauf'), 'dry-run announces itself');
    ok(r3.output.includes('TMDb-API-Schlüssel gefunden: ja'), 'dry-run prints TMDb result (read-only)');
    eq(readJsonl(join(ctx.sandbox, 'requests.jsonl')).filter((q) => q.method === 'POST' && q.url === '/Repositories').length, 1, 'dry-run does not POST /Repositories');
    eq(readJsonl(join(ctx.sandbox, 'requests.jsonl')).filter((q) => q.method === 'POST' && q.url.startsWith('/Packages/Installed/')).length, 1, 'dry-run does not install');
    eq(readLines(join(ctx.sandbox, 'restarts.log')).length, dryCounts.restarts, 'dry-run does not restart');
    eq(backupDirs(ctx).length, dryCounts.backups, 'dry-run creates no backup');
    eq(readFileSync(dropinPath(ctx), 'utf8'), dropinBeforeDry, 'dry-run leaves drop-in unchanged');
    eq(readFileSync(tmdbXml, 'utf8'), tmdbXmlBefore, 'dry-run leaves TMDb configuration unchanged');
    eq(statSync(logFile(ctx)).size, dryCounts.log, 'dry-run does not write the default log file');
    assertNoSecrets(ctx, r3, { password: ctx.password, token: MOCK_TOKEN }, 'dry-run');
  } finally {
    await mock.stop();
  }
}

async function testWrongPassword() {
  const ctx = makeSandbox('wrongpw');
  const mock = await startSandboxMock(ctx);
  setNetworkXml(ctx, mock.port);
  const wrongPassword = `wrong-${randomBytes(8).toString('hex')}`;
  writeFileSync(ctx.ttyFile, `admin\n${wrongPassword}\n`, { mode: 0o600 });
  try {
    const r = runInstaller(ctx, commonArgs());
    if (r.status !== 4) console.error('--- wrong password output ---\n', r.output);
    eq(r.status, 4, 'wrong password exits 4');
    ok(r.output.includes('Admin-Anmeldung fehlgeschlagen'), 'wrong password message shown');
    ok(!r.output.includes(wrongPassword), 'wrong password not echoed');
    eq(requestCount(ctx, (q) => q.method === 'POST' && q.url === '/Repositories'), 0, 'wrong password: no repository change');
    eq(requestCount(ctx, (q) => q.method === 'POST' && q.url.startsWith('/Packages/Installed/')), 0, 'wrong password: no plugin install');
    ok(!existsSync(dropinPath(ctx)), 'wrong password: no drop-in written');
    eq(backupDirs(ctx).length, 0, 'wrong password: no backup created');
    assertNoSecrets(ctx, r, { password: wrongPassword, token: MOCK_TOKEN }, 'wrong password run');
  } finally {
    await mock.stop();
  }
}

async function testDockerRejected() {
  const ctx = makeSandbox('docker', { unitPresent: false, serviceActive: false, dockerRunning: true });
  // No network.xml, no mock: the installer must stop before any API call.
  const r = runInstaller(ctx, commonArgs());
  if (r.status !== 3) console.error('--- docker output ---\n', r.output);
  eq(r.status, 3, 'docker detected -> exit 3');
  ok(r.output.includes('Docker/Container erkannt'), 'Docker hint printed');
  ok(r.output.includes('abgeleitetes Image'), 'Docker hint explains derived image requirement');
  ok(!existsSync(dropinPath(ctx)), 'docker: no drop-in written');
  ok(!existsSync(ctx.faceHomeWindows), 'docker: no face setup');
  ok(!existsSync(join(ctx.sandbox, 'requests.jsonl')), 'docker: no Jellyfin API requests');
}

async function testSkipFace() {
  const ctx = makeSandbox('skipface');
  const mock = await startSandboxMock(ctx);
  setNetworkXml(ctx, mock.port);
  try {
    const r = runInstaller(ctx, [...commonArgs(), '--skip-face']);
    if (r.status !== 0) console.error('--- skip-face output ---\n', r.output);
    eq(r.status, 0, 'skip-face run exits 0');
    ok(existsSync(join(ctx.sandbox, 'data', 'plugins', 'Smart X-Ray_0.2.0.0', 'Jellyfin.Plugin.SmartXRay.dll')), 'skip-face: plugin installed');
    ok(!existsSync(dropinPath(ctx)), 'skip-face: no drop-in written');
    ok(!existsSync(ctx.faceHomeWindows), 'skip-face: no face target created');
    ok(r.output.includes('nicht eingerichtet'), 'skip-face: summary says face not configured');
    ok(r.output.includes('TMDb-API-Schlüssel gefunden: nein'), 'skip-face: TMDb result printed');
    const restarts = readLines(join(ctx.sandbox, 'restarts.log'));
    eq(restarts.length, 2, 'skip-face: repo and plugin restarts');
    eq(requestCount(ctx, (q) => q.method === 'POST' && q.url.startsWith('/Packages/Installed/')), 1, 'skip-face: plugin installed via API');
    assertNoSecrets(ctx, r, { password: ctx.password, token: MOCK_TOKEN }, 'skip-face run');
  } finally {
    await mock.stop();
  }
}

async function testDropinConflict() {
  const ctx = makeSandbox('conflict');
  const conflictFile = join(ctx.sandbox, 'etc', 'systemd', 'system', 'jellyfin.service.d', 'zz-other.conf');
  writeFile(conflictFile, '[Service]\nEnvironment="SMARTXRAY_FACE_HOME=/srv/other-face"\n');
  const r = runInstaller(ctx, commonArgs());
  if (r.status !== 8) console.error('--- conflict output ---\n', r.output);
  eq(r.status, 8, 'later drop-in defining SMARTXRAY_FACE_HOME aborts (exit 8)');
  ok(r.output.includes('wird nach smart-xray.conf geladen'), 'conflict message names the ordering problem');
  ok(!existsSync(dropinPath(ctx)), 'conflict: installer did not write its own drop-in');
  eq(readFileSync(conflictFile, 'utf8'), '[Service]\nEnvironment="SMARTXRAY_FACE_HOME=/srv/other-face"\n', 'conflict: foreign drop-in untouched');
  ok(!existsSync(join(ctx.sandbox, 'requests.jsonl')), 'conflict: abort happens before any Jellyfin API call');
  ok(!existsSync(ctx.faceHomeWindows), 'conflict: no face setup');
  ok(!existsSync(join(ctx.sandbox, 'data', 'plugins', 'Smart X-Ray_0.2.0.0')), 'conflict: no plugin installed');
}

async function testNoRestartNeedsRepo() {
  const ctx = makeSandbox('norestart', {
    repos: [{ Name: 'Jellyfin Stable', Url: 'https://repo.jellyfin.org/files/plugin/manifest.json', Enabled: true }],
  });
  const mock = await startSandboxMock(ctx);
  setNetworkXml(ctx, mock.port);
  try {
    const r = runInstaller(ctx, [...commonArgs(), '--no-restart']);
    if (r.status !== 8) console.error('--- no-restart output ---\n', r.output);
    eq(r.status, 8, '--no-restart with missing repository aborts (exit 8)');
    ok(r.output.includes('--no-restart entfernen'), 'no-restart message explains the required restart');
    eq(requestCount(ctx, (q) => q.method === 'POST' && q.url === '/Repositories'), 0, '--no-restart does not POST /Repositories');
    eq(requestCount(ctx, (q) => q.method === 'POST' && q.url.startsWith('/Packages/Installed/')), 0, '--no-restart does not install');
    ok(!existsSync(dropinPath(ctx)), '--no-restart: no drop-in written');
    ok(!existsSync(ctx.faceHomeWindows), '--no-restart: no face setup');
    eq(readLines(join(ctx.sandbox, 'restarts.log')).length, 0, '--no-restart: no restart');
    assertNoSecrets(ctx, r, { password: ctx.password, token: MOCK_TOKEN }, 'no-restart run');
  } finally {
    await mock.stop();
  }
}

async function testInvalidPythonArgument() {
  const ctx = makeSandbox('badpython');
  const r = runInstaller(ctx, ['--python', '/nonexistent/sxr-no-such-python', '--apt', 'no', '--yes']);
  if (r.status !== 3) console.error('--- invalid python output ---\n', r.output);
  eq(r.status, 3, 'unusable --python argument exits 3');
  ok(r.output.includes('nicht nutzbar'), 'invalid --python message');
  ok(!existsSync(join(ctx.sandbox, 'requests.jsonl')), 'invalid --python: no API requests');
}

function testHelpAndSecretFlags() {
  let r = spawnSync(bash, [toMsys(INSTALLER), '--help'], { encoding: 'utf8' });
  eq(r.status, 0, '--help exits 0');
  ok((r.stdout || '').includes('Verwendung:'), '--help prints usage');
  ok((r.stdout || '').includes('nicht als Argument akzeptiert'), '--help documents that credentials are not accepted as arguments');
  r = spawnSync(bash, [toMsys(INSTALLER), '--password', 'top-secret-arg'], { encoding: 'utf8' });
  eq(r.status, 2, '--password is rejected');
  ok(((r.stdout || '') + (r.stderr || '')).includes('Zugangsdaten dürfen nicht als Argument'), '--password rejection message');
  ok(!((r.stdout || '') + (r.stderr || '')).includes('top-secret-arg'), 'rejected password value is not echoed');
  r = spawnSync(bash, [toMsys(INSTALLER), '--api-key', 'secret-key-arg'], { encoding: 'utf8' });
  eq(r.status, 2, '--api-key is rejected');
  r = spawnSync(bash, [toMsys(INSTALLER), '--version'], { encoding: 'utf8' });
  eq(r.status, 0, '--version exits 0');
  ok((r.stdout || '').includes('smartxray-install 1.0.0'), '--version prints installer version');
}

try {
  testHelpAndSecretFlags();
  await testDockerRejected();
  await testWrongPassword();
  await testDropinConflict();
  await testNoRestartNeedsRepo();
  await testInvalidPythonArgument();
  await testSkipFace();
  await testFullFlow();
  console.log(`E2E_SANDBOX_TESTS_OK (${checks} checks)`);
  console.log(`Sandbox directory: ${tmpRoot}`);
} catch (error) {
  console.error('E2E_SANDBOX_TESTS_FAILED:', error && error.stack ? error.stack : error);
  console.error('Temporary directory:', tmpRoot);
  process.exitCode = 1;
}
