// Run with Node 20+ and the local jsdom dev dependency. No actual media or network required.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const { JSDOM } = require('jsdom');
const { readFileSync } = require('node:fs');
const { join } = require('node:path');
const { setTimeout: sleep } = require('node:timers/promises');
const read = file => readFileSync(join(__dirname, '../src/Web', file), 'utf8');
const item = '1234567890abcdef0123456789abcdef';
const other = '76543210-ffff-eeee-aaaa-111111111111';
const flush = () => new Promise(resolve => setImmediate(resolve));
// The panel closes 400 ms after the pointer leaves player and panel; real timers keep the DOM behaviour honest.
const AFTER_CLOSE = 650;

function pointer(window, type, target, { pointerType, relatedTarget = null } = {}) {
    const event = new window.MouseEvent(type, { bubbles: true, cancelable: true, relatedTarget });
    if (pointerType) Object.defineProperty(event, 'pointerType', { value: pointerType });
    target.dispatchEvent(event);
    return event;
}

function hover(window, target) {
    return pointer(window, window.PointerEvent ? 'pointermove' : 'mousemove', target);
}

function leaveWindow(window, target = window.document.body) {
    return pointer(window, window.PointerEvent ? 'pointerout' : 'mouseout', target, { relatedTarget: null });
}

// Replaces page and video the way Jellyfin does when the player is rebuilt for another item.
function rebuildPlayer(window, document, itemId) {
    document.querySelector('.videoPlayerContainer')?.remove();
    document.getElementById('videoOsdPage')?.remove();
    const page = document.createElement('div');
    page.id = 'videoOsdPage';
    page.innerHTML = '<button class="btnUserRating"></button><button class="btnVideoOsdSettings"></button>';
    page.querySelector('.btnUserRating').dataset.id = itemId;
    const container = document.createElement('div');
    container.className = 'videoPlayerContainer';
    const video = document.createElement('video');
    container.append(video);
    document.body.append(page, container);
    return { page, video };
}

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

function player(t, { pointerEvents = false, extra = '' } = {}) {
    // Optionally exercise a local upstream checkout instead of the tiny mock controls.
    const controls = process.env.JELLYFIN_VIDEO_HTML ? readFileSync(process.env.JELLYFIN_VIDEO_HTML, 'utf8') :
        '<div id="videoOsdPage"><button class="btnUserRating"></button><button class="btnVideoOsdSettings"></button>' + extra + '</div>';
    const ctx = setup(t, controls + '<div class="videoPlayerContainer"><video></video></div>');
    const { window, document, api } = ctx;
    document.querySelector('.btnUserRating').dataset.id = item;
    const video = document.querySelector('video');
    api.result = { ItemId: item, InScene: false, StartMs: 0, EndMs: 5000, Language: 'de',
        Entries: [{ Name: 'A <script>unsafe</script>', Role: 'Ada', ImageId: 'https://invalid/image.png',
            OriginalVoice: 'Pia', DubVoice: 'Alex' }] };
    if (pointerEvents) window.PointerEvent = window.MouseEvent;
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

test('Moving the pointer over the player opens the panel without a click, loads data and keeps focus where it was', async t => {
    const { window, document, calls, panel, video, button } = player(t);
    assert.equal(panel.hidden, true);
    assert.equal(button.getAttribute('aria-expanded'), 'false');
    assert.equal(document.activeElement, document.body);
    assert.deepEqual(calls, []);
    hover(window, video);
    assert.equal(panel.hidden, false, 'the panel opens with the pointer move itself');
    assert.equal(button.getAttribute('aria-expanded'), 'true');
    assert.equal(document.activeElement, document.body, 'hover opening must not steal focus');
    await flush();
    assert.equal(calls[0], '/media/SmartXRay/Items/' + item + '?positionMs=0');
    assert.match(panel.textContent, /Allgemeine Besetzung/);
    assert.match(panel.textContent, /Pia/);
    hover(window, document.body);
    await sleep(150);
    assert.equal(panel.hidden, false, 'leaving closes after a short delay, not immediately');
    await sleep(AFTER_CLOSE);
    assert.equal(panel.hidden, true);
    assert.equal(button.getAttribute('aria-expanded'), 'false');
    assert.equal(calls.length, 1, 'no further position requests after the panel closed');
});

test('Moving into the panel keeps it open; leaving both closes after the delay and a quick return cancels it', async t => {
    const { window, document, panel, video, button } = player(t);
    const header = document.createElement('div');
    header.className = 'skinHeader osdHeader';
    header.innerHTML = '<button class="headerBackButton">Zurück</button>';
    document.body.append(header);
    hover(window, video);
    await flush();
    assert.equal(panel.hidden, false);
    hover(window, panel.querySelector('h2'));
    await sleep(550);
    assert.equal(panel.hidden, false, 'moving from the player into the panel must not schedule a close');
    hover(window, panel);
    await sleep(550);
    assert.equal(panel.hidden, false);
    hover(window, header.querySelector('.headerBackButton'));
    await sleep(550);
    assert.equal(panel.hidden, false, 'the player title bar (.osdHeader) counts as part of the player');
    hover(window, document.body);
    await sleep(150);
    assert.equal(panel.hidden, false);
    hover(window, video);
    await sleep(550);
    assert.equal(panel.hidden, false, 'returning to the player before the delay elapses cancels the close');
    hover(window, document.body);
    await sleep(150);
    assert.equal(panel.hidden, false);
    await sleep(AFTER_CLOSE);
    assert.equal(panel.hidden, true);
    assert.equal(button.getAttribute('aria-expanded'), 'false');
    hover(window, video);
    await flush();
    assert.equal(panel.hidden, false);
    leaveWindow(window);
    await sleep(150);
    assert.equal(panel.hidden, false);
    await sleep(AFTER_CLOSE);
    assert.equal(panel.hidden, true, 'leaving the whole window counts as leaving player and panel');
    assert.equal(button.getAttribute('aria-expanded'), 'false');
});

test('A click pins a panel that opened on hover; a second click closes it without reopening in the same hover', async t => {
    const { window, document, calls, panel, video, button } = player(t);
    hover(window, video);
    await flush();
    assert.equal(panel.hidden, false);
    button.click();
    assert.equal(panel.hidden, false, 'clicking while the hover preview is open pins it');
    assert.equal(button.getAttribute('aria-expanded'), 'true');
    hover(window, document.body);
    await sleep(AFTER_CLOSE);
    assert.equal(panel.hidden, false, 'a pinned panel stays open after the pointer leaves');
    hover(window, video);
    await sleep(100);
    assert.equal(panel.hidden, false);
    button.click();
    assert.equal(panel.hidden, true);
    assert.equal(button.getAttribute('aria-expanded'), 'false');
    const before = calls.length;
    hover(window, video);
    await sleep(500);
    assert.equal(panel.hidden, true, 'closing via the button suppresses the rest of the current hover');
    assert.equal(calls.length, before, 'no position request while the closed panel is suppressed');
    hover(window, document.body);
    hover(window, video);
    await flush();
    assert.equal(panel.hidden, false, 'a new hover opens the panel again');
    button.click();
    hover(window, document.body);
    await sleep(AFTER_CLOSE);
    assert.equal(panel.hidden, false);
    assert.match(panel.textContent, /Pia/, 'pinning keeps the loaded cast');
});

test('X and Escape close the panel and block reopening until the pointer has left; the button still opens explicitly', async t => {
    const { window, document, calls, panel, video, button } = player(t);
    hover(window, video);
    await flush();
    assert.match(panel.textContent, /Pia/);
    const closeButton = panel.querySelector('.sxr-close');
    assert.equal(closeButton.getAttribute('aria-label'), 'X-Ray schließen');
    const before = calls.length;
    closeButton.click();
    assert.equal(panel.hidden, true);
    assert.equal(button.getAttribute('aria-expanded'), 'false');
    assert.equal(document.activeElement, button, 'explicit closing keeps its focus handoff to the X-Ray button');
    hover(window, video);
    await sleep(120);
    assert.equal(panel.hidden, true, 'X must not be undone by the next pointer move');
    assert.equal(calls.length, before);
    hover(window, document.body);
    hover(window, video);
    await flush();
    assert.equal(panel.hidden, false, 'leaving and re-entering opens the panel again');
    assert.equal(button.getAttribute('aria-expanded'), 'true');
    document.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }));
    assert.equal(panel.hidden, true);
    assert.equal(button.getAttribute('aria-expanded'), 'false');
    assert.equal(document.activeElement, button);
    hover(window, video);
    await sleep(120);
    assert.equal(panel.hidden, true, 'Escape must not be undone by the next pointer move either');
    button.click();
    await flush();
    assert.equal(panel.hidden, false, 'the X-Ray button opens the panel explicitly during the same hover');
    assert.equal(button.getAttribute('aria-expanded'), 'true');
    assert.match(panel.textContent, /Pia/);
});

test('Touch does not open the panel by hover, while tapping the X-Ray button still opens and toggles it', async t => {
    const { window, document, calls, panel, video, button } = player(t);
    document.body.dispatchEvent(new window.Event('touchstart', { bubbles: true }));
    hover(window, video);
    assert.equal(panel.hidden, true, 'a touch must not be mistaken for a hovering mouse');
    assert.deepEqual(calls, []);
    button.click();
    assert.equal(document.activeElement, panel.querySelector('.sxr-close'), 'the click path keeps its focus handoff');
    await flush();
    assert.equal(panel.hidden, false);
    assert.equal(button.getAttribute('aria-expanded'), 'true');
    assert.match(panel.textContent, /Pia/);
    button.click();
    assert.equal(panel.hidden, true);
    assert.equal(button.getAttribute('aria-expanded'), 'false');
});

test('With pointer events, touch and pen movement are ignored and only a hovering mouse opens the panel', async t => {
    const { window, document, calls, panel, video, button } = player(t, { pointerEvents: true });
    pointer(window, 'pointermove', video, { pointerType: 'touch' });
    pointer(window, 'pointermove', video, { pointerType: 'pen' });
    assert.equal(panel.hidden, true);
    assert.deepEqual(calls, []);
    pointer(window, 'pointermove', video, { pointerType: 'mouse' });
    assert.equal(panel.hidden, false);
    assert.equal(button.getAttribute('aria-expanded'), 'true');
    await flush();
    assert.equal(calls[0], '/media/SmartXRay/Items/' + item + '?positionMs=0');
    pointer(window, 'pointerout', video, { pointerType: 'mouse', relatedTarget: null });
    await sleep(150);
    assert.equal(panel.hidden, false);
    await sleep(AFTER_CLOSE);
    assert.equal(panel.hidden, true);
    assert.equal(button.getAttribute('aria-expanded'), 'false');
});

test('A rebuilt player gets fresh hover state, reattaches the controls and opens for the new title', async t => {
    const { window, document, api, calls, panel, video, button } = player(t);
    hover(window, video);
    await flush();
    assert.equal(panel.hidden, false);
    document.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }));
    hover(window, video);
    assert.equal(panel.hidden, true, 'the closed panel stays suppressed during the old hover');
    const next = rebuildPlayer(window, document, other);
    api.result = { ...api.result, ItemId: other };
    next.video.dispatchEvent(new window.Event('loadedmetadata'));
    assert.equal(panel.hidden, true, 'a transient panel from the old player does not stay open on the new one');
    assert.equal(button.getAttribute('aria-expanded'), 'false');
    assert.equal(toggleHost(next.page), button.parentElement, 'the X-Ray button follows the new settings button');
    assert.equal(panel.parentElement, next.page);
    hover(window, next.video);
    await flush();
    assert.equal(panel.hidden, false, 'the dismissal from the old player does not block the new player');
    assert.equal(button.getAttribute('aria-expanded'), 'true');
    assert.match(calls.at(-1), new RegExp('/media/SmartXRay/Items/' + other + '\\?positionMs=0$'));
    assert.match(panel.textContent, /Pia/);
});

test('A pinned panel survives a player rebuild and loads the new title', async t => {
    const { window, document, api, calls, panel, video, button } = player(t);
    hover(window, video);
    await flush();
    button.click();
    assert.equal(panel.hidden, false);
    const next = rebuildPlayer(window, document, other);
    api.result = { ...api.result, ItemId: other, Entries: [{ Name: 'Neue Besetzung', Role: 'Neu' }] };
    next.video.dispatchEvent(new window.Event('loadedmetadata'));
    await flush();
    assert.equal(panel.hidden, false, 'a pinned panel stays open across the rebuild');
    assert.equal(button.getAttribute('aria-expanded'), 'true');
    assert.equal(panel.parentElement, next.page);
    assert.match(calls.at(-1), new RegExp('/media/SmartXRay/Items/' + other + '\\?positionMs=0$'));
    assert.match(panel.textContent, /Neue Besetzung/);
    hover(window, document.body);
    await sleep(AFTER_CLOSE);
    assert.equal(panel.hidden, false, 'the rebuilt panel remains pinned');
});

function toggleHost(page) {
    return page.querySelector('.btnVideoOsdSettings').parentElement;
}

