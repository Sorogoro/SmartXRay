// Run with Node 20+ and the local jsdom dev dependency. No actual media or network required.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const { JSDOM } = require('jsdom');
const { readFileSync } = require('node:fs');
const { join } = require('node:path');
const read = file => readFileSync(join(__dirname, '../src/Web', file), 'utf8');
const item = '1234567890abcdef0123456789abcdef';
const other = '76543210-ffff-eeee-aaaa-111111111111';
const flush = () => new Promise(resolve => setImmediate(resolve));

function setup(t, html) {
    const { window } = new JSDOM(html, {
        runScripts: 'outside-only',
        url: 'https://jellyfin.invalid/media/web/',
        pretendToBeVisual: true
    });
    t.after(() => window.close());
    const calls = [];
    const api = window.ApiClient = {
        getCurrentUserId: () => 'user',
        getUrl: (path, params) => '/media/' + path + (params ? '?' + new URLSearchParams(params) : ''),
        getJSON: async url => { calls.push(url); return api.result; },
        getImageUrl: id => '/media/Items/' + id + '/Images/Primary',
        ajax: async options => { calls.push(options); return { blob: async () => ({ type: 'image/png' }) }; }
    };
    return { window, api, calls, document: window.document };
}

function player(t) {
    // Optionally exercise a local upstream checkout instead of the tiny mock controls.
    const controls = process.env.JELLYFIN_VIDEO_HTML ? readFileSync(process.env.JELLYFIN_VIDEO_HTML, 'utf8') :
        '<div id="videoOsdPage"><button class="btnUserRating"></button><button class="btnVideoOsdSettings"></button></div>';
    const ctx = setup(t, controls + '<div class="videoPlayerContainer"><video></video></div>');
    const { window, document, api } = ctx;
    document.querySelector('.btnUserRating').dataset.id = item;
    const video = document.querySelector('video');
    api.result = { ItemId: item, InScene: false, StartMs: 0, EndMs: 5000, Language: 'de',
        Entries: [{ Name: 'A <script>unsafe</script>', Role: 'Ada', ImageId: 'https://invalid/image.png',
            OriginalVoice: 'Pia', DubVoice: 'Alex' }] };
    window.eval(read('player.js'));
    return { ...ctx, panel: document.querySelector('#sxr-panel'), button: document.querySelector('.sxr-toggle'), video };
}

test('No requests when closed, clearly labelled fallback, safe text and ISO language', async t => {
    const { window, document, api, calls, panel, video, button } = player(t);
    window.eval(read('player.js'));
    assert.equal(document.querySelectorAll('.sxr-toggle').length, 1);
    Object.defineProperty(video, 'audioTracks', { value: [{ enabled: false, language: 'ja' }, { enabled: true, language: 'de-DE' }] });
    assert.deepEqual(calls, []);
    button.click();
    await flush();
    assert.equal(calls[0], '/media/SmartXRay/Items/' + item + '?positionMs=0&language=de-DE');
    assert.match(panel.textContent, /Allgemeine Besetzung/);
    assert.match(panel.textContent, /Originalstimme · Pia/);
    assert.match(panel.textContent, /Synchronstimme · Alex/);
    assert.match(panel.textContent, /<script>unsafe/);
    assert.equal(panel.querySelectorAll('img,script').length, 0);
    api.result = {};
    document.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Escape' }));
    assert.equal(panel.hidden, true);
    assert.equal(button.getAttribute('aria-expanded'), 'false');
});

test('Half-open intervals, seeking, track changes and lifetime of authenticated character images', async t => {
    const { window, calls, panel, video, button, api } = player(t);
    window.URL.createObjectURL = () => 'blob:local';
    const released = [];
    window.URL.revokeObjectURL = url => released.push(url);
    button.click();
    await flush();
    video.currentTime = 4.999;
    video.dispatchEvent(new window.Event('seeked'));
    await flush();
    assert.equal(calls.length, 1);
    api.result = { itemId: other, inScene: true, startMs: 5000, endMs: 7000,
        entries: [{ name: 'Ada', characterImageId: 'local', key: 'a1' }] };
    video.currentTime = 5;
    video.dispatchEvent(new window.Event('seeked'));
    await flush();
    assert.equal(calls[1], '/media/SmartXRay/Items/' + item + '?positionMs=5000');
    assert.equal(calls[2].url, '/media/SmartXRay/Items/' + other + '/Characters/a1/Image');
    assert.equal(panel.querySelector('img').src, 'blob:local');
    assert.match(panel.textContent, /In dieser Szene/);
    Object.defineProperty(video, 'audioTracks', { value: [{ enabled: true, language: 'it' }] });
    api.result = { ...api.result, entries: [{ name: 'Italienisch', imageId: item }] };
    video.dispatchEvent(new window.Event('loadedmetadata'));
    await flush();
    assert.match(calls[3], /language=it$/);
    assert.deepEqual(released, ['blob:local']);
    assert.equal(panel.querySelector('img').src, 'https://jellyfin.invalid/media/Items/' + item + '/Images/Primary');
});

