// Copyright (c) Smart X-Ray contributors. GPL-3.0-only.
//
// Configurable mock of the Jellyfin 12.4 REST endpoints used by the installer's
// Python helper. It is a TEST DOUBLE only and never touches a real server.
//
// Behaviour:
//   * /Repositories, /Packages, /Packages/Installed/{name}, /Plugins and
//     /SmartXRay/Admin mirror the shapes observed on a real Jellyfin 12.4
//     (PascalCase for standard API objects, lowercase attributes for
//     PackageInfo/VersionInfo, camelCase for the plugin's /Admin response).
//   * Installing a package creates <data-dir>/plugins/<name>_<version>/ with a
//     fake face-worker/setup.sh (which creates a fake venv + model files) so
//     the installer's orchestration can be exercised on any OS.
//   * "restarted" is a marker file in the state directory. The systemctl stub
//     touches it on "systemctl restart"; the mock removes it on install.
import { createServer } from 'node:http';
import {
  appendFileSync,
  chmodSync,
  existsSync,
  mkdirSync,
  readFileSync,
  readdirSync,
  rmSync,
  writeFileSync,
} from 'node:fs';
import { basename, join } from 'node:path';

const cfg = {
  stateDir: process.env.SXR_MOCK_STATE_DIR,
  dataDir: process.env.SXR_MOCK_DATA_DIR,
  faceHome: process.env.SXR_MOCK_FACE_HOME || '',
  manifestUrl: process.env.SXR_MOCK_MANIFEST_URL || '',
  adminUser: process.env.SXR_MOCK_ADMIN_USER || 'admin',
  adminPassword: process.env.SXR_MOCK_ADMIN_PASSWORD || 'secret',
  serverVersion: process.env.SXR_MOCK_SERVER_VERSION || '12.4.0.0',
  pluginVersion: process.env.SXR_MOCK_PLUGIN_VERSION || '0.2.0.0',
  pluginName: process.env.SXR_MOCK_PLUGIN_NAME || 'Smart X-Ray',
  wizardIncomplete: process.env.SXR_MOCK_WIZARD_INCOMPLETE === '1',
  portFile: process.env.SXR_MOCK_PORT_FILE,
  token: process.env.SXR_MOCK_TOKEN || 'mock-session-token-0000000000000001',
};
if (!cfg.stateDir || !cfg.dataDir || !cfg.portFile) {
  console.error('mock_jellyfin: SXR_MOCK_STATE_DIR, SXR_MOCK_DATA_DIR and SXR_MOCK_PORT_FILE are required');
  process.exit(2);
}

const PLUGIN_GUID = '1ab62c65-6afb-488d-b0ba-72bba8a91f90';
const MODELS = ['face_detection_yunet_2023mar.onnx', 'face_recognition_sface_2021dec.onnx'];
const reposFile = join(cfg.stateDir, 'repos.json');
const requestsFile = join(cfg.stateDir, 'requests.jsonl');
const restartedFile = join(cfg.stateDir, 'restarted');
const pluginsDir = join(cfg.dataDir, 'plugins');

mkdirSync(cfg.stateDir, { recursive: true });
mkdirSync(cfg.dataDir, { recursive: true });
mkdirSync(cfg.portFile ? join(cfg.portFile, '..') : cfg.stateDir, { recursive: true });

let tokenValid = false;

const FAKE_SETUP = [
  '#!/usr/bin/env bash',
  '# Mock face-worker/setup.sh used by tests/installer. No real venv, no downloads.',
  'set -eu',
  'target="${1:?Zielverzeichnis fehlt}"',
  'mkdir -p "$target/venv/bin" "$target/models"',
  "cat > \"$target/venv/bin/python\" <<'MOCK_PY'",
  '#!/usr/bin/env bash',
  "printf '%s\\n' '{\"ok\":true,\"referenceCount\":0,\"frames\":[]}'",
  'MOCK_PY',
  'chmod +x "$target/venv/bin/python"',
  "printf 'mock-model-yunet\\n' > \"$target/models/face_detection_yunet_2023mar.onnx\"",
  "printf 'mock-model-sface\\n' > \"$target/models/face_recognition_sface_2021dec.onnx\"",
  "printf 'mock setup complete: %s\\n' \"$target\"",
  '',
].join('\n');

function readRepos() {
  try {
    const value = JSON.parse(readFileSync(reposFile, 'utf8'));
    return Array.isArray(value) ? value : [];
  } catch {
    return [];
  }
}

function writeRepos(repos) {
  writeFileSync(reposFile, `${JSON.stringify(repos, null, 2)}\n`);
}

function normUrl(value) {
  return String(value || '').trim().replace(/\/+$/, '').toLowerCase();
}