test('TMDB extras load portraits through the character image route, keep existing portrait paths and show compact attribution', async t => {
    const { window, api, calls, panel, button } = player(t);
    window.URL.createObjectURL = () => 'blob:local';
    api.result = { ItemId: item, InScene: false, StartMs: 0, EndMs: 9000, Language: 'de', Tmdb: true,
        Entries: [
            { Name: 'Lokale Person', Key: 'jf-local', CharacterImageId: 'local' },
            { Name: 'TMDB Person', Key: 'tm-12345-a1b2c3d4', Role: 'Gast', CharacterImageId: 'tmdb' },
            { Name: 'Jellyfin Porträt', Key: 'jf-other', ImageId: item },
            { Name: 'Ohne Bild', Key: 'jf-none' }
        ] };
    button.click();
    await flush();
    assert.equal(calls[0], '/media/SmartXRay/Items/' + item + '?positionMs=0');
    assert.equal(calls[1].type, 'GET');
    assert.equal(calls[1].url, '/media/SmartXRay/Items/' + item + '/Characters/jf-local/Image');
    assert.equal(calls[2].type, 'GET');
    assert.equal(calls[2].url, '/media/SmartXRay/Items/' + item + '/Characters/tm-12345-a1b2c3d4/Image');
    const rows = panel.querySelectorAll('li');
    assert.equal(rows.length, 4);
    assert.equal(rows[0].querySelector('img').src, 'blob:local');
    assert.equal(rows[1].querySelector('img').src, 'blob:local', 'the tmdb marker loads its portrait as an authenticated blob');
    assert.match(rows[1].textContent, /TMDB Person/);
    assert.match(rows[1].textContent, /Gast/);
    assert.equal(rows[2].querySelector('img').src, 'https://jellyfin.invalid/media/Items/' + item + '/Images/Primary');
    assert.equal(rows[3].querySelector('img'), null);
    const notes = panel.querySelectorAll('.sxr-tmdb-note');
    assert.equal(notes.length, 1);
    assert.equal(notes[0].className, 'sxr-note sxr-tmdb-note');
    assert.match(notes[0].textContent, /Besetzung und Bilder teilweise von TMDB\. Nicht von TMDB unterstützt oder zertifiziert\./);
    const required = notes[0].querySelector('.sxr-tmdb-required');
    assert.ok(required, 'the mandatory English TMDB notice is present');
    assert.equal(required.getAttribute('lang'), 'en');
    assert.equal(required.textContent, 'This program uses TMDB and the TMDB APIs but is not endorsed, certified, or otherwise approved by TMDB.');
    const logo = notes[0].querySelector('img.sxr-tmdb-logo');
    assert.ok(logo, 'the official TMDB logo is embedded in the attribution');
    const logoSource = logo.getAttribute('src');
    assert.match(logoSource, /^data:image\/svg\+xml;base64,/, 'the logo is embedded locally and not hotlinked');
    assert.doesNotMatch(logoSource, /^https?:/);
    assert.match(window.atob(logoSource.split(',')[1]), /^<svg[\s>]/);
    assert.equal(logo.getAttribute('alt'), 'TMDB');
    const logoLink = logo.closest('a');
    assert.equal(logoLink.getAttribute('href'), 'https://www.themoviedb.org');
    assert.equal(logoLink.getAttribute('target'), '_blank');
    assert.equal(logoLink.getAttribute('rel'), 'noopener noreferrer');
    assert.equal(notes[0].querySelectorAll('img').length, 1, 'the attribution contains no external images');
    assert.equal(panel.lastElementChild, notes[0], 'the attribution is shown below the cast');
    const detail = notes[0].querySelector('.sxr-tmdb-detail');
    assert.ok(detail, 'the full notices live in a collapsible detail');
    assert.equal(detail.hidden, true, 'the long TMDB text is hidden by default');
    assert.equal(notes[0].querySelector('.sxr-tmdb-info').getAttribute('aria-expanded'), 'false');
    assert.equal(notes[0].querySelector('.sxr-tmdb-info').getAttribute('aria-controls'), detail.id);
    notes[0].querySelector('.sxr-tmdb-info').click();
    assert.equal(detail.hidden, false, 'the info control reveals the required notices');
    assert.equal(notes[0].querySelector('.sxr-tmdb-info').getAttribute('aria-expanded'), 'true');
});

test('The TMDB attribution appears only when the result carries tmdb: true', async t => {
    const { window, api, panel, video, button } = player(t);
    button.click();
    await flush();
    assert.match(panel.textContent, /Pia/);
    assert.equal(panel.querySelector('p.sxr-note'), null, 'no attribution without tmdb in the result');
    assert.equal(panel.querySelector('.sxr-tmdb-logo'), null, 'no TMDB logo without tmdb in the result');
    api.result = { ItemId: item, InScene: false, StartMs: 0, EndMs: 9000, Language: 'de', Tmdb: true,
        Entries: [{ Name: 'Mit TMDB', Key: 'tm-7-abc' }] };
    video.currentTime = 5;
    video.dispatchEvent(new window.Event('seeked'));
    await flush();
    let notes = panel.querySelectorAll('.sxr-tmdb-note');
    assert.equal(notes.length, 1);
    assert.match(notes[0].textContent, /Besetzung und Bilder teilweise von TMDB\. Nicht von TMDB unterstützt oder zertifiziert\./);
    assert.match(notes[0].textContent, /This program uses TMDB and the TMDB APIs but is not endorsed, certified, or otherwise approved by TMDB\./);
    assert.ok(notes[0].querySelector('img.sxr-tmdb-logo[src^="data:image/svg+xml"]'));
    assert.equal(notes[0].querySelector('.sxr-tmdb-required').getAttribute('lang'), 'en');
    assert.equal(notes[0].querySelector('.sxr-tmdb-detail').hidden, true, 'long attribution text stays collapsed by default');
    assert.match(panel.textContent, /Mit TMDB/);
    api.result = { ...api.result, Tmdb: false, StartMs: 9000, EndMs: 16000, Entries: [{ Name: 'Ohne TMDB', Key: 'jf-7' }] };
    video.currentTime = 10;
    video.dispatchEvent(new window.Event('seeked'));
    await flush();
    notes = panel.querySelectorAll('.sxr-tmdb-note');
    assert.equal(notes.length, 0, 'the attribution disappears when the result no longer uses TMDB data');
    assert.equal(panel.querySelectorAll('.sxr-tmdb-logo').length, 0, 'the TMDB logo disappears with the attribution');
    assert.equal(panel.querySelectorAll('.sxr-tmdb-note').length, 0);
    assert.match(panel.textContent, /Ohne TMDB/);
    assert.doesNotMatch(panel.textContent, /Mit TMDB/);
});