test('A delayed response for an earlier position is discarded', async t => {
    const { panel, video, button, api } = player(t);
    let resolve;
    api.getJSON = () => new Promise(done => { resolve = done; });
    button.click();
    video.currentTime = 12;
    resolve(api.result);
    await flush();
    assert.doesNotMatch(panel.textContent, /Pia/);
});

test('Face estimates carry a visible similarity score and imported assignments keep their confidence', async t => {
    const { button, api, panel } = player(t);
    api.result = { itemId: item, inScene: true, startMs: 0, endMs: 7000,
        entries: [
            { name: 'Anna', source: 'Lokaler Gesichtsabgleich · Trickplay', confidence: .681 },
            { name: 'Kai', source: 'Archiv', confidence: .96 },
            { name: 'Lili', source: 'Lokaler Gesichtsabgleich · FFmpeg', confidence: .60 }
        ] };
    button.click();
    await flush();
    const rows = panel.querySelectorAll('li');
    assert.match(rows[0].textContent, /Geschätzt · Ähnlichkeit 0,68/);
    assert.equal(rows[0].title, 'Lokaler Gesichtsabgleich · Trickplay · Ähnlichkeit 0,68');
    assert.equal(rows[1].title, 'Archiv · 96 %');
    assert.doesNotMatch(rows[1].textContent, /Geschätzt/);
    assert.match(rows[2].textContent, /Geschätzt · Ähnlichkeit 0,60/);
});

test('Progressive transcode offset and permission denial', async t => {
    const { calls, video, button, api, panel } = player(t);
    Object.defineProperty(video, 'currentSrc', { value: 'https://jellyfin.invalid/stream.mp4?StartTimeTicks=100000000' });
    video.currentTime = 2.5;
    api.getJSON = async url => { calls.push(url); throw { status: 403 }; };
    button.click();
    await flush();
    assert.match(calls[0], /positionMs=12500$/);
    assert.match(panel.textContent, /nicht verfügbar/);
});

test('A user change clears details, and removing the active page removes controls', async t => {
    const { window, document, button, video, panel, api } = player(t);
    button.click();
    await flush();
    assert.match(panel.textContent, /Pia/);
    api.getCurrentUserId = () => 'different';
    video.dispatchEvent(new window.Event('loadedmetadata'));
    assert.equal(panel.hidden, true);
    assert.doesNotMatch(panel.textContent, /Pia/);
    document.getElementById('videoOsdPage').classList.add('hide');
    video.dispatchEvent(new window.Event('ended'));
    assert.equal(button.isConnected, false);
    assert.equal(panel.isConnected, false);
});

async function admin(t, config = {}, stats = {}) {
    const html = read('admin.html');
    assert.equal(html.includes('$' + '{'), false, 'Avoid interpolation by Jellyfin translateHtml');
    const ctx = setup(t, html);
    const { window, api, document } = ctx;
    const el = key => document.getElementById('sxr-' + key);
    api.result = {
        Settings: { Enabled: true, LibraryIds: [other], Sidecars: true, Remote: false, LocalAnalysis: false,
            Hardware: false, Throttle: true, CpuThreads: 2, RamMb: 128, GpuIndex: 0, DutyPercent: 60, RequestsPerMinute: 4, MinConfidence: 0.88,
            FaceRecognition: false, FaceFfmpeg: false, FaceThreshold: .55, FaceRamMb: 512, ...config },
        Libraries: [{ Id: other, Name: 'Filme <b>HTML</b>' }, { Id: item, Name: 'Serien' }],
        Stats: { Hits: 3, Misses: 1, Titles: 4, WithScenes: 2, Missing: 2, Pending: 1, WorkingSetMb: 100,
            CpuSeconds: 4.4, ActiveStreams: 2, Bytes: 2097152, RemoteReady: true, FaceReady: false, FaceWindows: 8, FaceMatches: 3, ...stats }
    };
    window.eval(document.querySelector('script').textContent);
    el('admin').dispatchEvent(new window.Event('viewshow'));
    await flush();
    return { ...ctx, el };
}

