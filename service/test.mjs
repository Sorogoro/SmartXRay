import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { createHash, randomBytes } from 'node:crypto';
import { once } from 'node:events';
import { mkdtemp, writeFile, unlink, rmdir } from 'node:fs/promises';
import { createServer } from 'node:net';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { setTimeout as sleep } from 'node:timers/promises';

const reservation = createServer().listen(0, '127.0.0.1');
await once(reservation, 'listening');
const { port } = reservation.address();
reservation.close();
await once(reservation, 'close');
const dir = await mkdtemp(join(tmpdir(), 'smart-xray-'));
const file = join(dir, 'episode.imdb.tt789.json');
const fixture = {
    format: 'smart-xray/1', mediaId: 'episode:imdb:tt789', durationMs: 30000,
    license: 'CC0-1.0', source: 'Test', edition: 'A', privateExtra: 'omit',
    people: [{ key: 'p', name: 'Test Person', imageId: 'omit' }],
    scenes: [{ key: 'p', startMs: 5000, endMs: 9000, confidence: 1 }],
    anchors: ['0123456789abcdef', 'fff1112223334445', '0000ffff0000ffff'].map((hash, i) => ({ hash, atMs: i * 10000 }))
};
const [a, b] = Array.from({ length: 2 }, () => randomBytes(32).toString('hex'));
const proc = spawn(process.env.DOTNET_HOST_PATH || 'dotnet',
    [resolve(process.argv[2] || 'service/bin/Release/net10.0/CatalogService.dll')], {
        windowsHide: true, stdio: 'inherit',
        env: { ...process.env, SMARTXRAY_PORT: String(port), SMARTXRAY_CATALOG: dir, SMARTXRAY_RPM: '3',
            SMARTXRAY_TOKEN_HASHES: [a, b].map(t => createHash('sha256').update(t).digest('hex')).join(',') }
    });
const closed = once(proc, 'close');
const request = (token, path = 'episode/imdb/tt789', method = 'GET') =>
    fetch(`http://127.0.0.1:${port}/v1/timelines/${path}`, {
        method, headers: token ? { Authorization: 'Bearer ' + token } : {}, signal: AbortSignal.timeout(2000)
    });
try {
    await writeFile(file, JSON.stringify(fixture));
    for (let n = 0; ; n++) {
        try { const r = await request(); assert.equal(r.status, 401); break; }
        catch (err) { if (proc.exitCode !== null || n >= 80 || err.cause?.code !== 'ECONNREFUSED') throw err; }
        await sleep(100);
    }
    assert.equal((await request('x'.repeat(32))).status, 401);
    assert.equal((await request(a, undefined, 'POST')).status, 405);
    const valid = await request(a);
    assert.equal(valid.status, 200);
    const body = await valid.json();
    assert.equal(body.requireSync, true);
    assert.equal(body.license, fixture.license);
    assert.equal(body.scenes[0].key, 'p');
    assert.ok(!JSON.stringify(body).includes('omit'));
    assert.equal((await request(a, 'movie/tmdb/123')).status, 404);
    assert.equal((await request(a, 'movie/imdb/123')).status, 404);
    const denied = await request(a);
    assert.equal(denied.status, 429);
    assert.ok(Number(denied.headers.get('retry-after')) > 0);
    assert.equal((await request(b)).status, 200);
    await writeFile(file, JSON.stringify({ ...fixture, license: null }));
    assert.equal((await request(b)).status, 404);
    await writeFile(file, JSON.stringify({ ...fixture, mediaId: 'episode:imdb:tt123' }));
    assert.equal((await request(b)).status, 404);
    console.log('CatalogService HTTP integration passed');
} finally {
    proc.kill();
    await closed;
    await unlink(file);
    await rmdir(dir);
}
