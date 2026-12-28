// Shared helpers for the installer tests (Node 20+, no external dependencies).
import { spawn, spawnSync } from 'node:child_process';
import {
  chmodSync,
  existsSync,
  mkdtempSync,
  mkdirSync,
  readFileSync,
  writeFileSync,
} from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, delimiter, dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { setTimeout as delay } from 'node:timers/promises';

export const HERE = dirname(fileURLToPath(import.meta.url));
export const REPO_ROOT = resolve(HERE, '..', '..'); // outputs/SmartXRay
export const PROJECT_ROOT = resolve(REPO_ROOT, '..', '..');
export const INSTALLER = join(REPO_ROOT, 'deploy', 'install.sh');
export const STUBS = join(HERE, 'stubs');
export const MOCK_SCRIPT = join(HERE, 'mock_jellyfin.mjs');
export const MANIFEST_URL = 'https://raw.githubusercontent.com/Sorogoro/SmartXRay/main/repository/manifest.json';
export const MOCK_TOKEN = 'mock-session-token-0000000000000001';
export const PLUGIN_GUID = '1ab62c65-6afb-488d-b0ba-72bba8a91f90';

export function findBash() {
  if (process.env.SXR_TEST_BASH) return process.env.SXR_TEST_BASH;
  if (process.platform === 'win32') {
    for (const candidate of ['C:\\Program Files\\Git\\bin\\bash.exe', 'C:\\Program Files\\Git\\usr\\bin\\bash.exe']) {
      if (existsSync(candidate)) return candidate;
    }
  }
  return 'bash';
}

export function findPython() {
  const candidates = [];
  if (process.env.SXR_TEST_PYTHON) candidates.push(process.env.SXR_TEST_PYTHON);
  if (process.platform === 'win32') {
    candidates.push(join(PROJECT_ROOT, 'work', 'face-final-sh', 'venv', 'Scripts', 'python.exe'));
  }
  candidates.push('python3', 'python');
  for (const candidate of candidates) {
    if (candidate.includes('/') || candidate.includes('\\')) {
      if (!existsSync(candidate)) continue;
    }
    const check = spawnSync(candidate, ['-c', 'import sys, ensurepip, venv; v=sys.version_info; print("%d.%d.%d" % v[:3]); sys.exit(0 if (3,10) <= v[:2] <= (3,14) else 1)'], { encoding: 'utf8' });
    if (check.status === 0) return { path: candidate, version: check.stdout.trim() };
  }
  throw new Error('Kein Python 3.10-3.14 mit venv/ensurepip gefunden. SXR_TEST_PYTHON setzen (z. B. auf work/face-final-sh/venv/Scripts/python.exe).');
}

export function toMsys(value) {
  if (process.platform !== 'win32') return value;
  if (value.startsWith('/')) return value;
  const normalized = value.replace(/\\/g, '/');
  const match = normalized.match(/^([A-Za-z]):\/(.*)$/);
  if (!match) return normalized;
  return `/${match[1].toLowerCase()}/${match[2]}`;
}

/** Extract the embedded Python helper (between the SXR_PY_HELPER heredoc markers). */
export function extractHelper(destDir) {
  const source = readFileSync(INSTALLER, 'utf8');
  const match = source.match(/cat >"\$dest" <<'SXR_PY_HELPER'\n([\s\S]*?)\nSXR_PY_HELPER\n/);
  if (!match) throw new Error('Embedded helper markers not found in deploy/install.sh');
  mkdirSync(destDir, { recursive: true });
  const dest = join(destDir, 'jellyfin_api.py');
  writeFileSync(dest, `${match[1]}\n`);
  return dest;
}

export function parseKv(text) {
  const out = {};
  for (const line of String(text || '').split(/\r?\n/)) {
    const index = line.indexOf('=');
    if (index > 0 && /^[A-Z_][A-Z0-9_]*$/.test(line.slice(0, index))) {
      out[line.slice(0, index)] = line.slice(index + 1);
    }
  }
  return out;
}