test('Admin metrics, library selection, typed settings and explicit permission for all libraries', async t => {
    const { el, calls, window } = await admin(t);
    assert.equal(el('rate').textContent, '75 % von 4 Abrufen');
    assert.equal(el('coverage').value, 0.5);
    assert.equal(el('bytes').textContent, '2 MiB');
    assert.equal(el('libraries').querySelector('b'), null);
    const selected = el('libraries').querySelector('input:checked');
    assert.equal(selected.value, other);
    const form = el('settings');
    const save = () => form.dispatchEvent(new window.Event('submit', { cancelable: true }));
    selected.checked = false;
    save();
    await flush();
    assert.equal(calls.length, 1);
    assert.match(el('save-result').textContent, /Mindestens eine/);
    el('all').click();
    form.elements.minConfidence.value = '92';
    save();
    await flush();
    const settings = JSON.parse(calls[1].data);
    assert.equal(settings.minConfidence, .92);
    assert.equal(settings.cpuThreads, 2);
    assert.equal(settings.dutyPercent, 60);
    assert.deepEqual(settings.libraryIds, []);
    assert.equal(settings.remote, false);
    assert.equal(settings.faceRecognition, false);
    assert.equal(settings.faceFfmpeg, false);
    assert.equal(settings.faceThreshold, .55);
    assert.equal(settings.faceRamMb, 512);
    assert.match(el('save-result').textContent, /gespeichert/);
});

test('Face analysis is explicit, uses a cosine threshold and requires server-side setup', async t => {
    const { el, window, api, calls } = await admin(t);
    const form = el('settings');
    assert.equal(el('face-options').hidden, true);
    assert.equal(el('face-state').textContent, 'Aus');
    form.elements.faceRecognition.click();
    assert.equal(el('face-options').hidden, false);
    assert.equal(el('face-warning').hidden, false);
    assert.equal(el('face-fields').disabled, true);
    form.elements.faceFfmpeg.click();
    form.elements.faceRamMb.value = '640';
    form.elements.faceThreshold.value = '0.2';
    form.requestSubmit();
    await flush();
    assert.equal(calls.length, 1);
    form.elements.faceThreshold.value = '0.61';
    api.result.Settings.FaceRecognition = true;
    form.requestSubmit();
    await flush();
    const body = JSON.parse(calls[1].data);
    assert.equal(body.faceRecognition, true);
    assert.equal(body.faceFfmpeg, true);
    assert.equal(body.localAnalysis, false);
    assert.equal(body.faceThreshold, .61);
    assert.equal(body.faceRamMb, 640);
    assert.equal(el('face-state').textContent, 'Einrichtung fehlt');
    assert.equal(el('face-fields').disabled, true);
    api.result.Stats.FaceReady = true;
    el('refresh').click();
    await flush();
    assert.equal(el('face-state').textContent, 'Eingerichtet');
    assert.equal(el('face-windows').textContent, '8');
    assert.equal(el('face-matches').textContent, '3');
    assert.equal(el('face-fields').disabled, false);
    form.elements.faceRecognition.click();
    el('faces').dispatchEvent(new window.Event('submit', { cancelable: true }));
    assert.equal(el('face-fields').disabled, true);
    assert.equal(calls.filter(c => c.type === 'POST').length, 1);
});

test('Faces only posts the requested position for the selected version and explains conflicts', async t => {
    const { el, api, calls, window } = await admin(t, { FaceRecognition: true }, { FaceReady: true });
    api.getItems = async () => ({ Items: [{ Type: 'Episode', Name: 'Folge', Id: item,
        MediaSources: [{ Id: other, Name: 'Fassung' }] }] });
    api.getJSON = async url => url.endsWith('/Admin') ? api.result : { ItemId: other, Entries: [] };
    el('search').elements.query.value = 'Folge';
    el('search').requestSubmit();
    await flush();
    el('item').value = other;
    el('item').dispatchEvent(new window.Event('change'));
    await flush();
    assert.equal(calls.filter(c => c.type === 'POST').length, 0);
    const form = el('faces');
    form.elements.seconds.value = '-1';
    form.requestSubmit();
    assert.equal(calls.length, 1);
    form.elements.seconds.value = '87';
    let done;
    api.ajax = options => new Promise(resolve => { calls.push(options); done = resolve; });
    form.requestSubmit();
    form.requestSubmit();
    assert.equal(calls.length, 2);
    assert.equal(calls[1].url, '/media/SmartXRay/Items/' + other + '/Faces?positionMs=87000');
    assert.equal(calls[1].type, 'POST');
    assert.equal(calls[1].data, undefined);
    done({ status: 202 });
    await flush();
    assert.match(el('face-result').textContent, /vorgemerkt/);
    api.ajax = async () => ({ status: 204 });
    form.requestSubmit();
    await flush();
    assert.match(el('face-result').textContent, /bereits geprüft/);
    api.ajax = async () => { throw { status: 409 }; };
    form.requestSubmit();
    await flush();
    assert.match(el('face-result').textContent, /lokale Porträts/);
    assert.equal(el('face-result').dataset.error, 'true');
});