async function admin(t, config = {}, stats = {}, faceReferences = {}) {
    const html = read('admin.html');
    assert.equal(html.includes('$' + '{'), false, 'Avoid interpolation by Jellyfin translateHtml');
    const ctx = setup(t, html);
    const { window, api, document } = ctx;
    const el = key => document.getElementById('sxr-' + key);
    api.result = {
        Settings: { Enabled: true, LibraryIds: [other], Sidecars: true, Remote: false, LocalAnalysis: false,
            Hardware: false, Throttle: true, CpuThreads: 2, RamMb: 128, GpuIndex: 0, DutyPercent: 60, RequestsPerMinute: 4, MinConfidence: 0.88,
            FaceRecognition: false, FaceFfmpeg: false, FaceJellyfinReferences: true, FaceTmdbReferences: false,
            FaceThreshold: .55, FaceRamMb: 512, ...config },
        Libraries: [{ Id: other, Name: 'Filme <b>HTML</b>' }, { Id: item, Name: 'Serien' }],
        Stats: { Hits: 3, Misses: 1, Titles: 4, WithScenes: 2, Missing: 2, Pending: 1, WorkingSetMb: 100,
            CpuSeconds: 4.4, ActiveStreams: 2, Bytes: 2097152, RemoteReady: true, FaceReady: false, FaceWindows: 8, FaceMatches: 3, ...stats },
        FaceReferences: { TmdbPermitted: false, TmdbConfigured: false, MaxPerActor: 8, ...faceReferences }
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

test('Admin character assignment edits are prefilled, saved as a complete override and can be removed', async t => {
    const { el, window, api, calls } = await admin(t);
    api.getItems = async () => ({ Items: [{ Type: 'Movie', Name: 'Film', Id: item }] });
    const entry = {
        key: 'hero-a', name: 'Demo Darsteller', role: 'Spider-Man', characterId: 'hero',
        characterName: 'Spider-Man', characterAliases: ['Peter Parker'],
        masked: true, assignmentCertainty: 'estimated', actorId: 'demo-a', twinGroup: 'martin-twins',
        characterImageId: 'local', imageId: null
    };
    api.getJSON = async url => url.endsWith('/Admin') ? api.result : { itemId: item, entries: [entry] };
    api.ajax = async options => { calls.push(options); return { status: 204 }; };
    const submit = name => el(name).dispatchEvent(new window.Event('submit', { cancelable: true }));
    el('search').elements.query.value = 'Film';
    submit('search');
    await flush();

    const cast = el('cast').elements;
    assert.equal(cast.key.value, 'hero-a');
    assert.equal(el('cast-fields').disabled, false);
    assert.equal(cast.characterId.value, 'hero');
    assert.equal(cast.characterName.value, 'Spider-Man');
    assert.equal(cast.aliases.value, 'Peter Parker');
    assert.equal(cast.actorId.value, 'demo-a');
    assert.equal(cast.twinGroup.value, 'martin-twins');
    assert.equal(cast.masked.value, 'true');
    assert.equal(cast.assignment.value, 'estimated');
    assert.equal(cast.characterImage.value, 'true');
    assert.match(el('cast-current').textContent, /maskiert\/kostümiert/);
    assert.match(el('cast-current').textContent, /Zuordnung geschätzt/);

    cast.characterName.value = 'Nachtfalter';
    cast.aliases.value = 'Nachtfalter, Elias Vance';
    cast.masked.value = 'true';
    cast.assignment.value = 'confirmed';
    cast.actorName.value = 'Demo Maskierter';
    submit('cast');
    await flush();
    const saved = calls.find(call => call && typeof call === 'object'
        && call.url.endsWith('/Items/' + item + '/Cast') && call.type === 'POST');
    assert.ok(saved, 'the manual override is posted');
    assert.deepEqual(JSON.parse(saved.data), {
        key: 'hero-a', actorId: 'demo-a', actorName: 'Demo Maskierter', characterId: 'hero',
        characterName: 'Nachtfalter', aliases: ['Nachtfalter', 'Elias Vance'], masked: true,
        twinGroup: 'martin-twins', assignment: 'confirmed', characterImage: true
    });
    assert.equal(el('cast-result').textContent, 'Zuordnung gespeichert.');

    window.confirm = () => true;
    el('cast-reset').click();
    await flush();
    const removed = calls.find(call => call && typeof call === 'object' && call.type === 'DELETE');
    assert.equal(removed.url, '/media/SmartXRay/Items/' + item + '/Cast/hero-a');
    assert.equal(el('cast-result').textContent, 'Überschreibung entfernt.');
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

// --- 0.4.0.0 face references, rights and assignment -----------------------------------------------

const settle = async () => { for (let i = 0; i < 6; i++) await flush(); };
const posted = calls => calls.filter(call => call && typeof call === 'object' && call.type === 'POST');
const deleted = calls => calls.filter(call => call && typeof call === 'object' && call.type === 'DELETE');

function referenceView(overrides = {}) {
    return {
        ItemId: item, JellyfinEnabled: true, TmdbEnabled: false, TmdbPermitted: false, TmdbConfigured: false,
        MaxReferencesPerActor: 8,
        Windows: { Pending: 0, Completed: 0, WithMatches: 0, LastStartMs: null, LastMatches: 0, LastSource: null },
        Actors: [{
            Identity: 'jf:' + 'a'.repeat(32), Name: 'Ada Lovelace', Role: 'Mathematikerin', Key: 'jf-ada',
            JellyfinId: 'ada', TmdbId: null, InJellyfin: true, InTmdb: false, Sources: ['jellyfin'],
            References: [], Gaps: ['jellyfin_image_missing']
        }],
        ...overrides
    };
}

// Routes the three GETs of the reference view (Admin, cast, references) through the mock API.
async function referenceAdmin(t, { config = {}, stats = {}, faceReferences = {}, view, roles } = {}) {
    const ctx = await admin(t, config, stats, faceReferences);
    const { api, calls } = ctx;
    const roleData = roles ?? { ItemId: item, Entries: [] };
    api.getJSON = async url => {
        calls.push(url);
        if (url.endsWith('/Admin')) return api.result;
        if (url.endsWith('/References')) return typeof view === 'function' ? view() : view;
        return roleData;
    };
    return ctx;
}

async function pickItem(ctx, id = item) {
    const { el, window } = ctx;
    const select = el('item');
    const option = window.document.createElement('option');
    option.value = id;
    option.textContent = 'Titel';
    select.replaceChildren(option);
    select.value = id;
    select.dispatchEvent(new window.Event('change'));
    await settle();
}

function chooseReferenceFile(input, { name = 'portraet.jpg', type = 'image/jpeg', bytes = Uint8Array.from([0xff, 0xd8, 0xff, 0xe0, 1, 2, 3, 4]), size } = {}) {
    const file = {
        name, type, size: size ?? bytes.length,
        // jsdom's File has no arrayBuffer(); provide the same contract a browser File offers.
        arrayBuffer: async () => bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength)
    };
    Object.defineProperty(input, 'files', { value: [file], configurable: true });
    return file;
}

async function submitReference(ctx, form) {
    form.dispatchEvent(new ctx.window.Event('submit', { cancelable: true }));
    await settle();
}

test('Reference settings send both flags, explain rights and warn when the TMDB permission is missing', async t => {
    const { el, calls, api } = await admin(t,
        { FaceRecognition: true, FaceJellyfinReferences: true, FaceTmdbReferences: false },
        { FaceReady: true }, { TmdbPermitted: false, TmdbConfigured: true });
    const form = el('settings');
    const jellyfin = form.elements.faceJellyfinReferences;
    const tmdb = form.elements.faceTmdbReferences;
    assert.equal(jellyfin.checked, true, 'Jellyfin/legacy references default on');
    assert.equal(tmdb.checked, false, 'TMDB references default off');
    assert.match(jellyfin.closest('label').textContent, /Herkunft nicht verifiziert/);
    assert.match(jellyfin.closest('label').textContent, /Rechte und die TMDB-Bedingungen selbst prüfen/);
    assert.match(jellyfin.closest('label').textContent, /abschaltbar/);
    assert.match(tmdb.closest('label').textContent, /schriftlicher Sondervereinbarung/);
    assert.match(tmdb.closest('label').textContent, /SMARTXRAY_TMDB_FACE_REFERENCES=1/);
    assert.match(tmdb.closest('label').textContent, /Standard: aus/);
    assert.match(tmdb.closest('label').textContent, /TMDB-Anzeige.*unabhängig/);
    assert.equal(el('face-options').hidden, false);
    assert.equal(el('ref-tmdb-warning').hidden, true, 'no warning while TMDB references are off');
    assert.equal(el('reference-state').textContent, 'Jellyfin/Altbestand an · TMDB aus');

    tmdb.click();
    await flush();
    assert.equal(el('ref-tmdb-warning').hidden, false, 'warning for the missing written TMDB permission');
    assert.equal(el('ref-tmdb-warning').getAttribute('role'), 'status');
    assert.match(el('ref-tmdb-warning').textContent, /Selbstauskunft fehlt/);
    assert.match(el('ref-tmdb-warning').textContent, /SMARTXRAY_TMDB_FACE_REFERENCES=1/);

    api.result.Settings.FaceTmdbReferences = true;
    form.requestSubmit();
    await settle();
    const writes = posted(calls);
    assert.equal(writes.length, 1);
    const body = JSON.parse(writes[0].data);
    assert.equal(body.faceJellyfinReferences, true);
    assert.equal(body.faceTmdbReferences, true);
    assert.equal(body.faceRecognition, true);
    assert.equal(body.faceThreshold, .55);
    assert.match(el('save-result').textContent, /gespeichert/);
    assert.equal(el('ref-tmdb-warning').hidden, false, 'warning remains after saving while the permission is missing');
    assert.equal(el('reference-state').textContent, 'Jellyfin/Altbestand an · TMDB wirkungslos (Selbstauskunft fehlt)');

    tmdb.click();
    await flush();
    assert.equal(el('ref-tmdb-warning').hidden, true, 'unchecking hides the warning');
    assert.equal(el('reference-state').textContent, 'Jellyfin/Altbestand an · TMDB wirkungslos (Selbstauskunft fehlt)', 'the overview keeps the last saved server state until saved again');
    tmdb.click();
    await flush();
    form.elements.faceRecognition.click();
    await flush();
    assert.equal(el('face-options').hidden, true, 'reference switches only apply with face recognition enabled');
    assert.equal(el('face-options').disabled, true);
    assert.equal(jellyfin.matches(':disabled'), true, 'the reference switches are inactive without face recognition');
    assert.equal(tmdb.matches(':disabled'), true);
    assert.match(el('ref-tmdb-warning').textContent, /Gesichtserkennung ist ausgeschaltet/);
});

test('A persisted TMDB reference flag without environment permission is warned about on load', async t => {
    const missing = await admin(t, { FaceRecognition: true, FaceJellyfinReferences: true, FaceTmdbReferences: true },
        { FaceReady: true }, { TmdbPermitted: false, TmdbConfigured: true });
    assert.equal(missing.el('ref-tmdb-warning').hidden, false, 'the saved flag triggers the warning immediately');
    assert.match(missing.el('ref-tmdb-warning').textContent, /Selbstauskunft fehlt/);
    assert.match(missing.el('ref-tmdb-warning').textContent, /SMARTXRAY_TMDB_FACE_REFERENCES=1/);
    assert.equal(missing.el('reference-state').textContent, 'Jellyfin/Altbestand an · TMDB wirkungslos (Selbstauskunft fehlt)');

    const allowed = await admin(t, { FaceRecognition: true, FaceJellyfinReferences: true, FaceTmdbReferences: true },
        { FaceReady: true }, { TmdbPermitted: true, TmdbConfigured: true });
    assert.equal(allowed.el('ref-tmdb-warning').hidden, true, 'no warning with permission and key');
    assert.equal(allowed.el('reference-state').textContent, 'Jellyfin/Altbestand an · TMDB an');
    assert.equal(allowed.el('settings').elements.faceTmdbReferences.checked, true);
});

test('Reference section shows sources, actors, metadata and translated gaps without automatic writes', async t => {
    const view = referenceView({
        JellyfinEnabled: true, TmdbEnabled: true, TmdbPermitted: true, TmdbConfigured: true,
        Windows: { Pending: 1, Completed: 2, WithMatches: 1, LastStartMs: 60_000, LastMatches: 1,
            LastSource: 'Lokaler Gesichtsabgleich · Trickplay', LastOutcome: 'matched',
            LastReferenceCount: 4, LastReferenceTotal: 6, LastUsableFrames: 8, LastFrameTotal: 8 },
        Actors: [
            { Identity: 'tmdb:501', Name: 'Ada Lovelace', Role: 'Mathematikerin', Key: 'tmdb-501-abc',
                JellyfinId: 'ada', TmdbId: 501, InJellyfin: true, InTmdb: true, Sources: ['jellyfin', 'tmdb', 'operator'],
                References: [
                    { Id: 7, Source: 'operator', Rights: 'operator-confirmed', Bytes: 12345, Expires: null, Note: 'Eigenes Porträt' },
                    { Id: 8, Source: 'tmdb', Rights: 'tmdb-written-permission-attested', Bytes: 2097152, Expires: 1767225600, Note: null }
                ], Gaps: [] },
            { Identity: 'jf:' + 'b'.repeat(32), Name: 'Grace Hopper', Role: 'Admiralin', Key: 'jf-grace',
                JellyfinId: 'grace', TmdbId: null, InJellyfin: true, InTmdb: false, Sources: ['jellyfin'], References: [],
                Gaps: ['jellyfin_disabled', 'jellyfin_image_missing', 'tmdb_disabled'] },
            { Identity: 'name:' + 'c'.repeat(32), Name: 'Altbestand Person', Role: null, Key: 'name-old',
                JellyfinId: null, TmdbId: null, InJellyfin: true, InTmdb: false, Sources: ['jellyfin-cache'],
                References: [
                    { Id: null, Source: 'jellyfin', Rights: 'library-origin-unverified', Bytes: 2048, Expires: null, Note: null },
                    { Id: 99, Source: 'jellyfin-cache', Rights: 'library-origin-unverified', Bytes: 4096, Expires: null, Note: 'Altbestand' }
                ], Gaps: [] },
            { Identity: 'tmdb:777', Name: 'Alan Turing', Role: 'Gast', Key: 'tm-777-xyz',
                JellyfinId: null, TmdbId: 777, InJellyfin: false, InTmdb: true, Sources: ['tmdb'], References: [],
                Gaps: ['no_references', 'tmdb_permission', 'tmdb_key_missing', 'tmdb_image_missing'] }
        ]
    });
    let currentView = view;
    const ctx = await referenceAdmin(t, {
        config: { FaceRecognition: true, FaceJellyfinReferences: true, FaceTmdbReferences: true },
        stats: { FaceReady: true }, faceReferences: { TmdbPermitted: true, TmdbConfigured: true }, view: () => currentView
    });
    const { el, calls } = ctx;
    assert.equal(el('reference-state').textContent, 'Jellyfin/Altbestand an · TMDB an');
    await pickItem(ctx);

    assert.equal(el('ref-jellyfin').textContent, 'An');
    assert.equal(el('ref-jellyfin').dataset.state, 'on');
    assert.equal(el('ref-tmdb').textContent, 'An');
    assert.equal(el('ref-permission').textContent, 'Selbstauskunft gesetzt');
    assert.equal(el('ref-permission').dataset.state, 'on');
    assert.equal(el('ref-key').textContent, 'Vorhanden');
    assert.equal(el('tmdb-load').disabled, false);
    assert.match(el('tmdb-load-hint').textContent, /schriftlicher TMDB-Sondervereinbarung/);
    assert.match(el('reference-windows').textContent, /2 Fenster abgeschlossen, 1 mit Treffern, 1 vorgemerkt/);
    assert.match(el('reference-windows').textContent, /Letztes Ergebnis: 1 Treffer im Fenster ab 1:00 Minute\(n\)/);
    assert.match(el('reference-windows').textContent, /Lokaler Gesichtsabgleich · Trickplay/);
    assert.match(el('reference-windows').textContent, /Befund: Treffer bestätigt/);
    assert.match(el('reference-windows').textContent, /Referenzbilder: 4 von 6 nutzbar/);
    assert.equal(el('references-result').getAttribute('role'), 'status');
    assert.equal(el('references-result').textContent, '');
    assert.equal(posted(calls).length, 0, 'selecting a title must not start any write');
    assert.equal(deleted(calls).length, 0);
    assert.equal(calls.some(call => call === '/media/SmartXRay/Items/' + item + '/References'), true, 'the view is loaded with a GET');
    assert.equal(calls.some(call => call === '/media/SmartXRay/Items/' + item), true);

    const actors = el('reference-actors').querySelectorAll('article.sxr-actor');
    assert.equal(actors.length, 4);
    assert.equal(actors[0].dataset.identity, 'tmdb:501');
    const first = actors[0].textContent;
    assert.match(first, /Ada Lovelace/);
    assert.match(first, /Rolle: Mathematikerin/);
    assert.match(first, /Identität: tmdb:501/);
    assert.match(first, /Quellen: Jellyfin, TMDB, Admin-Upload/);
    assert.match(first, /Referenzen: 2 von max\. 8/);
    const firstRefs = actors[0].querySelectorAll('.sxr-ref');
    assert.equal(firstRefs.length, 2);
    assert.match(firstRefs[0].textContent, /Admin-Upload/);
    assert.match(firstRefs[0].textContent, /Rechte: vom Betreiber bestätigt/);
    assert.match(firstRefs[0].textContent, /12,1 KiB/);
    assert.match(firstRefs[0].textContent, /Kein Ablauf/);
    assert.match(firstRefs[0].textContent, /Notiz: Eigenes Porträt/);
    assert.match(firstRefs[1].textContent, /TMDB/);
    assert.match(firstRefs[1].textContent, /Rechte: schriftliche TMDB-Freigabe – Selbstauskunft, ungeprüft/);
    assert.match(firstRefs[1].textContent, /2 MiB/);
    assert.match(firstRefs[1].textContent, /Gültig bis 01\.01\.2026/);
    assert.equal(actors[0].querySelectorAll('.sxr-ref-delete').length, 2, 'managed operator and TMDB references are deletable');
    assert.equal(actors[0].querySelector('.sxr-tmdb-only'), null, 'local actors are not labelled as TMDB-only');

    assert.equal(actors[1].querySelectorAll('[data-gap]').length, 3);
    const gapText = code => actors[1].querySelector('[data-gap="' + code + '"]').textContent;
    assert.match(gapText('jellyfin_disabled'), /ausgeschaltet/);
    assert.match(gapText('jellyfin_image_missing'), /Kein lokales Jellyfin-Porträt/);
    assert.match(gapText('tmdb_disabled'), /TMDB-Referenzen sind als Quelle ausgeschaltet/);
    assert.match(actors[1].textContent, /Keine nutzbare Referenz/);
    assert.equal(actors[1].querySelectorAll('.sxr-ref-delete').length, 0);

    assert.match(actors[2].textContent, /Quellen: Jellyfin-Altbestand/);
    assert.match(actors[2].textContent, /Rolle: ohne Angabe/);
    assert.match(actors[2].textContent, /Referenzen: 2 von max\. 8/);
    const readOnly = actors[2].querySelectorAll('.sxr-ref');
    assert.equal(readOnly.length, 2);
    assert.match(readOnly[0].textContent, /Jellyfin/);
    assert.match(readOnly[0].textContent, /Rechte: Herkunft nicht verifiziert/);
    assert.match(readOnly[0].textContent, /2 KiB/);
    assert.match(readOnly[0].textContent, /Kein Ablauf/);
    assert.match(readOnly[1].textContent, /Jellyfin-Altbestand/);
    assert.match(readOnly[1].textContent, /4 KiB/);
    assert.match(readOnly[1].textContent, /Notiz: Altbestand/);
    assert.equal(actors[2].querySelectorAll('.sxr-ref-delete').length, 0, 'read-only sources never offer deletion');

    assert.equal(actors[3].dataset.tmdbOnly, 'true');
    const tmdbOnly = actors[3].querySelector('.sxr-tmdb-only');
    assert.ok(tmdbOnly);
    assert.match(tmdbOnly.textContent, /geschätzter Treffer/);
    assert.match(tmdbOnly.textContent, /nicht automatisch als anwesend/);
    assert.match(actors[3].querySelector('[data-gap="no_references"]').textContent, /Keine Referenz/);
    assert.match(actors[3].querySelector('[data-gap="tmdb_permission"]').textContent, /Selbstauskunft zur TMDB-Freigabe fehlt/);
    assert.match(actors[3].querySelector('[data-gap="tmdb_key_missing"]').textContent, /TMDB-Schlüssel fehlt/);
    assert.match(actors[3].querySelector('[data-gap="tmdb_image_missing"]').textContent, /kein Porträt/);

    const forms = el('reference-actors').querySelectorAll('form.sxr-upload');
    assert.equal(forms.length, 4);
    for (const form of forms) {
        const file = form.querySelector('input[type=file]');
        assert.equal(file.getAttribute('accept'), 'image/jpeg,image/png,image/webp');
        assert.equal(form.querySelector('input[name=rightsConfirmed]').required, true);
        assert.match(form.textContent, /Ich habe die Rechte für dieses Bild geprüft und bestätige/);
        assert.match(form.querySelector('button[type=submit]').textContent, /Referenz hochladen/);
    }

    currentView = referenceView({ JellyfinEnabled: false, TmdbEnabled: false, TmdbPermitted: false, TmdbConfigured: false, Actors: [] });
    el('references-reload').click();
    await settle();
    assert.equal(el('ref-jellyfin').textContent, 'Aus');
    assert.equal(el('ref-tmdb').textContent, 'Aus');
    assert.equal(el('ref-permission').textContent, 'Selbstauskunft fehlt');
    assert.equal(el('ref-permission').dataset.state, 'off');
    assert.equal(el('ref-key').textContent, 'Fehlt');
    assert.equal(el('tmdb-load').disabled, true);
    assert.match(el('tmdb-load-hint').textContent, /ausgeschaltet/);
    assert.match(el('references-result').textContent, /Referenzen neu geladen/);
    assert.equal(el('reference-actors').querySelectorAll('article.sxr-actor').length, 0);
    assert.match(el('reference-actors').textContent, /Keine Akteure/);
});

test('Reference upload requires confirmed rights, validates the file and sends pure base64', async t => {
    const identity = 'jf:' + 'd'.repeat(32);
    const actor = { Identity: identity, Name: 'Grace Hopper', Role: 'Admiralin', Key: 'jf-grace', JellyfinId: 'grace',
        TmdbId: null, InJellyfin: true, InTmdb: false, Sources: ['jellyfin'], References: [], Gaps: ['no_references'] };
    let currentView = referenceView({ Actors: [actor] });
    const ctx = await referenceAdmin(t, { config: { FaceRecognition: true, FaceJellyfinReferences: true }, stats: { FaceReady: true }, view: () => currentView });
    const { el, window, calls, api } = ctx;
    await pickItem(ctx);
    const form = () => el('reference-actors').querySelector('form.sxr-upload');
    const file = () => form().querySelector('input[type=file]');
    const rights = () => form().querySelector('input[name=rightsConfirmed]');
    const note = () => form().querySelector('input[name=note]');
    const expectNoWrite = () => {
        assert.equal(posted(calls).length, 0, 'no POST without a valid file and confirmed rights');
        assert.equal(deleted(calls).length, 0);
    };

    chooseReferenceFile(file(), { name: 'portraet.jpg', type: 'image/jpeg' });
    await submitReference(ctx, form());
    expectNoWrite();
    assert.equal(el('references-result').dataset.error, 'true');
    assert.match(el('references-result').textContent, /Ohne bestätigte Rechte kein Upload/);

    rights().checked = true;
    chooseReferenceFile(file(), { name: 'portraet.pdf', type: 'application/pdf' });
    await submitReference(ctx, form());
    expectNoWrite();
    assert.match(el('references-result').textContent, /Nur JPEG, PNG oder WebP/);

    chooseReferenceFile(file(), { name: 'riesig.webp', type: 'image/webp', size: 8 * 1024 * 1024 + 1 });
    await submitReference(ctx, form());
    expectNoWrite();
    assert.match(el('references-result').textContent, /8 MiB/);

    const bytes = Uint8Array.from([0xff, 0xd8, 0xff, 0xe0, 0x00, 0x10, 0x4a, 0x46, 0x49, 0x46, 0x00, 0x01]);
    chooseReferenceFile(file(), { name: 'portraet.jpg', type: 'image/jpeg', bytes });
    note().value = 'Eigenes Porträt – Rechte geprüft';
    rights().checked = true;
    api.ajax = async options => {
        calls.push(options);
        if (options.type === 'POST' && options.url.includes('/References/')) {
            currentView = referenceView({ Actors: [{ ...actor, References: [{ Id: 42, Source: 'operator',
                Rights: 'operator-confirmed', Bytes: bytes.length, Expires: null, Note: 'Eigenes Porträt – Rechte geprüft' }], Gaps: [] }] });
        }
        return { status: 204 };
    };
    await submitReference(ctx, form());
    const writes = posted(calls);
    assert.equal(writes.length, 1);
    assert.equal(writes[0].url, '/media/SmartXRay/References/' + encodeURIComponent(identity), 'the identity is URL encoded in the path');
    assert.equal(writes[0].contentType, 'application/json');
    const body = JSON.parse(writes[0].data);
    assert.deepEqual(Object.keys(body).sort(), ['image', 'name', 'note', 'rightsConfirmed']);
    assert.equal(body.name, 'Grace Hopper');
    assert.equal(body.note, 'Eigenes Porträt – Rechte geprüft');
    assert.equal(body.rightsConfirmed, true);
    assert.equal(body.image.startsWith('data:'), false, 'raw base64 without a data URL prefix');
    assert.equal(body.image, Buffer.from(bytes).toString('base64'));
    assert.deepEqual([...Buffer.from(body.image, 'base64')], [...bytes]);
    assert.match(el('references-result').textContent, /Referenz gespeichert/);
    assert.equal(el('references-result').dataset.error, 'false');
    const reloaded = el('reference-actors').querySelectorAll('.sxr-ref');
    assert.equal(reloaded.length, 1);
    assert.match(reloaded[0].textContent, /Admin-Upload/);
    assert.match(reloaded[0].textContent, /Rechte: vom Betreiber bestätigt/);
    assert.match(reloaded[0].textContent, /12 B/);
    assert.match(reloaded[0].textContent, /Notiz: Eigenes Porträt – Rechte geprüft/);
    assert.equal(calls.filter(call => call === '/media/SmartXRay/Items/' + item + '/References').length, 2, 'the list reloads after upload');
    assert.equal(calls.filter(call => call === '/media/SmartXRay/Admin').length, 2, 'the statistics refresh after upload');
    assert.equal(el('references-result').dataset.error, 'false');

    // jsdom's File has no arrayBuffer(); the next upload exercises the FileReader fallback with a real File.
    const secondForm = el('reference-actors').querySelector('form.sxr-upload');
    const png = Uint8Array.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]);
    const realFile = new window.File([png], 'zweites.png', { type: 'image/png' });
    Object.defineProperty(secondForm.querySelector('input[type=file]'), 'files', { value: [realFile], configurable: true });
    secondForm.querySelector('input[name=rightsConfirmed]').checked = true;
    await submitReference(ctx, secondForm);
    const secondWrites = posted(calls);
    assert.equal(secondWrites.length, 2);
    const secondBody = JSON.parse(secondWrites[1].data);
    assert.equal(secondBody.image, Buffer.from(png).toString('base64'));
    assert.equal(secondBody.note, null, 'an empty note is sent as null');
    assert.equal(secondBody.name, 'Grace Hopper');
});

test('Deleting managed references asks for confirmation, uses the encoded identity path and leaves read-only sources alone', async t => {
    const localIdentity = 'jf:' + 'e'.repeat(32);
    const tmdbIdentity = 'tmdb:501';
    const operatorRef = { Id: 7, Source: 'operator', Rights: 'operator-confirmed', Bytes: 1024, Expires: null, Note: 'Eigenes Porträt' };
    const tmdbRef = { Id: 8, Source: 'tmdb', Rights: 'tmdb-written-permission-attested', Bytes: 2048, Expires: 1767225600, Note: null };
    const readOnly = { Id: null, Source: 'jellyfin', Rights: 'library-origin-unverified', Bytes: 512, Expires: null, Note: null };
    const cacheRef = { Id: 99, Source: 'jellyfin-cache', Rights: 'library-origin-unverified', Bytes: 1024, Expires: null, Note: null };
    const actorA = { Identity: tmdbIdentity, Name: 'Ada Lovelace', Role: 'Mathematikerin', Key: 'tmdb-501', JellyfinId: 'ada',
        TmdbId: 501, InJellyfin: true, InTmdb: true, Sources: ['jellyfin', 'operator', 'tmdb'], References: [operatorRef, tmdbRef], Gaps: [] };
    const actorB = { Identity: localIdentity, Name: 'Grace Hopper', Role: 'Admiralin', Key: 'jf-grace', JellyfinId: 'grace',
        TmdbId: null, InJellyfin: true, InTmdb: false, Sources: ['jellyfin', 'jellyfin-cache'], References: [readOnly, cacheRef], Gaps: [] };
    let currentView = referenceView({ Actors: [actorA, actorB] });
    const ctx = await referenceAdmin(t, { config: { FaceRecognition: true, FaceTmdbReferences: true }, stats: { FaceReady: true }, view: () => currentView });
    const { el, window, calls, api } = ctx;
    await pickItem(ctx);
    const buttons = () => Array.from(el('reference-actors').querySelectorAll('.sxr-ref-delete'));
    assert.equal(buttons().length, 2, 'only the operator and TMDB references are managed');
    assert.equal(buttons()[0].dataset.delete, '7');
    assert.equal(buttons()[1].dataset.delete, '8');

    const prompts = [];
    window.confirm = message => { prompts.push(message); return false; };
    buttons()[0].click();
    await settle();
    assert.equal(deleted(calls).length, 0, 'cancelling the dialog must not delete');
    assert.equal(prompts.length, 1);
    assert.match(prompts[0], /Referenz für „Ada Lovelace“ endgültig löschen/);
    assert.match(prompts[0], /Server entfernt/);
    assert.equal(buttons().length, 2);

    window.confirm = () => true;
    api.ajax = async options => {
        calls.push(options);
        if (options.type === 'DELETE') currentView = referenceView({ Actors: [{ ...actorA, References: [tmdbRef] }, actorB] });
        return { status: 204 };
    };
    buttons()[0].click();
    await settle();
    const writes = deleted(calls);
    assert.equal(writes.length, 1);
    assert.equal(writes[0].url, '/media/SmartXRay/References/' + encodeURIComponent(tmdbIdentity) + '/7');
    assert.match(el('references-result').textContent, /Referenz gelöscht/);
    assert.equal(buttons().length, 1);
    assert.equal(buttons()[0].dataset.delete, '8', 'TMDB references are deletable too');
    assert.equal([...el('reference-actors').querySelectorAll('.sxr-ref')].some(entry => entry.textContent.includes('Admin-Upload')), false);
    assert.equal(calls.filter(call => call === '/media/SmartXRay/Items/' + item + '/References').length, 2, 'the list reloads after deletion');
    assert.equal(calls.filter(call => call === '/media/SmartXRay/Admin').length, 2, 'the statistics refresh after deletion');

    api.ajax = async options => { calls.push(options); throw { status: 404 }; };
    buttons()[0].click();
    await settle();
    assert.equal(deleted(calls).length, 2);
    assert.equal(el('references-result').dataset.error, 'true');
    assert.match(el('references-result').textContent, /nicht gefunden/);
    assert.equal(buttons().length, 1);
});

test('TMDB references can only be loaded when enabled, permitted and configured', async t => {
    let currentView = referenceView({
        JellyfinEnabled: true, TmdbEnabled: true, TmdbPermitted: false, TmdbConfigured: true,
        Actors: [{ Identity: 'tmdb:777', Name: 'Alan Turing', Role: 'Gast', Key: 'tm-777-xyz', JellyfinId: null, TmdbId: 777,
            InJellyfin: false, InTmdb: true, Sources: ['tmdb'], References: [], Gaps: ['tmdb_permission'] }]
    });
    const ctx = await referenceAdmin(t, {
        config: { FaceRecognition: true, FaceJellyfinReferences: true, FaceTmdbReferences: true },
        stats: { FaceReady: true }, faceReferences: { TmdbPermitted: false, TmdbConfigured: true }, view: () => currentView
    });
    const { el, window, calls, api } = ctx;
    await pickItem(ctx);
    const button = el('tmdb-load');
    const hint = el('tmdb-load-hint');
    const click = () => button.dispatchEvent(new window.MouseEvent('click', { bubbles: true, cancelable: true }));

    assert.equal(button.disabled, true, 'no permission: the button is disabled');
    assert.match(hint.textContent, /Selbstauskunft zur TMDB-Freigabe fehlt/);
    assert.match(hint.textContent, /SMARTXRAY_TMDB_FACE_REFERENCES=1/);
    button.click();
    click();
    await settle();
    assert.equal(posted(calls).length, 0, 'no POST without the written permission and environment flag');
    assert.equal(el('references-result').textContent, '');

    currentView = referenceView({ JellyfinEnabled: true, TmdbEnabled: false, TmdbPermitted: true, TmdbConfigured: true, Actors: [] });
    el('references-reload').click();
    await settle();
    assert.equal(button.disabled, true, 'source disabled: the button is disabled');
    assert.match(hint.textContent, /ausgeschaltet/);
    click();
    await settle();
    assert.equal(posted(calls).length, 0);

    currentView = referenceView({ JellyfinEnabled: true, TmdbEnabled: true, TmdbPermitted: true, TmdbConfigured: false, Actors: [] });
    el('references-reload').click();
    await settle();
    assert.equal(button.disabled, true, 'key missing: the button is disabled');
    assert.match(hint.textContent, /TMDB-Schlüssel fehlt/);
    click();
    await settle();
    assert.equal(posted(calls).length, 0, 'no POST without a key');

    currentView = referenceView({ JellyfinEnabled: true, TmdbEnabled: true, TmdbPermitted: true, TmdbConfigured: true, Actors: [] });
    el('references-reload').click();
    await settle();
    assert.equal(button.disabled, false, 'enabled, permitted and configured: the button is available');
    assert.match(hint.textContent, /schriftlicher TMDB-Sondervereinbarung/);
    api.ajax = async options => { calls.push(options); return { saved: 3, skipped: 1, contacted: 4, waiting: 2, retryAfterSeconds: 901 }; };
    button.click();
    await settle();
    const writes = posted(calls);
    assert.equal(writes.length, 1);
    assert.equal(writes[0].url, '/media/SmartXRay/Items/' + item + '/References/Tmdb');
    assert.equal(writes[0].data, undefined, 'no body for the TMDB load');
    assert.match(el('references-result').textContent, /3 gespeichert, 1 übersprungen/);
    assert.match(el('references-result').textContent, /4 Personen kontaktiert/);
    assert.match(el('references-result').textContent, /2 Personen warten auf einen erneuten Versuch \(frühestens in 16 Minuten\)/);
    assert.equal(calls.filter(call => call === '/media/SmartXRay/Items/' + item + '/References').length, 5, 'the list reloads after the TMDB load');
    assert.equal(calls.filter(call => call === '/media/SmartXRay/Admin').length, 2, 'the statistics refresh after the TMDB load');
    assert.equal(el('tmdb-load').disabled, false);
});

test('All TMDB references can be deleted for a licence revocation without a permission gate', async t => {
    const operatorRef = { Id: 7, Source: 'operator', Rights: 'operator-confirmed', Bytes: 1024, Expires: null, Note: 'Eigenes Porträt' };
    const tmdbRefA = { Id: 8, Source: 'tmdb', Rights: 'tmdb-written-permission-attested', Bytes: 2048, Expires: 1767225600, Note: null };
    const tmdbRefB = { Id: 9, Source: 'tmdb', Rights: 'tmdb-written-permission-attested', Bytes: 4096, Expires: 1767225600, Note: 'Gast' };
    const actorA = { Identity: 'tmdb:501', Name: 'Ada Lovelace', Role: 'Mathematikerin', Key: 'tmdb-501', JellyfinId: 'ada',
        TmdbId: 501, InJellyfin: true, InTmdb: true, Sources: ['operator', 'tmdb'], References: [operatorRef, tmdbRefA], Gaps: [] };
    const actorB = { Identity: 'tmdb:777', Name: 'Alan Turing', Role: 'Gast', Key: 'tm-777', JellyfinId: null,
        TmdbId: 777, InJellyfin: false, InTmdb: true, Sources: ['tmdb'], References: [tmdbRefB], Gaps: [] };
    let currentView = referenceView({
        JellyfinEnabled: true, TmdbEnabled: true, TmdbPermitted: false, TmdbConfigured: false, Actors: [actorA, actorB]
    });
    const ctx = await referenceAdmin(t, {
        config: { FaceRecognition: true, FaceJellyfinReferences: true, FaceTmdbReferences: true },
        stats: { FaceReady: true, FaceWindows: 8, FaceMatches: 3 },
        faceReferences: { TmdbPermitted: false, TmdbConfigured: false }, view: () => currentView
    });
    const { el, window, calls, api } = ctx;
    await pickItem(ctx);
    const button = el('tmdb-delete');
    assert.equal(button.textContent, 'Alle TMDB-Referenzen löschen');
    assert.equal(button.disabled, false, 'cleanup is possible even without the TMDB permission');
    assert.equal(el('tmdb-load').disabled, true, 'the load button remains gated');
    assert.match(el('tmdb-delete-hint').textContent, /ausschließlich von TMDB geladene Referenzen/);
    assert.match(el('tmdb-delete-hint').textContent, /Admin-Uploads und Jellyfin-Porträts bleiben erhalten/);
    assert.match(el('tmdb-delete-hint').textContent, /vorgemerkte und laufende Prüfungen/);
    assert.equal(posted(calls).length, 0, 'loading the reference list must not delete anything');
    assert.equal(deleted(calls).length, 0);
    assert.equal(calls.some(call => call === '/media/SmartXRay/References/Tmdb/Delete'), false);
    const adminGets = () => calls.filter(call => typeof call === 'string' && call.endsWith('/Admin')).length;
    const referencesGets = () => calls.filter(call => call === '/media/SmartXRay/Items/' + item + '/References').length;
    assert.equal(adminGets(), 1);
    assert.equal(referencesGets(), 1);

    const prompts = [];
    window.confirm = message => { prompts.push(message); return false; };
    button.click();
    await settle();
    assert.equal(prompts.length, 1, 'deleting all TMDB references asks for confirmation');
    assert.match(prompts[0], /nur TMDB-Referenzen/);
    assert.match(prompts[0], /Admin-Uploads/);
    assert.match(prompts[0], /Jellyfin/);
    assert.match(prompts[0], /vorgemerkte und laufende Prüfungen/);
    assert.equal(posted(calls).length, 0, 'cancelling the dialog must not delete');
    assert.equal(button.disabled, false);

    window.confirm = () => true;
    api.ajax = async options => {
        calls.push(options);
        if (options.type === 'POST' && options.url.endsWith('/References/Tmdb/Delete')) {
            currentView = referenceView({
                JellyfinEnabled: true, TmdbEnabled: true, TmdbPermitted: false, TmdbConfigured: false,
                Actors: [{ ...actorA, References: [operatorRef], Sources: ['operator'] },
                    { ...actorB, References: [], Gaps: ['no_references', 'jellyfin_disabled', 'tmdb_permission'] }]
            });
        }
        return { deleted: 2 };
    };
    button.click();
    await settle();
    const writes = posted(calls);
    assert.equal(writes.length, 1);
    assert.equal(writes[0].url, '/media/SmartXRay/References/Tmdb/Delete');
    assert.equal(writes[0].data, undefined, 'no body for the TMDB deletion');
    assert.equal(el('references-result').textContent, '2 TMDB-Referenzen gelöscht.');
    assert.equal(el('references-result').dataset.error, 'false');
    assert.equal(adminGets(), 2, 'statistics refresh after deleting TMDB references');
    assert.equal(referencesGets(), 2, 'the reference list reloads after deleting TMDB references');
    assert.equal(el('reference-actors').querySelectorAll('.sxr-ref[data-source="tmdb"]').length, 0);
    const remaining = [...el('reference-actors').querySelectorAll('.sxr-ref')];
    assert.equal(remaining.length, 1, 'operator uploads survive the TMDB cleanup');
    assert.match(remaining[0].textContent, /Admin-Upload/);
    assert.equal(button.disabled, false);
    assert.equal(el('tmdb-load').disabled, true, 'the load button stays gated after cleanup');

    api.ajax = async options => { calls.push(options); throw { status: 403 }; };
    button.click();
    await settle();
    assert.equal(el('references-result').dataset.error, 'true');
    assert.match(el('references-result').textContent, /Zugriff auf die Administration fehlt/);
    assert.equal(el('references-result').textContent.includes('403'), false, 'no raw status codes or paths are shown');
    api.ajax = async options => { calls.push(options); throw { status: 500 }; };
    button.click();
    await settle();
    assert.equal(el('references-result').dataset.error, 'true');
    assert.match(el('references-result').textContent, /TMDB-Referenzen konnten nicht gelöscht werden/);
    assert.equal(button.disabled, false, 'the button is usable again after an error');
});

test('Discarding face results requires confirmation, posts once and reloads the list and statistics', async t => {
    const ctx = await referenceAdmin(t, {
        config: { FaceRecognition: true }, stats: { FaceReady: true, FaceWindows: 8, FaceMatches: 3 }, view: referenceView()
    });
    const { el, window, calls, api } = ctx;
    await pickItem(ctx);
    const adminGets = () => calls.filter(call => typeof call === 'string' && call.endsWith('/Admin')).length;
    const referencesGets = () => calls.filter(call => call === '/media/SmartXRay/Items/' + item + '/References').length;
    assert.equal(adminGets(), 1);
    assert.equal(referencesGets(), 1);

    const prompts = [];
    window.confirm = message => { prompts.push(message); return false; };
    el('references-reset').click();
    await settle();
    assert.equal(posted(calls).length, 0, 'cancelling the dialog must not discard results');
    assert.equal(prompts.length, 1);
    assert.match(prompts[0], /Gesichtsergebnisse verwerfen/);
    assert.match(prompts[0], /Alle Gesichtsfenster – auch vorgemerkte und laufende Prüfungen – werden verworfen/);
    assert.match(prompts[0], /Referenzen und Einstellungen bleiben erhalten/);

    window.confirm = () => true;
    api.ajax = async options => { calls.push(options); return { status: 204 }; };
    el('references-reset').click();
    await settle();
    const writes = posted(calls);
    assert.equal(writes.length, 1);
    assert.equal(writes[0].url, '/media/SmartXRay/References/Reset');
    assert.equal(writes[0].data, undefined);
    assert.match(el('references-result').textContent, /Gesichtsergebnisse verworfen/);
    assert.match(el('references-result').textContent, /vorgemerkte und laufende Prüfungen wurden verworfen/);
    assert.equal(el('references-result').dataset.error, 'false');
    assert.equal(adminGets(), 2, 'statistics refresh after the reset');
    assert.equal(referencesGets(), 2, 'the reference list reloads after the reset');
    assert.equal(el('references-reset').disabled, false);
    assert.equal(el('face-windows').textContent, '8');
});

test('Reference rendering never injects markup, paths or secrets and translates unknown gaps safely', async t => {
    const view = referenceView({
        ApiKey: 'tmdb-secret-key', Token: 'server-token-value', JellyfinEnabled: true, TmdbEnabled: false,
        Actors: [
            { Identity: 'jf:' + 'f'.repeat(32), Name: 'Ada <img src=x onerror="window.__pwned=1">', Role: '<b>Rolle</b>', Key: 'k',
                JellyfinId: 'f', TmdbId: null, InJellyfin: true, InTmdb: false, Sources: ['jellyfin', '<img src=x onerror="window.__pwned=4">'],
                FileName: '/var/lib/jellyfin/data/smart-xray/references/secret-abc.jpg', Path: 'C:\\secret\\portrait.jpg', Sha256: 'deadbeef',
                References: [{ Id: 5, Source: 'operator', Rights: '<script>window.__pwned=2</script>', Bytes: 100, Expires: null,
                    Note: '<img src=x onerror="window.__pwned=3"> /etc/passwd', FileName: '/data/smart-xray/references/hidden.jpg', Sha256: 'cafe' }],
                Gaps: ['unexpected_future_gap'] },
            { Identity: 'tmdb:9', Name: 'Ohne Bild', Role: null, Key: 'tm', JellyfinId: null, TmdbId: 9, InJellyfin: false, InTmdb: true,
                Sources: ['tmdb'], References: [], Gaps: ['tmdb_image_missing'] }
        ]
    });
    const ctx = await referenceAdmin(t, { config: { FaceRecognition: true }, stats: { FaceReady: true }, view });
    const { el, window } = ctx;
    await pickItem(ctx);
    const section = el('references');
    assert.equal(section.querySelectorAll('img,script,b,iframe').length, 0, 'payload text must never create elements');
    assert.equal(section.querySelector('[onerror]'), null, 'no event handler attributes from payload data');
    assert.equal(window.__pwned, undefined, 'no injected code ran');
    const text = section.textContent;
    assert.match(text, /Ada <img src=x onerror="window\.__pwned=1">/, 'the malicious name is shown literally');
    assert.match(text, /Rolle: <b>Rolle<\/b>/);
    assert.match(text, /Notiz: <img src=x onerror="window\.__pwned=3"> \/etc\/passwd/);
    assert.match(text, /Unbekannte Quelle/);
    assert.match(text, /Rechte: nicht ausgewiesen/);
    const unknownGap = el('reference-actors').querySelector('[data-gap="unexpected_future_gap"]');
    assert.ok(unknownGap);
    assert.match(unknownGap.textContent, /Weiterer Grund: unexpected_future_gap/);
    for (const hidden of ['/var/lib/jellyfin/data/smart-xray/references/secret-abc.jpg', 'C:\\secret\\portrait.jpg',
        'tmdb-secret-key', 'server-token-value', 'deadbeef', 'hidden.jpg', 'cafe']) {
        assert.equal(text.includes(hidden), false, 'the view must not display server paths or secrets: ' + hidden);
    }
});

test('Reference loading and permission errors are announced in the status region without writes', async t => {
    const ctx = await referenceAdmin(t, { config: { FaceRecognition: true }, stats: { FaceReady: true }, view: referenceView() });
    const { el, calls, api } = ctx;
    let resolveLoad;
    let rejectLoad;
    api.getJSON = url => {
        calls.push(url);
        if (url.endsWith('/Admin')) return Promise.resolve(api.result);
        if (url.endsWith('/References')) return new Promise((resolve, reject) => { resolveLoad = resolve; rejectLoad = reject; });
        return Promise.resolve({ ItemId: item, Entries: [] });
    };
    await pickItem(ctx);
    assert.equal(el('references-result').getAttribute('role'), 'status');
    assert.match(el('references-result').textContent, /Referenzen werden geladen/);
    assert.equal(el('references-result').dataset.error, 'false');
    assert.equal(el('reference-actors').querySelectorAll('article.sxr-actor').length, 0);
    resolveLoad(referenceView());
    await settle();
    assert.equal(el('references-result').textContent, '');
    assert.equal(el('reference-actors').querySelectorAll('article.sxr-actor').length, 1);
    assert.equal(el('ref-jellyfin').textContent, 'An');

    el('references-reload').click();
    await flush();
    assert.match(el('references-result').textContent, /Referenzen werden geladen/);
    rejectLoad({ status: 403 });
    await settle();
    assert.equal(el('references-result').dataset.error, 'true');
    assert.match(el('references-result').textContent, /Zugriff auf die Administration fehlt/);
    assert.equal(el('reference-actors').children.length, 0);
    assert.equal(el('ref-jellyfin').textContent, '–');
    assert.equal(posted(calls).length, 0);
    assert.equal(deleted(calls).length, 0);
    assert.equal(el('references-reload').disabled, false, 'the list can be reloaded again after an error');
});

test('Quellen und Lizenzen stay visible with an embedded TMDB logo, exact notices and safe links', async t => {
    const german = 'Besetzung und Bilder teilweise von TMDB. Nicht von TMDB unterstützt oder zertifiziert.';
    const english = 'This program uses TMDB and the TMDB APIs but is not endorsed, certified, or otherwise approved by TMDB.';
    const { el, window, document } = await admin(t, { Tmdb: false, FaceRecognition: false }, { FaceReady: false });
    const about = el('about');
    assert.ok(about, 'the Quellen und Lizenzen section exists');
    assert.equal(about.tagName, 'SECTION');
    assert.equal(about.hidden, false, 'the attribution is permanently visible');
    assert.equal(about.closest('[hidden]'), null, 'no hidden ancestor hides the attribution');
    assert.equal(about.parentElement, document.querySelector('main'), 'the section lives in main');
    assert.equal(about.parentElement.lastElementChild, about, 'the section is the last block of main, after the existing details');
    assert.equal(about.previousElementSibling.tagName, 'DETAILS');
    assert.equal(about.querySelector('h2').textContent, 'Quellen und Lizenzen');
    assert.equal(el('tools').hidden, true, 'the attribution does not depend on a selected title');

    const logo = about.querySelector('img[alt="TMDB"]');
    assert.ok(logo, 'the official TMDB logo is present');
    const source = logo.getAttribute('src');
    assert.match(source, /^data:image\/svg\+xml;base64,/, 'the logo is embedded locally');
    assert.doesNotMatch(source, /^https?:/, 'the logo is not hotlinked');
    assert.equal(about.querySelectorAll('img').length, 1, 'only the embedded logo is used');
    assert.equal(about.querySelectorAll('img[src^="http"]').length, 0);
    assert.match(window.atob(source.split(',')[1]), /^<svg[\s>]/);
    assert.match(logo.getAttribute('style'), /height:1\.5rem/);
    const logoLink = logo.closest('a');
    assert.equal(logoLink.getAttribute('href'), 'https://www.themoviedb.org');
    assert.equal(logoLink.getAttribute('target'), '_blank');
    assert.equal(logoLink.getAttribute('rel'), 'noopener noreferrer');

    const paragraphs = [...about.querySelectorAll('p')];
    assert.ok(paragraphs.some(p => p.textContent === german), 'the German notice is exact');
    const required = paragraphs.find(p => p.textContent === english);
    assert.ok(required, 'the mandatory English notice is exact');
    assert.equal(required.getAttribute('lang'), 'en');
    assert.match(about.textContent, /Smart X-Ray ist nicht von TMDB unterstützt oder zertifiziert/);

    const links = [...about.querySelectorAll('a')];
    assert.equal(links.length, 3);
    assert.deepEqual(links.map(link => link.getAttribute('href')).sort(), [
        'https://www.themoviedb.org',
        'https://www.themoviedb.org/about/logos-attribution',
        'https://www.themoviedb.org/api-terms-of-use'
    ]);
    for (const link of links) {
        assert.equal(link.getAttribute('target'), '_blank');
        assert.deepEqual(link.getAttribute('rel').split(/\s+/).sort(), ['noopener', 'noreferrer']);
        assert.match(link.getAttribute('href'), /^https:\/\/www\.themoviedb\.org(?:\/|$)/);
    }
    assert.equal(about.querySelectorAll('[onerror],[onclick],[onload]').length, 0);
    assert.equal(about.querySelectorAll('script,iframe').length, 0);
    assert.doesNotMatch(about.textContent, /api[_-]?key|token|secret/i, 'no credentials are shown in the attribution');
});

// ---------------------------------------------------------------------------------------------
// "In dieser Szene": native OSD trigger, player sheet, horizontal actor cards and host adapter.
// ---------------------------------------------------------------------------------------------
function scenePayload(overrides = {}) {
    return { itemId: item, inScene: true, startMs: 0, endMs: 5000, language: 'de', tmdb: false, ...overrides };
}

function openScene(document) {
    const trigger = document.querySelector('.sxr-scene-toggle');
    trigger.click();
    return trigger;
}

function sceneCards(document) {
    return [...document.querySelectorAll('#sxr-tabpanel-scene .sxr-card')];
}

function voice(name, language, source, original) {
    return { name, language, source, original };
}

test('The scene trigger opens a player sheet with an ARIA tablist and leaves player controls and the X-Ray panel intact', async t => {
    const { document, calls, api } = player(t);
    const trigger = document.querySelector('.sxr-scene-toggle');
    const sheet = document.getElementById('sxr-sheet');
    assert.ok(trigger, 'the native OSD trigger exists');
    assert.equal(trigger.getAttribute('aria-label'), 'In dieser Szene');
    assert.equal(trigger.getAttribute('aria-haspopup'), 'dialog');
    assert.equal(trigger.getAttribute('aria-controls'), 'sxr-sheet');
    assert.equal(trigger.getAttribute('aria-expanded'), 'false');
    assert.equal(trigger.parentElement, document.querySelector('.btnVideoOsdSettings').parentElement, 'the trigger sits in the OSD toolbar next to the settings gear');
    assert.equal(document.querySelector('#sxr-panel').hidden, true, 'the hover/pin panel starts closed');
    assert.equal(document.querySelectorAll('.sxr-toggle').length, 1);
    assert.equal(sheet.hidden, true);
    assert.deepEqual(calls, [], 'neither view requests data while it is closed');
    api.result = scenePayload({ entries: [{ name: 'Anna', role: 'Ada' }] });
    trigger.click();
    await flush();
    assert.equal(sheet.hidden, false);
    assert.equal(trigger.getAttribute('aria-expanded'), 'true');
    assert.equal(sheet.parentElement, document.getElementById('videoOsdPage'), 'the sheet is an overlay inside the existing player page');
    assert.equal(sheet.getAttribute('role'), 'dialog');
    assert.equal(sheet.getAttribute('aria-modal'), 'false');
    assert.equal(sheet.getAttribute('aria-labelledby'), 'sxr-sheet-title');
    const tablist = sheet.querySelector('[role="tablist"]');
    assert.ok(tablist);
    assert.equal(tablist.getAttribute('aria-orientation'), 'horizontal');
    const tabs = [...tablist.querySelectorAll('[role="tab"]')];
    assert.deepEqual(tabs.map(tab => tab.textContent), ['In dieser Szene', 'X-Ray']);
    const [sceneTab, xrayTab] = tabs;
    assert.equal(sceneTab.id, 'sxr-tab-scene');
    assert.equal(sceneTab.getAttribute('aria-selected'), 'true');
    assert.equal(sceneTab.tabIndex, 0);
    assert.equal(sceneTab.getAttribute('aria-controls'), 'sxr-tabpanel-scene');
    const cardsPanel = document.getElementById(sceneTab.getAttribute('aria-controls'));
    assert.equal(cardsPanel.getAttribute('role'), 'tabpanel');
    assert.equal(cardsPanel.getAttribute('aria-labelledby'), sceneTab.id);
    assert.equal(cardsPanel.hidden, false);
    assert.equal(xrayTab.id, 'sxr-tab-xray');
    assert.equal(xrayTab.getAttribute('aria-selected'), 'false');
    assert.equal(xrayTab.tabIndex, -1);
    assert.equal(xrayTab.getAttribute('aria-controls'), 'sxr-tabpanel-xray');
    const listPanel = document.getElementById(xrayTab.getAttribute('aria-controls'));
    assert.equal(listPanel.getAttribute('role'), 'tabpanel');
    assert.equal(listPanel.hidden, true);
    assert.equal(document.activeElement, sceneTab, 'opening the sheet focuses its active tab');
    assert.equal(calls[0], '/media/SmartXRay/Items/' + item + '?positionMs=0');
    assert.match(cardsPanel.textContent, /Anna/);
    assert.equal(document.querySelectorAll('.btnVideoOsdSettings').length, 1, 'existing OSD controls are not replaced');
    assert.equal(document.querySelectorAll('.btnUserRating').length, 1);
    assert.equal(document.querySelector('#sxr-panel').hidden, true, 'the sheet does not open the classic panel');
});

test('Scene cards show actor, role, original voice and the dub matching the active audio track with language badges', async t => {
    const { window, document, video, calls, api } = player(t);
    Object.defineProperty(video, 'audioTracks', { value: [{ enabled: true, language: 'de-DE' }], configurable: true });
    const originals = [voice('Ena Hoshi', 'ja', 'Originalabspann', true), voice('Ava Synthetic', 'en', 'Originalcast EN', true)];
    api.result = scenePayload({
        entries: [
            { name: 'Ena Hoshi', role: 'Mira', characterName: 'Mira', actorId: 'actor-1', characterId: 'char-1',
                assignmentCertainty: 'confirmed', originalVoices: originals,
                dubVoices: [voice('Lea Winter', 'de', 'DE-Abspann', false), voice('Nora Beispiel', 'de', 'DE-Abspann 2', false),
                    voice('Eve Winter', 'en', 'EN-Abspann', false)] },
            { name: 'Kai Sato', role: 'Pilot', actorId: 'actor-2', characterId: 'char-2', originalVoices: originals,
                dubVoices: [voice('Eve Winter', 'en', 'EN-Abspann', false)] }
        ]
    });
    openScene(document);
    await flush();
    assert.equal(calls[0], '/media/SmartXRay/Items/' + item + '?positionMs=0&language=de-DE');
    let cards = sceneCards(document);
    assert.equal(cards.length, 2);
    const first = cards[0];
    assert.equal(first.querySelector('.sxr-card-name').textContent, 'Ena Hoshi');
    assert.equal(first.querySelector('.sxr-card-role').textContent, 'Mira');
    assert.equal(first.querySelectorAll('.sxr-card-voice').length, 4, 'two original speakers and two dubs for the active track');
    const originalsShown = [...first.querySelectorAll('.sxr-card-original')];
    assert.deepEqual(originalsShown.map(line => line.querySelector('.sxr-voice-name').textContent), ['Ena Hoshi', 'Ava Synthetic'],
        'all documented original voices are shown regardless of the active track');
    for (const line of originalsShown) assert.match(line.querySelector('.sxr-voice-label').textContent, /Originalstimme/);
    assert.equal(originalsShown[0].querySelector('.sxr-badge-lang').textContent, 'JA', 'the original voice language is badged');
    assert.equal(originalsShown[1].querySelector('.sxr-badge-lang').textContent, 'EN');
    const dubsShown = [...first.querySelectorAll('.sxr-card-dub')];
    assert.deepEqual(dubsShown.map(line => line.querySelector('.sxr-voice-name').textContent), ['Lea Winter', 'Nora Beispiel'],
        'all dub speakers of the active language are shown');
    for (const line of dubsShown) {
        assert.match(line.querySelector('.sxr-voice-label').textContent, /Synchronstimme/);
        assert.equal(line.querySelector('.sxr-badge-lang').textContent, 'DE', 'the active audio track is badged');
    }
    assert.doesNotMatch(first.querySelector('.sxr-card-summary').textContent, /Eve Winter/, 'a dub for another language is not presented as the active dub');
    assert.equal(cards[1].querySelector('.sxr-card-dub'), null, 'no dub is shown when the active track has no matching voice');
    assert.equal(cards[1].querySelectorAll('.sxr-card-original').length, 2, 'original voices do not depend on the active track');
    assert.match(cards[1].querySelector('.sxr-card-original').textContent, /Ena Hoshi/);
    // Switching the audio track reloads the card voices for the new language.
    Object.defineProperty(video, 'audioTracks', { value: [{ enabled: true, language: 'it' }], configurable: true });
    api.result = scenePayload({
        language: 'it',
        entries: [{ name: 'Ena Hoshi', role: 'Mira', originalVoices: originals,
            dubVoices: [voice('Lia Neve', 'it', 'IT-Abspann', false)] }]
    });
    video.dispatchEvent(new window.Event('loadedmetadata'));
    await flush();
    assert.match(calls.at(-1), /[?&]language=it$/);
    cards = sceneCards(document);
    assert.equal(cards.length, 1);
    const itDub = cards[0].querySelector('.sxr-card-dub');
    assert.ok(itDub);
    assert.equal(itDub.querySelector('.sxr-badge-lang').textContent, 'IT');
    assert.match(itDub.textContent, /Lia Neve/);
    assert.doesNotMatch(document.getElementById('sxr-tabpanel-scene').textContent, /Lea Winter/);
    assert.equal(document.querySelectorAll('#sxr-tabpanel-scene .sxr-card-original').length, 2, 'original voices stay visible on the new track');
    assert.match(document.querySelector('#sxr-tabpanel-scene .sxr-card-original').textContent, /Ena Hoshi/);
});

test('Scene cards keep every assignment separate, mark twins, masks and estimates, and use the portrait routes', async t => {
    const { window, document, calls, api } = player(t);
    window.URL.createObjectURL = () => 'blob:scene';
    api.result = scenePayload({
        estimated: true,
        entries: [
            { name: 'Anna', role: 'Ada', characterName: 'Ada Lovelace', characterAliases: ['Lady Ada', 'Countess'],
                actorId: 'actor-a', characterId: 'char-ada-1', key: 'ada1', characterImageId: 'local',
                assignmentCertainty: 'confirmed', twinGroup: null },
            { name: 'Anna', role: 'Ada Zwei', characterName: 'Ada Zwei', actorId: 'actor-a', characterId: 'char-ada-2',
                key: 'ada2', assignmentCertainty: 'estimated', masked: true, twinGroup: 'twins-1', imageId: item },
            { name: 'Bea', role: 'Ada', characterName: 'Ada Lovelace', actorId: 'actor-b', characterId: 'char-ada-1',
                key: 'ada3', assignmentCertainty: 'confirmed', twinGroup: 'twins-1' }
        ]
    });
    openScene(document);
    await flush();
    await flush();
    const cards = sceneCards(document);
    assert.equal(cards.length, 3, 'same actor, same role and twins are never merged');
    assert.deepEqual(cards.map(card => card.dataset.actorId), ['actor-a', 'actor-a', 'actor-b']);
    assert.deepEqual(cards.map(card => card.dataset.characterId), ['char-ada-1', 'char-ada-2', 'char-ada-1']);
    assert.deepEqual(cards.map(card => card.dataset.twinGroup), [undefined, 'twins-1', 'twins-1']);
    const first = cards[0];
    assert.equal(first.querySelector('.sxr-card-name').textContent, 'Anna');
    assert.equal(first.querySelector('.sxr-card-role').textContent, 'Ada');
    assert.match(first.querySelector('.sxr-card-character').textContent, /Ada Lovelace/);
    assert.match(cards[1].querySelector('.sxr-card-role').textContent, /Ada Zwei/);
    assert.equal(cards[2].querySelector('.sxr-card-name').textContent, 'Bea');
    // local character image through the authenticated route
    const characterCall = calls.find(call => call && call.url === '/media/SmartXRay/Items/' + item + '/Characters/ada1/Image');
    assert.ok(characterCall, 'characterImageId=local loads the authenticated character route');
    assert.equal(characterCall.type, 'GET');
    assert.equal(first.querySelector('.sxr-card-face img').src, 'blob:scene');
    // Jellyfin person image through getImageUrl
    assert.equal(cards[1].querySelector('.sxr-card-face img').src, 'https://jellyfin.invalid/media/Items/' + item + '/Images/Primary');
    // no picture: initials remain, the face is decorative
    assert.equal(cards[2].querySelector('.sxr-card-face img'), null);
    assert.equal(cards[2].querySelector('.sxr-card-face').textContent, 'B');
    for (const card of cards) assert.equal(card.querySelector('.sxr-card-face').getAttribute('aria-hidden'), 'true');
    // masked / estimated / twin markers are visible on the affected cards only
    assert.equal(cards[0].querySelector('.sxr-badge-mask'), null);
    assert.equal(cards[1].querySelector('.sxr-badge-mask').textContent, 'Maskiert');
    assert.equal(cards[0].querySelector('.sxr-badge-estimate'), null);
    assert.equal(cards[1].querySelector('.sxr-badge-estimate').textContent, 'Zuordnung geschätzt');
    assert.equal(cards[2].querySelector('.sxr-badge-estimate'), null);
    assert.equal(cards[0].querySelector('.sxr-badge-twin'), null);
    assert.equal(cards[1].querySelector('.sxr-badge-twin').textContent, 'Zwilling');
    assert.equal(cards[2].querySelector('.sxr-badge-twin').textContent, 'Zwilling');
});

test('Cards toggle a detail with sources and alternate names by click and Enter/Space, without injecting markup', async t => {
    const { window, document, api } = player(t);
    api.result = scenePayload({
        entries: [{
            name: 'Anna <b>Bold</b>', role: 'Ada', characterName: 'Ada Lovelace',
            characterAliases: ['Lady <i>Ada</i>', 'Countess'], actorId: 'actor-a', characterId: 'char-ada',
            originalVoices: [voice('Ena', 'ja', 'Originalabspann', true)],
            dubVoices: [voice('Lea', 'de', 'DE-Abspann', false), voice('Eve', 'en', 'EN-Abspann', false)],
            source: 'Archiv', confidence: 0.96, assignmentCertainty: 'confirmed'
        }]
    });
    openScene(document);
    await flush();
    const card = document.querySelector('#sxr-tabpanel-scene .sxr-card');
    const detail = card.querySelector('.sxr-card-detail');
    assert.equal(card.getAttribute('role'), 'button');
    assert.equal(card.tabIndex, 0, 'every card is keyboard focusable');
    assert.equal(card.getAttribute('aria-expanded'), 'false');
    assert.equal(detail.hidden, true);
    assert.equal(card.getAttribute('aria-controls'), detail.id);
    assert.equal(card.querySelector('.sxr-card-name').textContent, 'Anna <b>Bold</b>', 'markup in the actor name stays literal text');
    assert.equal(card.querySelector('.sxr-card-summary b'), null);
    // mouse click / tap toggles the detail; no information is hover-only
    card.click();
    assert.equal(detail.hidden, false);
    assert.equal(card.getAttribute('aria-expanded'), 'true');
    assert.match(detail.textContent, /Alternativnamen: Lady <i>Ada<\/i>, Countess/);
    assert.equal(detail.querySelector('i'), null, 'aliases are rendered as text, not markup');
    assert.doesNotMatch(card.querySelector('.sxr-card-summary').textContent, /Alternativnamen/, 'alternate names live in the toggled detail');
    assert.match(detail.textContent, /Originalstimme: Ena \(JA\) – Originalabspann/);
    assert.match(detail.textContent, /Synchronstimme: Lea \(DE\) – DE-Abspann/);
    assert.match(detail.textContent, /Synchronstimme: Eve \(EN\) – EN-Abspann/, 'other dub languages remain available in the detail');
    assert.match(detail.textContent, /Quelle: Archiv · 96 %/);
    card.click();
    assert.equal(detail.hidden, true);
    // Enter and Space operate the same toggle
    card.dispatchEvent(new window.KeyboardEvent('keydown', { key: ' ', bubbles: true, cancelable: true }));
    assert.equal(detail.hidden, false);
    assert.equal(card.getAttribute('aria-expanded'), 'true');
    card.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }));
    assert.equal(detail.hidden, true);
    assert.equal(card.getAttribute('aria-expanded'), 'false');
    // a touch tap operates the card, not the hover panel
    document.body.dispatchEvent(new window.Event('touchstart', { bubbles: true }));
    card.click();
    assert.equal(detail.hidden, false);
    assert.equal(document.getElementById('sxr-panel').hidden, true, 'tapping a card never opens the hover panel');
});