export function runHelper({ python, helper, action, args = [], url, token, password, timeout = 180000 }) {
  const env = { ...process.env };
  delete env.SXR_JELLYFIN_TOKEN;
  delete env.SXR_ADMIN_PASSWORD;
  if (token !== undefined) env.SXR_JELLYFIN_TOKEN = token;
  if (password !== undefined) env.SXR_ADMIN_PASSWORD = password;
  const result = spawnSync(python, ['-I', '-B', helper, action, '--url', url, ...args], { encoding: 'utf8', env, timeout });
  return {
    status: result.status,
    stdout: result.stdout || '',
    stderr: result.stderr || '',
    kv: parseKv(result.stdout || ''),
  };
}

export function readJsonl(file) {
  if (!existsSync(file)) return [];
  return readFileSync(file, 'utf8').split(/\r?\n/).filter(Boolean).map((line) => JSON.parse(line));
}

export function countRequests(stateDir, predicate) {
  return readJsonl(join(stateDir, 'requests.jsonl')).filter(predicate).length;
}

export async function startMock(options = {}) {
  const stateDir = options.stateDir;
  const dataDir = options.dataDir || join(stateDir, 'data');
  const portFile = join(stateDir, 'mock.port');
  const env = {
    ...process.env,
    SXR_MOCK_STATE_DIR: stateDir,
    SXR_MOCK_DATA_DIR: dataDir,
    SXR_MOCK_FACE_HOME: options.faceHome || '',
    SXR_MOCK_MANIFEST_URL: options.manifestUrl || MANIFEST_URL,
    SXR_MOCK_ADMIN_USER: options.adminUser || 'admin',
    SXR_MOCK_ADMIN_PASSWORD: options.adminPassword || 'secret',
    SXR_MOCK_SERVER_VERSION: options.serverVersion || '12.4.0.0',
    SXR_MOCK_PLUGIN_VERSION: options.pluginVersion || '0.2.0.0',
    SXR_MOCK_PLUGIN_NAME: options.pluginName || 'Smart X-Ray',
    SXR_MOCK_WIZARD_INCOMPLETE: options.wizardIncomplete ? '1' : '0',
    SXR_MOCK_PORT_FILE: portFile,
    SXR_MOCK_TOKEN: options.token || MOCK_TOKEN,
  };
  mkdirSync(stateDir, { recursive: true });
  const proc = spawn(process.execPath, [MOCK_SCRIPT], { env, stdio: ['ignore', 'pipe', 'pipe'] });
  let stdout = '';
  let stderr = '';
  proc.stdout.on('data', (chunk) => { stdout += chunk.toString(); });
  proc.stderr.on('data', (chunk) => { stderr += chunk.toString(); });
  let exited = false;
  proc.on('exit', () => { exited = true; });
  for (let i = 0; i < 100; i += 1) {
    if (existsSync(portFile)) break;
    if (exited) throw new Error(`Mock Jellyfin exited early: ${stderr}`);
    await delay(100);
  }
  if (!existsSync(portFile)) {
    proc.kill();
    throw new Error(`Mock Jellyfin did not start. stderr: ${stderr}`);
  }
  const port = Number(readFileSync(portFile, 'utf8').trim());
  return {
    proc,
    port,
    url: `http://127.0.0.1:${port}`,
    stateDir,
    token: env.SXR_MOCK_TOKEN,
    getLogs: () => ({ stdout, stderr }),
    async stop() {
      if (exited) return;
      proc.kill();
      for (let i = 0; i < 50 && !exited; i += 1) await delay(50);
      if (!exited) proc.kill('SIGKILL');
    },
  };
}

export function makeTempDir(prefix) {
  return mkdtempSync(join(tmpdir(), prefix));
}

export function copyStubs(destDir) {
  mkdirSync(destDir, { recursive: true });
  for (const name of ['systemctl', 'runuser', 'flock', 'docker']) {
    const target = join(destDir, name);
    writeFileSync(target, readFileSync(join(STUBS, name), 'utf8'));
    chmodSync(target, 0o755);
  }
  return destDir;
}

export function pathEnv(stubsDir) {
  return `${toMsys(stubsDir)}${delimiter}${process.env.PATH || ''}`;
}

export { delay, basename, join };