function record(method, url, status) {
  try {
    appendFileSync(requestsFile, `${JSON.stringify({ method, url, status })}\n`);
  } catch {
    /* request logging must never break the mock */
  }
}

function readBody(req) {
  return new Promise((resolve, reject) => {
    const chunks = [];
    let size = 0;
    req.on('data', (chunk) => {
      size += chunk.length;
      if (size > 4 * 1024 * 1024) {
        reject(new Error('body too large'));
        req.destroy();
        return;
      }
      chunks.push(chunk);
    });
    req.on('end', () => resolve(Buffer.concat(chunks).toString('utf8')));
    req.on('error', reject);
  });
}

function send(res, status, payload) {
  if (payload === undefined) {
    res.writeHead(status);
    res.end();
    return;
  }
  const body = JSON.stringify(payload);
  res.writeHead(status, { 'Content-Type': 'application/json; charset=utf-8', 'Content-Length': Buffer.byteLength(body) });
  res.end(body);
}

function auth(req) {
  const header = String(req.headers.authorization || '');
  if (!/^MediaBrowser\s/i.test(header)) return false;
  return header.includes(`Token="${cfg.token}"`) && tokenValid;
}

function pluginEntries() {
  const restarted = existsSync(restartedFile);
  let names = [];
  try {
    names = readdirSync(pluginsDir, { withFileTypes: true }).filter((entry) => entry.isDirectory()).map((entry) => entry.name);
  } catch {
    names = [];
  }
  const entries = [];
  for (const name of names) {
    const dir = join(pluginsDir, name);
    if (!existsSync(join(dir, 'Jellyfin.Plugin.SmartXRay.dll'))) continue;
    const match = name.match(/_(\d+(?:\.\d+){1,3})$/);
    entries.push({
      Name: cfg.pluginName,
      Version: match ? match[1] : '0.0.0.0',
      Description: 'Mock Smart X-Ray package',
      Id: PLUGIN_GUID,
      CanUninstall: true,
      HasImage: true,
      Status: restarted ? 'Active' : 'Restart',
    });
  }
  if (restarted && entries.length > 1) {
    entries.sort((a, b) => b.Version.localeCompare(a.Version, undefined, { numeric: true }));
    entries.forEach((entry, index) => {
      entry.Status = index === 0 ? 'Active' : 'Superseded';
    });
  }
  return entries;
}

function faceReady() {
  if (!cfg.faceHome) return false;
  if (!existsSync(join(cfg.faceHome, 'venv', 'bin', 'python'))) return false;
  return MODELS.every((model) => existsSync(join(cfg.faceHome, 'models', model)));
}

function installPlugin(name, version) {
  const dir = join(pluginsDir, `${name}_${version}`);
  rmSync(dir, { recursive: true, force: true });
  mkdirSync(join(dir, 'face-worker'), { recursive: true });
  mkdirSync(join(dir, 'docs'), { recursive: true });
  writeFileSync(join(dir, 'Jellyfin.Plugin.SmartXRay.dll'), 'mock-dll\n');
  writeFileSync(join(dir, 'meta.json'), `${JSON.stringify({ guid: PLUGIN_GUID, name, version, targetAbi: '12.4.0.0' }, null, 2)}\n`);
  writeFileSync(join(dir, 'face-worker', 'setup.sh'), FAKE_SETUP, { mode: 0o755 });
  chmodSync(join(dir, 'face-worker', 'setup.sh'), 0o755);
  writeFileSync(join(dir, 'face-worker', 'worker.py'), '# mock worker\n');
  writeFileSync(join(dir, 'face-worker', 'requirements.txt'), '# mock requirements\n');
  writeFileSync(join(dir, 'docs', 'Gesichter.md'), '# mock docs\n');
  rmSync(restartedFile, { force: true });
}