test('The scene tablist supports ArrowLeft, ArrowRight, Home and End with roving tabindex and switches the X-Ray tabpanel', async t => {
    const { window, document, calls, api } = player(t);
    api.result = scenePayload({ entries: [{ name: 'Anna', role: 'Ada' }] });
    openScene(document);
    await flush();
    const sceneTab = document.getElementById('sxr-tab-scene');
    const xrayTab = document.getElementById('sxr-tab-xray');
    const cardsPanel = document.getElementById('sxr-tabpanel-scene');
    const listPanel = document.getElementById('sxr-tabpanel-xray');
    assert.equal(document.activeElement, sceneTab);
    const press = (target, key) => target.dispatchEvent(new window.KeyboardEvent('keydown', { key, bubbles: true, cancelable: true }));
    press(sceneTab, 'ArrowRight');
    assert.equal(document.activeElement, xrayTab);
    assert.equal(xrayTab.getAttribute('aria-selected'), 'true');
    assert.equal(xrayTab.tabIndex, 0);
    assert.equal(sceneTab.getAttribute('aria-selected'), 'false');
    assert.equal(sceneTab.tabIndex, -1);
    assert.equal(listPanel.hidden, false);
    assert.equal(cardsPanel.hidden, true);
    assert.match(listPanel.textContent, /Anna/);
    assert.equal(listPanel.querySelectorAll('li').length, 1, 'the X-Ray tab is the classic list view');
    press(xrayTab, 'ArrowRight');
    assert.equal(document.activeElement, sceneTab, 'ArrowRight wraps to the first tab');
    assert.equal(sceneTab.getAttribute('aria-selected'), 'true');
    assert.equal(cardsPanel.hidden, false);
    assert.equal(listPanel.hidden, true);
    press(sceneTab, 'End');
    assert.equal(document.activeElement, xrayTab);
    assert.equal(xrayTab.getAttribute('aria-selected'), 'true');
    press(xrayTab, 'Home');
    assert.equal(document.activeElement, sceneTab);
    assert.equal(sceneTab.getAttribute('aria-selected'), 'true');
    press(sceneTab, 'ArrowLeft');
    assert.equal(document.activeElement, xrayTab, 'ArrowLeft wraps to the last tab');
    assert.equal(xrayTab.getAttribute('aria-selected'), 'true');
    assert.equal(calls.length, 1, 'switching tabs does not request the cast again');
    // The selected tab stays reachable with a single tab stop.
    assert.equal([sceneTab, xrayTab].filter(tab => tab.tabIndex === 0).length, 1);
});