test('Selecting a different title discards the previous face request response', async t => {
    const { el, api, window } = await admin(t, { FaceRecognition: true }, { FaceReady: true });
    api.getItems = async () => ({ Items: [{ Type: 'Movie', Name: 'A', Id: item }, { Type: 'Movie', Name: 'B', Id: other }] });
    api.getJSON = async url => url.endsWith('/Admin') ? api.result : { Entries: [] };
    el('search').elements.query.value = 'A';
    el('search').requestSubmit();
    await flush();
    const select = id => { el('item').value = id; el('item').dispatchEvent(new window.Event('change')); };
    select(item);
    await flush();
    let done;
    api.ajax = () => new Promise(resolve => { done = resolve; });
    el('faces').elements.seconds.value = '87';
    el('faces').requestSubmit();
    select(other);
    done({ status: 202 });
    await flush();
    assert.equal(el('face-result').textContent, '');
    assert.equal(el('faces').elements.seconds.value, '0');
    assert.equal(el('face-fields').disabled, false);
});

test('Admin selection, voice correction, revert and import preserve raw numeric values', async t => {
    const { el, window, api, calls } = await admin(t);
    api.getItems = async () => ({ Items: [{ Type: 'Episode', Name: 'Film', Id: item }] });
    api.getJSON = async url => url.endsWith('/Admin') ? api.result : { ItemId: item, Entries: [{ Key: 'hero', Name: 'Eva' }] };
    const submit = name => el(name).dispatchEvent(new window.Event('submit', { cancelable: true }));
    el('search').elements.query.value = 'Film';
    submit('search');
    await flush();
    assert.equal(el('tools').hidden, false);
    el('voice').elements.person.value = 'Sofia';
    el('voice').elements.language.value = 'it';
    submit('voice');
    await flush();
    assert.deepEqual(JSON.parse(calls[1].data), { key: 'hero', name: 'Sofia', language: 'it', original: false });
    window.confirm = () => true;
    el('revert').click();
    await flush();
    assert.equal(JSON.parse(calls[2].data).name, '');
    const json = '{"ticks":639723456789012345}';
    Object.defineProperty(el('import').elements.timeline, 'files', { value: [{ size: json.length, text: async () => json }] });
    submit('import');
    await flush();
    assert.equal(calls[3].data, json);
    assert.equal(calls[3].url, '/media/SmartXRay/Items/' + item + '/Import');
});

test('Version selection is explicit and a queued sync is distinct from an installed timeline', async t => {
    const { el, window, api, calls } = await admin(t);
    api.getItems = async () => ({ Items: [{ Type: 'Movie', Name: 'Film', Id: item,
        MediaSources: [{ Id: item, Name: 'Kino' }, { Id: other, Name: 'Langfassung' }] }] });
    api.getJSON = async url => url.endsWith('/Admin') ? api.result : { itemId: other, entries: [] };
    api.ajax = async options => { calls.push(options); return { status: 202 }; };
    const submit = name => el(name).dispatchEvent(new window.Event('submit', { cancelable: true }));
    el('search').elements.query.value = 'Film';
    submit('search');
    await flush();
    assert.equal(el('tools').hidden, true);
    assert.match(el('item').textContent, /Langfassung/);
    el('item').value = other;
    el('item').dispatchEvent(new window.Event('change'));
    await flush();
    Object.defineProperty(el('import').elements.timeline, 'files', { value: [{ size: 2, text: async () => '{}' }] });
    submit('import');
    await flush();
    assert.equal(calls[1].url, '/media/SmartXRay/Items/' + other + '/Import');
    assert.match(el('import-result').textContent, /vorgemerkt/);
});