async function handle(req, res) {
  const url = new URL(req.url, 'http://127.0.0.1');
  const { pathname } = url;
  const method = req.method || 'GET';
  let status = 200;

  const respond = (code, payload) => {
    status = code;
    send(res, code, payload);
  };

  try {
    if (method === 'GET' && pathname === '/System/Info/Public') {
      respond(200, {
        Version: cfg.serverVersion,
        ProductName: 'Jellyfin Server',
        ServerName: 'Mock Jellyfin',
        StartupWizardCompleted: !cfg.wizardIncomplete,
        Id: 'mock-server-id',
      });
    } else if (method === 'POST' && pathname === '/Users/AuthenticateByName') {
      const header = String(req.headers.authorization || '');
      const body = JSON.parse((await readBody(req)) || '{}');
      if (!/^MediaBrowser\s/i.test(header)) {
        respond(400, { error: 'missing MediaBrowser authorization header' });
      } else if (body.Username === cfg.adminUser && body.Pw === cfg.adminPassword) {
        tokenValid = true;
        respond(200, { AccessToken: cfg.token, User: { Name: cfg.adminUser } });
      } else {
        respond(401, { error: 'invalid credentials' });
      }
    } else if (method === 'POST' && pathname === '/Sessions/Logout') {
      if (!auth(req)) {
        respond(401, { error: 'unauthorized' });
      } else {
        tokenValid = false;
        respond(204);
      }
    } else if (method === 'GET' && pathname === '/Repositories') {
      if (!auth(req)) respond(401, { error: 'unauthorized' });
      else respond(200, readRepos());
    } else if (method === 'POST' && pathname === '/Repositories') {
      if (!auth(req)) {
        respond(401, { error: 'unauthorized' });
      } else {
        const body = JSON.parse((await readBody(req)) || 'null');
        if (!Array.isArray(body) || body.some((entry) => !entry || typeof entry !== 'object')) {
          respond(400, { error: 'expected RepositoryInfo[]' });
        } else {
          writeRepos(body);
          respond(204);
        }
      }
    } else if (method === 'GET' && pathname === '/Packages') {
      if (!auth(req)) {
        respond(401, { error: 'unauthorized' });
      } else {
        const repo = readRepos().find((entry) => entry && entry.Enabled !== false && normUrl(entry.Url) === normUrl(cfg.manifestUrl));
        if (!repo) {
          respond(200, []);
        } else {
          respond(200, [{
            name: cfg.pluginName,
            description: 'Mock Smart X-Ray package',
            overview: 'Mock Smart X-Ray package',
            owner: 'Test',
            category: 'General',
            guid: PLUGIN_GUID,
            versions: [{
              version: cfg.pluginVersion,
              VersionNumber: cfg.pluginVersion,
              changelog: 'mock',
              targetAbi: '12.4.0.0',
              sourceUrl: 'https://example.invalid/SmartXRay-mock.zip',
              checksum: '00000000000000000000000000000000',
              timestamp: '2026-12-28T00:00:00Z',
              repositoryName: 'Smart X-Ray',
              repositoryUrl: repo.Url,
            }],
            imageUrl: null,
          }]);
        }
      }
    } else if (method === 'POST' && pathname.startsWith('/Packages/Installed/')) {
      if (!auth(req)) {
        respond(401, { error: 'unauthorized' });
      } else {
        const name = decodeURIComponent(pathname.slice('/Packages/Installed/'.length));
        const assemblyGuid = (url.searchParams.get('assemblyGuid') || '').replace(/-/g, '').toLowerCase();
        const version = url.searchParams.get('version') || '';
        const repositoryUrl = url.searchParams.get('repositoryUrl') || '';
        const repo = readRepos().find((entry) => entry && entry.Enabled !== false && normUrl(entry.Url) === normUrl(repositoryUrl));
        if (!repo || version !== cfg.pluginVersion || assemblyGuid !== PLUGIN_GUID.replace(/-/g, '') || name !== cfg.pluginName) {
          respond(404, { error: 'package not found' });
        } else {
          installPlugin(name, version);
          respond(204);
        }
      }
    } else if (method === 'GET' && pathname === '/Plugins') {
      if (!auth(req)) respond(401, { error: 'unauthorized' });
      else respond(200, pluginEntries());
    } else if (method === 'GET' && pathname === '/SmartXRay/Admin') {
      if (!auth(req)) {
        respond(401, { error: 'unauthorized' });
      } else if (!existsSync(restartedFile) || pluginEntries().length === 0) {
        respond(503, { error: 'plugin not ready' });
      } else {
        respond(200, {
          settings: { faceRecognition: false, faceThreshold: 0.55, faceFfmpeg: false, faceRamMb: 512 },
          libraries: [],
          stats: { titles: 0, faceReady: faceReady(), faceWindows: 0, faceMatches: 0 },
        });
      }
    } else {
      respond(404, { error: 'not found' });
    }
  } catch (error) {
    status = 500;
    send(res, 500, { error: 'mock failure', detail: String(error && error.message ? error.message : error) });
  } finally {
    record(method, `${pathname}${url.search}`, status);
  }
}

const server = createServer((req, res) => {
  handle(req, res).catch(() => {
    try {
      send(res, 500, { error: 'mock failure' });
    } catch {
      /* response already sent */
    }
  });
});

server.listen(0, '127.0.0.1', () => {
  const { port } = server.address();
  writeFileSync(cfg.portFile, `${port}\n`);
  console.log(`MOCK_READY ${port}`);
});

for (const signal of ['SIGTERM', 'SIGINT']) {
  process.on(signal, () => {
    server.close(() => process.exit(0));
    setTimeout(() => process.exit(0), 500).unref();
  });
}