test('The scene view reloads on a time jump and discards a late response for an outdated position', async t => {
    const { window, document, video, calls, api } = player(t);
    api.result = scenePayload({ entries: [{ name: 'Erste', role: 'A' }] });
    openScene(document);
    await flush();
    const cardsPanel = document.getElementById('sxr-tabpanel-scene');
    assert.match(cardsPanel.textContent, /Erste/);
    api.result = scenePayload({ startMs: 5000, endMs: 9000, entries: [{ name: 'Zweite', role: 'B' }] });
    video.currentTime = 6;
    video.dispatchEvent(new window.Event('seeked'));
    await flush();
    assert.equal(calls.at(-1), '/media/SmartXRay/Items/' + item + '?positionMs=6000');
    assert.match(cardsPanel.textContent, /Zweite/);
    assert.doesNotMatch(cardsPanel.textContent, /Erste/);
    // Hold the response for the jump to 10 s, jump again to 18 s, then release the stale payload.
    const passthrough = api.getJSON;
    let release;
    let pending = true;
    api.getJSON = url => {
        calls.push(url);
        if (pending) {
            pending = false;
            return new Promise(done => { release = done; });
        }
        return passthrough(url);
    };
    api.result = scenePayload({ startMs: 16000, endMs: 20000, entries: [{ name: 'Neu', role: 'D' }] });
    video.currentTime = 10;
    video.dispatchEvent(new window.Event('seeked'));
    await flush();
    assert.equal(calls.at(-1), '/media/SmartXRay/Items/' + item + '?positionMs=10000');
    video.currentTime = 18;
    video.dispatchEvent(new window.Event('seeked'));
    release(scenePayload({ startMs: 9000, endMs: 16000, entries: [{ name: 'Veraltet', role: 'C' }] }));
    await flush();
    assert.doesNotMatch(cardsPanel.textContent, /Veraltet/, 'a response for the abandoned position is not shown');
    await sleep(300);
    await flush();
    assert.equal(calls.at(-1), '/media/SmartXRay/Items/' + item + '?positionMs=18000');
    assert.match(cardsPanel.textContent, /Neu/);
    assert.doesNotMatch(cardsPanel.textContent, /Veraltet/);
});

