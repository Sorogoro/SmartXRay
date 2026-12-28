// Real integration test: boots the local Jellyfin 12.4 server, bootstraps an
// admin, and drives the *embedded helper* of deploy/install.sh through the
// complete plugin-repository flow (login, ensure repository, catalog, install,
// restart, verify plugin, read /SmartXRay/Admin faceReady, logout).
//
// Requirements: Jellyfin 12.4 binary (default work/server/jellyfin/jellyfin.exe),
// FFmpeg, Python 3.10-3.14 with venv, network access from Jellyfin to
// raw.githubusercontent.com (plugin manifest + package), 2 free local ports.
// If the binary is not present the test prints a SKIPPED line and exits 0.
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { randomBytes } from 'node:crypto';
import {
  closeSync,
  existsSync,
  mkdirSync,
  openSync,
  readFileSync,
  readdirSync,
  rmSync,
  writeFileSync,
} from 'node:fs';
import { createServer } from 'node:net';
import { join, resolve } from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';
import {
  MANIFEST_URL,
  PROJECT_ROOT,
  REPO_ROOT,
  extractHelper,
  findPython,
  makeTempDir,
  readJsonl,
  runHelper,
} from './helpers.mjs';

function findFirst(paths) {
  for (const candidate of paths) {
    if (candidate && existsSync(candidate)) return candidate;
  }
  return '';
}

const jellyfin = process.env.SXR_JELLYFIN_BIN
  || findFirst([join(PROJECT_ROOT, 'work', 'server', 'jellyfin', 'jellyfin.exe'), join(PROJECT_ROOT, 'work', 'server', 'jellyfin', 'jellyfin')]);
const ffmpeg = process.env.SXR_FFMPEG_BIN
  || findFirst([join(PROJECT_ROOT, 'work', 'ffmpeg', 'ffmpeg.exe'), join(PROJECT_ROOT, 'work', 'server', 'jellyfin', 'ffmpeg.exe'), '/usr/bin/ffmpeg']);
const python = findPython().path;
let checks = 0;

function ok(condition, message) {
  assert.ok(condition, message);
  checks += 1;
}

function eq(actual, expected, message) {
  assert.deepEqual(actual, expected, message);
  checks += 1;
}

if (!jellyfin || !ffmpeg) {
  console.log(`REAL_JELLYFIN_TEST_SKIPPED (Jellyfin: ${jellyfin || 'nicht gefunden'}, FFmpeg: ${ffmpeg || 'nicht gefunden'})`);
  process.exit(0);
}

const home = makeTempDir('sxr-real-jellyfin-');
const dataDir = join(home, 'data');
const cfgDir = join(home, 'config');
const cacheDir = join(home, 'cache');
const logDir = join(home, 'logs');
for (const dir of [dataDir, cfgDir, cacheDir, logDir]) mkdirSync(dir, { recursive: true });
const port = await (async () => {
  const probe = createServer().listen(0, '127.0.0.1');
  await new Promise((resolveListen) => probe.once('listening', resolveListen));
  const value = probe.address().port;
  await new Promise((resolveClose) => probe.close(resolveClose));
  return value;
})();
const base = `http://127.0.0.1:${port}`;
writeFileSync(
  join(cfgDir, 'network.xml'),
  `<NetworkConfiguration><InternalHttpPort>${port}</InternalHttpPort><LocalNetworkAddresses><string>127.0.0.1</string></LocalNetworkAddresses><AutoDiscovery>false</AutoDiscovery><EnableRemoteAccess>false</EnableRemoteAccess><EnableUPnP>false</EnableUPnP></NetworkConfiguration>\n`,
);
writeFileSync(join(cfgDir, 'system.xml'), '<ServerConfiguration><ServerName>InstallerTest</ServerName><PluginRepositories/><EnableExternalContentInSuggestions>false</EnableExternalContentInSuggestions></ServerConfiguration>\n');