test('Escape closes the scene sheet, returns focus to the OSD trigger and leaves the hover/pin X-Ray panel functional', async t => {
    const { window, document, video, calls, api } = player(t);
    api.result = scenePayload({ entries: [{ name: 'Anna', role: 'Ada' }] });
    const trigger = openScene(document);
    await flush();
    const sheet = document.getElementById('sxr-sheet');
    const panel = document.getElementById('sxr-panel');
    assert.equal(sheet.hidden, false);
    assert.equal(panel.hidden, true);
    document.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }));
    assert.equal(sheet.hidden, true);
    assert.equal(trigger.getAttribute('aria-expanded'), 'false');
    assert.equal(document.activeElement, trigger, 'Escape hands focus back to the trigger');
    const afterClose = calls.length;
    await sleep(350);
    assert.equal(calls.length, afterClose, 'a closed sheet stops updating');
    // The classic hover panel still opens on pointer movement and stays independent.
    hover(window, video);
    await flush();
    assert.equal(panel.hidden, false);
    assert.equal(trigger.getAttribute('aria-expanded'), 'false', 'hovering opens only the X-Ray panel');
    assert.match(panel.textContent, /Anna/);
    // Reopening the sheet starts on "In dieser Szene"; its close button also restores focus.
    trigger.click();
    await flush();
    assert.equal(sheet.hidden, false);
    assert.equal(document.getElementById('sxr-tab-scene').getAttribute('aria-selected'), 'true');
    assert.equal(panel.hidden, false, 'opening the sheet does not destroy the already open classic panel');
    sheet.querySelector('.sxr-sheet-close').click();
    assert.equal(sheet.hidden, true);
    assert.equal(document.activeElement, trigger);
    assert.equal(trigger.getAttribute('aria-expanded'), 'false');
    assert.equal(panel.hidden, false, 'closing the sheet leaves the classic panel untouched');
    assert.match(panel.textContent, /Anna/);
});

test('An open scene sheet follows a rebuilt player and loads the new title', async t => {
    const { window, document, api, calls } = player(t);
    api.result = scenePayload({ entries: [{ name: 'Alt', role: 'A' }] });
    const trigger = openScene(document);
    await flush();
    assert.match(document.getElementById('sxr-tabpanel-scene').textContent, /Alt/);
    assert.equal(trigger.getAttribute('aria-expanded'), 'true');
    const next = rebuildPlayer(window, document, other);
    api.result = scenePayload({ itemId: other, entries: [{ name: 'Neu', role: 'B' }] });
    next.video.dispatchEvent(new window.Event('loadedmetadata'));
    await flush();
    await flush();
    const sheet = document.getElementById('sxr-sheet');
    assert.equal(sheet.hidden, false, 'the explicitly opened sheet survives the rebuild');
    assert.equal(sheet.parentElement, next.page);
    const newTrigger = document.querySelector('.sxr-scene-toggle');
    assert.equal(newTrigger.parentElement, toggleHost(next.page));
    assert.equal(newTrigger.getAttribute('aria-expanded'), 'true');
    assert.match(calls.at(-1), new RegExp('/media/SmartXRay/Items/' + other + '\\?positionMs=0$'));
    assert.match(document.getElementById('sxr-tabpanel-scene').textContent, /Neu/);
    assert.doesNotMatch(document.getElementById('sxr-tabpanel-scene').textContent, /Alt/);
});

test('A host tablist inside the player receives a real scene tab and tabpanel, and switching respects the host tabs', async t => {
    const tabsHtml = '<div role="tablist" class="host-tabs">' +
        '<button role="tab" id="host-info" aria-controls="host-info-panel" aria-selected="true" tabindex="0">Info</button>' +
        '<button role="tab" id="host-chapters" aria-controls="host-chapters-panel" aria-selected="false" tabindex="-1">Chapters</button>' +
        '<button role="tab" id="host-queue" aria-controls="host-queue-panel" aria-selected="false" tabindex="-1">Queue</button>' +
        '</div>' +
        '<div id="host-info-panel" role="tabpanel">Info-Inhalt</div>' +
        '<div id="host-chapters-panel" role="tabpanel" hidden>Kapitel-Inhalt</div>' +
        '<div id="host-queue-panel" role="tabpanel" hidden>Warteschlangen-Inhalt</div>';
    const { window, document, api, calls } = player(t, { extra: tabsHtml });
    api.result = scenePayload({ entries: [{ name: 'Anna', role: 'Ada' }] });
    const trigger = document.querySelector('.sxr-scene-toggle');
    const hostTabs = document.querySelector('.host-tabs');
    const sceneTab = document.getElementById('sxr-host-tab');
    const hostPanel = document.getElementById('sxr-host-panel');
    assert.ok(sceneTab, 'a real role=tab is added to the host tablist');
    assert.equal(trigger.hidden, true, 'no duplicate OSD trigger when the host tablist works');
    assert.equal(sceneTab.getAttribute('role'), 'tab');
    assert.equal(sceneTab.textContent, 'In dieser Szene');
    assert.equal(sceneTab.getAttribute('aria-selected'), 'false');
    assert.equal(sceneTab.tabIndex, -1);
    assert.equal(sceneTab.getAttribute('aria-controls'), 'sxr-host-panel');
    assert.equal(hostPanel.getAttribute('role'), 'tabpanel');
    assert.equal(hostPanel.getAttribute('aria-labelledby'), 'sxr-host-tab');
    assert.equal(hostPanel.hidden, true);
    assert.equal(document.getElementById('sxr-sheet').hidden, true);
    assert.deepEqual(calls, [], 'the tab is not loaded before it is selected');
    assert.equal(hostTabs.querySelectorAll('[role="tab"]').length, 4, 'existing tabs are kept');
    assert.equal(document.getElementById('host-info').getAttribute('aria-selected'), 'true', 'the host keeps its own selection');
    assert.equal(document.getElementById('host-info-panel').hidden, false);
    // A minimal host tab implementation whose handlers sit on the buttons themselves. Like an
    // existing player skin, they run before the adapter's delegated tablist listener.
    const applyHostTab = tab => {
        if (!tab || tab.id === 'sxr-host-tab') return;
        for (const other of hostTabs.querySelectorAll('[role="tab"]')) {
            const selected = other === tab;
            other.setAttribute('aria-selected', String(selected));
            other.tabIndex = selected ? 0 : -1;
            const controlled = other.getAttribute('aria-controls');
            const target = controlled ? document.getElementById(controlled) : null;
            if (target) target.hidden = !selected;
        }
    };
    for (const id of ['host-info', 'host-chapters', 'host-queue']) {
        document.getElementById(id).addEventListener('click', event => applyHostTab(event.currentTarget));
    }
    sceneTab.click();
    await flush();
    assert.equal(sceneTab.getAttribute('aria-selected'), 'true');
    assert.equal(sceneTab.tabIndex, 0);
    assert.equal(hostPanel.hidden, false);
    assert.equal(document.getElementById('host-info').getAttribute('aria-selected'), 'false');
    assert.equal(document.getElementById('host-info').tabIndex, -1);
    assert.equal(document.getElementById('host-info-panel').hidden, true);
    assert.equal(calls[0], '/media/SmartXRay/Items/' + item + '?positionMs=0');
    assert.match(hostPanel.textContent, /Anna/);
    assert.equal(hostPanel.querySelectorAll('.sxr-card').length, 1);
    // Wheel input over the host panel must not reach Jellyfin's document-level volume handler.
    let hostVolumeSteps = 0;
    const hostWheel = () => { hostVolumeSteps += 1; };
    document.addEventListener('wheel', hostWheel, { passive: true });
    const hostWheelEvent = new window.WheelEvent('wheel', { deltaY: 120, bubbles: true, cancelable: true });
    hostPanel.dispatchEvent(hostWheelEvent);
    document.removeEventListener('wheel', hostWheel);
    assert.equal(hostVolumeSteps, 0, 'wheel over the host-panel view must not reach the player volume handler');
    assert.equal(hostWheelEvent.defaultPrevented, false, 'wheel over the host panel keeps native scrolling');
    // Clicking a host tab deactivates the scene tab and lets the host again own its panels.
    document.getElementById('host-chapters').click();
    assert.equal(sceneTab.getAttribute('aria-selected'), 'false');
    assert.equal(sceneTab.tabIndex, -1);
    assert.equal(hostPanel.hidden, true);
    assert.equal(document.getElementById('host-info').getAttribute('aria-selected'), 'false');
    assert.equal(document.getElementById('host-chapters').getAttribute('aria-selected'), 'true');
    assert.equal(document.getElementById('host-info-panel').hidden, true);
    assert.equal(document.getElementById('host-chapters').hidden, false);
    assert.equal(document.getElementById('host-chapters-panel').hidden, false);
    // Keyboard navigation moves through the host tabs and back into the scene tab.
    sceneTab.click();
    await flush();
    sceneTab.focus();
    sceneTab.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'ArrowLeft', bubbles: true, cancelable: true }));
    assert.equal(document.activeElement, document.getElementById('host-queue'), 'ArrowLeft reaches the previous host tab');
    assert.equal(hostPanel.hidden, true);
    assert.equal(document.getElementById('host-queue').getAttribute('aria-selected'), 'true');
    const before = calls.length;
    document.getElementById('host-queue').dispatchEvent(new window.KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true, cancelable: true }));
    await flush();
    assert.equal(document.activeElement, sceneTab, 'ArrowRight from the last host tab wraps to the scene tab');
    assert.equal(sceneTab.getAttribute('aria-selected'), 'true');
    assert.equal(hostPanel.hidden, false);
    assert.equal(calls.length, before + 1);
    assert.match(hostPanel.textContent, /Anna/);
});