const logPath = join(home, 'server.log');
const logFd = openSync(logPath, 'a');
const childEnv = {
  ...process.env,
  HTTP_PROXY: '',
  HTTPS_PROXY: '',
  ALL_PROXY: '',
  http_proxy: '',
  https_proxy: '',
  all_proxy: '',
  NO_PROXY: 'localhost,127.0.0.1',
  SMARTXRAY_URL: '',
  SMARTXRAY_TOKEN: '',
  SMARTXRAY_FACE_HOME: '',
};
let child = null;
function start() {
  child = spawn(jellyfin, ['--nowebclient', '--nonetchange', '--datadir', dataDir, '--configdir', cfgDir, '--cachedir', cacheDir, '--logdir', logDir, '--ffmpeg', ffmpeg], {
    cwd: home,
    stdio: ['ignore', logFd, logFd],
    env: childEnv,
  });
}
let directToken = '';
async function waitFor(test, label, tries = 240) {
  for (let i = 0; i < tries; i += 1) {
    if (child && child.exitCode != null) throw new Error(`Jellyfin exited while waiting for ${label}; see ${logPath}`);
    try {
      const value = await test();
      if (value) return value;
    } catch {
      /* server still starting */
    }
    await delay(500);
  }
  throw new Error(`Timeout waiting for ${label}`);
}
async function call(method, path, body = undefined, expected = 200, token = directToken) {
  const headers = { 'Content-Type': 'application/json' };
  // Jellyfin requires the MediaBrowser authorization header (Client/Device/...)
  // even for anonymous endpoints such as /System/Info/Public and for login;
  // only the Token part is omitted until a session exists.
  const selectedToken = token === false ? '' : token;
  headers.Authorization = `MediaBrowser Client="SmartXRay Installer Test", Device="test", DeviceId="sxr-installer-test", Version="1.0.0"${selectedToken ? `, Token="${selectedToken}"` : ''}`;
  const response = await fetch(base + path, {
    method,
    headers,
    body: body === undefined ? undefined : JSON.stringify(body),
    signal: AbortSignal.timeout(30000),
  });
  const text = await response.text();
  assert.equal(response.status, expected, `${method} ${path} -> ${response.status} ${text.slice(0, 400)}`);
  return text && (response.headers.get('content-type') || '').includes('json') ? JSON.parse(text) : null;
}
function findPluginDirs() {
  const plugins = join(dataDir, 'plugins');
  if (!existsSync(plugins)) return [];
  return readdirSync(plugins, { withFileTypes: true })
    .filter((entry) => entry.isDirectory() && existsSync(join(plugins, entry.name, 'Jellyfin.Plugin.SmartXRay.dll')))
    .map((entry) => join(plugins, entry.name));
}
async function shutdownServer() {
  if (child && child.exitCode == null) {
    try { await call('POST', '/System/Shutdown', {}, 204); } catch { /* fall through */ }
    for (let i = 0; i < 80 && child.exitCode == null; i += 1) await delay(250);
    if (child.exitCode == null) child.kill();
  }
}
async function startAndWait() {
  start();
  await waitFor(async () => {
    try {
      const info = await call('GET', '/System/Info/Public', undefined, 200, false);
      return info && typeof info.Version === 'string' && info.Version ? info : null;
    } catch {
      return null;
    }
  }, 'public info');
  await waitFor(async () => {
    try {
      directToken = (await call('POST', '/Users/AuthenticateByName', { Username: 'InstallerAdmin', Pw: adminPassword }, 200, false)).AccessToken;
      return Boolean(directToken);
    } catch {
      return false;
    }
  }, 'admin authentication');
}
async function restartServer() {
  await shutdownServer();
  await startAndWait();
}

const helper = extractHelper(join(home, 'helper'));
const adminPassword = randomBytes(24).toString('hex');
const outputs = [];
function helperCall(action, options = {}) {
  const result = runHelper({
    python,
    helper,
    action,
    url: base,
    args: options.args || [],
    token: options.token,
    password: options.password,
    timeout: 180000,
  });
  outputs.push(result.stdout, result.stderr);
  return result;
}