test('Scene cards form a horizontal scroll-snap row with wheel/keyboard scrolling, 44px targets, reduced-motion support and Jellyfin variable fallbacks', async t => {
    const { window, document, api } = player(t);
    api.result = scenePayload({ entries: [{ name: 'Anna', role: 'Ada' }, { name: 'Bea', role: 'Berta' }] });
    openScene(document);
    await flush();
    const css = document.getElementById('sxr-player-style').textContent;
    const row = document.querySelector('#sxr-tabpanel-scene .sxr-cards');
    assert.ok(row);
    assert.equal(row.getAttribute('role'), 'list');
    assert.equal(row.parentElement.getAttribute('role'), 'tabpanel');
    assert.equal(row.querySelectorAll(':scope > .sxr-card-item').length, 2);
    assert.equal(row.querySelectorAll('.sxr-card-item > .sxr-card[role="button"][tabindex="0"]').length, 2, 'cards stay separate, focusable list items');
    assert.match(css, /\.sxr-cards\{[^}]*display:flex/);
    assert.match(css, /\.sxr-cards\{[^}]*flex-direction:row/);
    assert.match(css, /\.sxr-cards\{[^}]*overflow-x:auto/);
    assert.match(css, /\.sxr-cards\{[^}]*scroll-snap-type:x mandatory/);
    assert.match(css, /\.sxr-cards\{[^}]*scroll-behavior:smooth/);
    assert.match(css, /\.sxr-cards\{[^}]*touch-action:pan-x/);
    assert.match(css, /\.sxr-card-item\{[^}]*scroll-snap-align:start/);
    assert.match(css, /\.sxr-card-item\{[^}]*flex:0 0 auto/);
    assert.match(css, /\.sxr-card-media\{[^}]*aspect-ratio:2\/3/, 'portraits are vertical');
    assert.match(css, /#sxr-sheet\{[^}]*left:max\(\.75rem,env\(safe-area-inset-left\)\)[^}]*transform:none/, 'the scene sheet docks to the lower left instead of centring');
    assert.match(css, /#sxr-sheet\{[^}]*bottom:max\(8rem,env\(safe-area-inset-bottom\)\)/, 'the scene sheet floats clearly above the player controls');
    assert.match(css, /#sxr-sheet\{[^}]*max-height:min\(40vh,calc\(100dvh - 9\.25rem\)\)/, 'the raised sheet leaves a top margin on short viewports');
    assert.match(css, /#sxr-sheet\{[^}]*width:min\(30rem,calc\(100vw - 1\.5rem\)\)/, 'the scene sheet is narrower than the 0.5.1.0 layout');
    assert.match(css, /#sxr-sheet\{[^}]*font-size:\.82rem/, 'the scene sheet uses compact base typography');
    assert.match(css, /#sxr-sheet\{[^}]*background:linear-gradient\(140deg,rgba\(10,16,24,\.60\),rgba\(4,7,11,\.38\)\)/, 'the sheet uses a translucent glass background instead of an opaque gradient');
    assert.match(css, /#sxr-sheet\{[^}]*backdrop-filter:blur\(16px\) saturate\(1\.25\)/, 'the transparent sheet blurs the video behind it');
    assert.match(css, /\.sxr-card\{[^}]*background:transparent/, 'cards add no opaque box over the video');
    assert.match(css, /\.sxr-card-media\{[^}]*border-radius:\.6rem/, 'portraits keep rounded corners without a surrounding card box');
    assert.match(css, /\.sxr-card-item\{[^}]*width:clamp\(4\.9rem,7\.4vw,5\.9rem\)/, 'cards are smaller than the 0.5.1.0 layout');
    assert.match(css, /#sxr-panel\{[^}]*background:linear-gradient\(140deg,rgba\(10,16,24,\.62\),rgba\(4,7,11,\.42\)\)/, 'the hover panel adopts the same glass look');
    assert.match(css, /#sxr-panel\{[^}]*width:min\(19rem,calc\(100vw - 2rem\)\)/, 'the hover panel is trimmed as well');
    assert.match(css, /#sxr-panel \.sxr-tmdb-logo,#sxr-sheet \.sxr-tmdb-logo,\.sxr-host-panel \.sxr-tmdb-logo\{[^}]*position:static[^}]*width:auto[^}]*height:1\.05em/, 'the global panel image rule cannot stretch the small TMDB logo over the panel');
    assert.match(css, /@media\(prefers-reduced-motion:reduce\)\{[^}]*\.sxr-cards\{[^}]*scroll-behavior:auto/);
    assert.match(css, /\.sxr-scene-toggle\[hidden\]\{display:none\}/);
    // touch targets and focus visibility
    for (const selector of ['#sxr-sheet .sxr-tab{', '#sxr-sheet .sxr-sheet-close{', '.sxr-host-tab{']) {
        const start = css.indexOf(selector);
        assert.ok(start >= 0, selector + ' rule exists');
        const rule = css.slice(start, css.indexOf('}', start));
        assert.match(rule, /min-height:44px/, selector + ' is at least 44px tall');
    }
    assert.match(css, /:focus-visible[^}]*outline:2px solid/);
    // Jellyfin theme variables are used with literal fallbacks
    assert.match(css, /var\(--theme-primary-color,#00a4dc\)/);
    assert.match(css, /var\(--theme-accent-color,#74e4ff\)/);
    assert.match(css, /var\(--jf-palette-primary-main,var\(--theme-primary-color,#00a4dc\)\)/, 'Jellyfin Web 12.4 primary token is used with legacy fallbacks');
    assert.match(css, /var\(--jf-palette-secondary-main,var\(--theme-accent-color,#74e4ff\)\)/, 'Jellyfin Web 12.4 accent/focus token is used with legacy fallbacks');
    // vertical mouse wheel scrolls the horizontal row when it overflows
    Object.defineProperty(row, 'scrollWidth', { value: 900, configurable: true });
    Object.defineProperty(row, 'clientWidth', { value: 300, configurable: true });
    let left = 0;
    Object.defineProperty(row, 'scrollLeft', { get: () => left, set: value => { left = value; }, configurable: true });
    const wheel = new window.WheelEvent('wheel', { deltaY: 120, deltaX: 0, bubbles: true, cancelable: true });
    row.dispatchEvent(wheel);
    assert.equal(wheel.defaultPrevented, true);
    assert.equal(left, 120);
    // Arrow keys scroll the row by roughly one card; reduced motion removes smooth scrolling
    const moves = [];
    row.scrollBy = options => { moves.push(options); };
    const card = row.querySelector('.sxr-card');
    const right = new window.KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true, cancelable: true });
    card.dispatchEvent(right);
    assert.equal(right.defaultPrevented, true);
    assert.equal(moves.length, 1);
    assert.ok(moves[0].left > 0);
    assert.equal(moves[0].behavior, 'smooth');
    window.matchMedia = () => ({ matches: true });
    card.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'ArrowLeft', bubbles: true, cancelable: true }));
    assert.equal(moves.length, 2);
    assert.ok(moves[1].left < 0);
    assert.equal(moves[1].behavior, 'auto', 'prefers-reduced-motion disables smooth scrolling in the keyboard path too');
});

test('Wheel gestures over the X-Ray lists scroll them without reaching the player volume handler', async t => {
    const { window, document, panel, button, api } = player(t);
    const entries = Array.from({ length: 12 }, (_, i) => ({ name: 'Person ' + i, role: 'Rolle ' + i }));
    api.result = scenePayload({ entries });
    // Jellyfin Web registers a document-level wheel listener that changes the player volume.
    let playerVolumeSteps = 0;
    document.addEventListener('wheel', () => { playerVolumeSteps += 1; }, { passive: true });
    const wheelOn = target => {
        const event = new window.WheelEvent('wheel', { deltaY: 120, deltaX: 0, bubbles: true, cancelable: true });
        target.dispatchEvent(event);
        return event;
    };
    button.click();
    await flush();
    const panelList = panel.querySelector('.sxr-list');
    assert.ok(panelList, 'the pinned X-Ray panel contains its list');
    assert.equal(panelList.querySelectorAll('li').length, 12);
    let event = wheelOn(panelList.querySelector('li'));
    assert.equal(event.defaultPrevented, false, 'wheel over the X-Ray list keeps native list scrolling');
    assert.equal(playerVolumeSteps, 0, 'wheel over the pinned X-Ray list must not reach the player volume handler');
    // The X-Ray list in the player sheet is contained as well, as is the rest of the sheet surface.
    openScene(document);
    await flush();
    document.getElementById('sxr-tab-xray').click();
    await flush();
    const sheetList = document.querySelector('#sxr-tabpanel-xray .sxr-list');
    assert.ok(sheetList, 'the sheet X-Ray tab contains its list');
    assert.equal(sheetList.querySelectorAll('li').length, 12);
    event = wheelOn(sheetList);
    assert.equal(event.defaultPrevented, false, 'wheel over the sheet X-Ray list keeps native list scrolling');
    assert.equal(playerVolumeSteps, 0, 'wheel over the sheet X-Ray list must not reach the player volume handler');
    wheelOn(document.querySelector('#sxr-sheet .sxr-sheet-head'));
    assert.equal(playerVolumeSteps, 0, 'wheel over the sheet surface must not reach the player volume handler');
    document.getElementById('sxr-tab-scene').click();
    await flush();
    wheelOn(document.querySelector('#sxr-tabpanel-scene .sxr-card'));
    assert.equal(playerVolumeSteps, 0, 'wheel over the scene card row must not reach the player volume handler');
});

test('Cards fall back to the legacy single-voice fields and never guess a dub without a reported language', async t => {
    const { window, document, video, calls, api } = player(t);
    Object.defineProperty(video, 'audioTracks', { value: [{ enabled: true, language: 'de' }], configurable: true });
    const legacy = { name: 'Alte Person', role: 'Alte Rolle', originalVoice: 'Orig Sprecher', dubVoice: 'Synch Sprecher',
        originalSource: 'OV-Quelle', dubSource: 'DE-Quelle' };
    api.result = scenePayload({ entries: [legacy] });
    openScene(document);
    await flush();
    assert.match(calls[0], /language=de$/);
    let card = document.querySelector('#sxr-tabpanel-scene .sxr-card');
    assert.equal(card.querySelectorAll('.sxr-card-original').length, 1);
    assert.match(card.querySelector('.sxr-card-original').textContent, /Orig Sprecher/);
    assert.equal(card.querySelector('.sxr-card-original .sxr-badge-lang'), null, 'a legacy original voice has no documented language to badge');
    const dub = card.querySelector('.sxr-card-dub');
    assert.ok(dub);
    assert.match(dub.textContent, /Synch Sprecher/);
    assert.equal(dub.querySelector('.sxr-badge-lang').textContent, 'DE');
    // The legacy source fields remain available in the toggled detail.
    card.click();
    const detail = card.querySelector('.sxr-card-detail');
    assert.match(detail.textContent, /Originalstimme: Orig Sprecher – OV-Quelle/);
    assert.match(detail.textContent, /Synchronstimme: Synch Sprecher \(DE\) – DE-Quelle/);
    // Without a reported audio language the legacy dubVoice must not be presented as the active dub.
    delete video.audioTracks;
    api.result = scenePayload({ language: '', entries: [legacy] });
    video.dispatchEvent(new window.Event('loadedmetadata'));
    await flush();
    assert.equal(calls.at(-1), '/media/SmartXRay/Items/' + item + '?positionMs=0', 'no language is sent without a reported track');
    card = document.querySelector('#sxr-tabpanel-scene .sxr-card');
    assert.equal(card.querySelector('.sxr-card-dub'), null, 'an unreported language must not guess a dub');
    assert.match(card.querySelector('.sxr-card-original').textContent, /Orig Sprecher/);
});