let serverStarted = false;
try {
  const helperPython = findPython();
  console.log(`Jellyfin: ${jellyfin}`);
  console.log(`Python:   ${helperPython.path} (${helperPython.version})`);
  console.log(`Temporary server: ${home}`);
  start();
  serverStarted = true;
  const info = await waitFor(async () => {
    try {
      const value = await call('GET', '/System/Info/Public', undefined, 200, false);
      return value && typeof value.Version === 'string' && value.Version ? value : null;
    } catch {
      return null;
    }
  }, 'public info');
  console.log(`Jellyfin version: ${info.Version}`);
  ok(info.Version.startsWith('12.4'), 'server is Jellyfin 12.4.x');
  await waitFor(async () => {
    try { await call('GET', '/Startup/User', undefined, 200, false); return true; } catch { return false; }
  }, 'startup API');
  await call('GET', '/Startup/User', undefined, 200, false);
  await call('POST', '/Startup/User', { Name: 'InstallerAdmin', Password: adminPassword }, 204, false);
  await call('POST', '/Startup/Complete', {}, 204, false);
  directToken = (await call('POST', '/Users/AuthenticateByName', { Username: 'InstallerAdmin', Pw: adminPassword }, 200, false)).AccessToken;

  let r = helperCall('public-info');
  eq(r.status, 0, 'helper public-info exits 0');
  eq(r.kv.VERSION, info.Version, 'helper public-info Version');
  eq(r.kv.WIZARD_COMPLETED, '1', 'startup wizard completed');

  r = helperCall('login', { args: ['--username', 'InstallerAdmin'], password: 'definitely-wrong' });
  eq(r.status, 1, 'helper login with wrong password fails');
  eq(r.kv.ERROR, 'auth', 'wrong password -> auth');

  r = helperCall('login', { args: ['--username', 'InstallerAdmin'], password: adminPassword });
  eq(r.status, 0, 'helper admin login succeeds');
  ok(typeof r.kv.TOKEN === 'string' && r.kv.TOKEN.length > 10, 'helper receives a session token');
  let token = r.kv.TOKEN;

  r = helperCall('plugins', { token });
  eq(r.status, 0, 'helper /Plugins works');
  eq(r.kv.INSTALLED, '0', 'Smart X-Ray not installed yet');

  r = helperCall('ensure-repo', { token, args: ['--manifest-url', MANIFEST_URL] });
  eq(r.status, 0, 'helper ensure-repo works');
  eq(r.kv.CHANGED, '1', 'repository was added');
  eq(r.kv.REPO_URL, MANIFEST_URL, 'effective repository URL');
  const reposAfterAdd = await call('GET', '/Repositories');
  ok(reposAfterAdd.some((repo) => repo.Url === MANIFEST_URL), 'Jellyfin stores the Smart X-Ray manifest URL');
  ok(reposAfterAdd.some((repo) => repo.Name === 'Jellyfin Stable'), 'existing Jellyfin Stable repository preserved');
  r = helperCall('ensure-repo', { token, args: ['--manifest-url', MANIFEST_URL] });
  eq(r.status, 0, 'second ensure-repo works');
  eq(r.kv.CHANGED, '0', 'second ensure-repo is a no-op');

  console.log('Restarting Jellyfin so the new repository is loaded ...');
  await restartServer();
  r = helperCall('login', { args: ['--username', 'InstallerAdmin'], password: adminPassword });
  eq(r.status, 0, 'login after repository restart');
  token = r.kv.TOKEN;

  r = helperCall('catalog', { token, args: ['--manifest-url', MANIFEST_URL] });
  if (r.kv.FOUND !== '1') {
    // The repository list is read live on 12.4, but allow one extra restart in
    // case the manifest fetch was still warming up/cached.
    console.log('Catalog not ready yet; restarting once more ...');
    await restartServer();
    r = helperCall('login', { args: ['--username', 'InstallerAdmin'], password: adminPassword });
    token = r.kv.TOKEN;
    r = helperCall('catalog', { token, args: ['--manifest-url', MANIFEST_URL] });
  }
  eq(r.status, 0, 'helper catalog works');
  eq(r.kv.FOUND, '1', 'Smart X-Ray found in the real plugin catalog');
  eq(r.kv.VERSION, '0.5.3.0', 'catalog version is 0.5.3.0');
  eq(r.kv.TARGET_ABI, '12.4.0.0', 'catalog targetAbi is 12.4.0.0');
  eq(r.kv.PACKAGE_NAME, 'Smart X-Ray', 'catalog package name');
  eq(r.kv.REPOSITORY_URL, MANIFEST_URL, 'catalog repositoryUrl');
  eq(r.kv.GUID.replace(/-/g, '').toLowerCase(), '1ab62c656afb488db0ba72bba8a91f90', 'catalog GUID');

  console.log('Installing via POST /Packages/Installed ...');
  r = helperCall('install', { token, args: ['--manifest-url', MANIFEST_URL, '--version', '0.5.3.0'] });
  if (r.status !== 0) throw new Error(`install failed: ${r.stdout} ${r.stderr}`);
  eq(r.status, 0, 'helper install works');
  eq(r.kv.INSTALLED, '1', 'install request accepted');
  eq(r.kv.VERSION, '0.5.3.0', 'install version');
  const pluginDir = await waitFor(() => {
    const dirs = findPluginDirs();
    return dirs.length > 0 ? dirs[0] : null;
  }, 'installed plugin directory', 240);
  console.log('Installed plugin directory:', pluginDir);
  for (const rel of ['Jellyfin.Plugin.SmartXRay.dll', 'meta.json', 'face-worker/setup.sh', 'face-worker/worker.py', 'face-worker/requirements.txt', 'docs/Gesichter.md', 'docs/TMDB.md']) {
    ok(existsSync(join(pluginDir, rel)), `installed package contains ${rel}`);
  }
  ok(pluginDir.endsWith('Smart X-Ray_0.5.3.0'), 'API installs into plugins/Smart X-Ray_0.5.3.0');

  r = helperCall('plugins', { token });
  eq(r.status, 0, 'plugins after install');
  ok(['Restart', 'Active'].includes(r.kv.STATUS), 'plugin is pending restart or active before restart');

  console.log('Restarting Jellyfin to activate the plugin ...');
  await restartServer();
  r = helperCall('login', { args: ['--username', 'InstallerAdmin'], password: adminPassword });
  eq(r.status, 0, 'login after plugin restart');
  token = r.kv.TOKEN;
  r = helperCall('plugins', { token });
  eq(r.status, 0, 'plugins after restart');
  eq(r.kv.INSTALLED, '1', 'Smart X-Ray loaded after restart');
  eq(r.kv.VERSION, '0.5.3.0', 'active plugin version');
  eq(r.kv.STATUS, 'Active', 'active plugin status');

  r = helperCall('admin', { token });
  eq(r.status, 0, 'GET /SmartXRay/Admin works with admin session');
  eq(r.kv.FACE_READY, '0', 'faceReady=false without SMARTXRAY_FACE_HOME/venv/models (expected on this test host)');

  r = helperCall('logout', { token });
  eq(r.status, 0, 'helper logout works');
  eq(r.kv.LOGGED_OUT, '1', 'logout acknowledged');

  // Sanity: no unexpected credentials in captured helper output (password only
  // ever travels through the environment; the token is returned once on stdout).
  for (const output of outputs) {
    ok(!output.includes(adminPassword), 'admin password never appears in helper output');
  }
  console.log('Restarting ... shutting down test server.');
  await shutdownServer();
  console.log(`REAL_JELLYFIN_API_TEST_OK (${checks} checks)`);
  rmSync(home, { recursive: true, force: true });
} catch (error) {
  console.error('REAL_JELLYFIN_API_TEST_FAILED:', error && error.stack ? error.stack : error);
  console.error('Temporary server:', home);
  try {
    const lines = readFileSync(logPath, 'utf8').split(/\r?\n/);
    console.error('--- server log tail ---');
    console.error(lines.slice(-60).join('\n'));
  } catch { /* ignore */ }
  try { await shutdownServer(); } catch { /* ignore */ }
  process.exitCode = 1;
} finally {
  try { closeSync(logFd); } catch { /* ignore */ }
  if (serverStarted && child && child.exitCode == null) child.kill();
}
