// Smart X-Ray · optional Jellyfin Web extension. No globals, cookies or stored credentials.
(() => {
    'use strict';
    if (document.getElementById('sxr-player-style')) return;

    function element(tag, className = '', text) {
        const node = document.createElement(tag);
        node.className = className;
        if (text != null) node.textContent = text;
        return node;
    }

    const style = element('style');
    style.id = 'sxr-player-style';
    style.textContent = `
    .sxr-toggle{font-weight:650;letter-spacing:-.03em;white-space:nowrap;line-height:1.75}
    .sxr-toggle .sxr-label{font-size:.77em;padding:0 .24em}
    .sxr-toggle[aria-expanded=true]{color:#74e4ff;background:#0079a54a}
    #sxr-panel{position:fixed;z-index:1100;right:max(1.25rem,env(safe-area-inset-right));top:max(4.5rem,env(safe-area-inset-top));
      width:min(21.75rem,calc(100vw - 2.5rem));color:#fff;font-size:1rem;line-height:1.35;
      border:1px solid #ffffff24;border-radius:1.05rem;background:linear-gradient(140deg,#172433f7,#0b1019ed);
      box-shadow:0 .75rem 3rem #0005;backdrop-filter:blur(16px);overflow:hidden;pointer-events:auto}
    #sxr-panel[hidden]{display:none}
    #sxr-panel header{display:flex;align-items:center;justify-content:space-between;padding:.8rem .85rem .55rem 1rem}
    #sxr-panel h2{color:#fff;font-size:1.1em;font-weight:650;line-height:1.3;margin:0}
    #sxr-panel .sxr-meta{color:#83dfff;display:block;font-size:.81em;margin-top:.17rem;font-variant-numeric:tabular-nums}
    #sxr-panel .sxr-close{border:0;cursor:pointer;background:#ffffff13;color:inherit;width:2rem;height:2rem;
      font:inherit;font-size:1.35em;border-radius:50%;line-height:1;padding:0;flex:none}
    #sxr-panel .sxr-close:hover{background:#ffffff30}
    #sxr-panel :focus-visible,.sxr-toggle:focus-visible{outline:2px solid #74e4ff;outline-offset:-2px}
    #sxr-panel .sxr-list{max-height:max(5rem,calc(100vh - 23rem));margin:0;overflow:auto;list-style:none;padding:.2rem 1rem .5rem;scrollbar-width:thin}
    #sxr-panel li{display:flex;gap:.9rem;align-items:center;border-top:1px solid #ffffff19;padding:.75rem 0}
    #sxr-panel li div{overflow-wrap:anywhere;min-width:0}
    #sxr-panel .sxr-face{position:relative;display:grid;place-items:center;flex:none;width:3.35em;height:4.15em;
      background:#263c50;color:#b1dbf5;border-radius:.65rem;overflow:hidden;font-weight:600}
    #sxr-panel img{position:absolute;width:100%;height:100%;inset:0;object-fit:cover}
    #sxr-panel .sxr-detail{display:block;color:#c5d0df;font-size:.87em;margin-top:.13em}
    #sxr-panel .sxr-estimate{display:block;color:#ffdc91;font-size:.8em;margin-top:.24em}
    #sxr-panel .sxr-voice{display:block;color:#99eaff;font-size:.87em;margin-top:.13em}
    #sxr-panel .sxr-note{padding:.75rem 1rem 1rem;color:#c5d0df;margin:0}
    #sxr-panel .sxr-note .sxr-tmdb-logo{position:static;display:inline-block;width:auto;height:1.05em;inset:auto;object-fit:contain;vertical-align:-.15em;margin-right:.35em}
    #sxr-panel .sxr-note .sxr-tmdb-link{color:inherit}
    #sxr-panel .sxr-note .sxr-tmdb-required{display:block;margin-top:.35em;font-size:.92em;color:#c5d0df}
    @media(max-height:30rem){#sxr-panel{top:.75rem;font-size:.82rem}#sxr-panel .sxr-list{max-height:max(4rem,calc(100vh - 14rem))}}
    `;
    document.head.append(style);

    const panel = element('aside');
    panel.id = 'sxr-panel';
    panel.hidden = true;
    panel.setAttribute('aria-label', 'Smart X-Ray');
    const header = element('header');
    const title = element('h2', '', 'Smart X-Ray');
    title.setAttribute('aria-live', 'polite');
    const close = element('button', 'sxr-close', '×');
    close.setAttribute('aria-label', 'X-Ray schließen');
    header.append(title, close);
    panel.append(header);
    const toggle = element('button', 'paper-icon-button-light autoSize sxr-toggle');
    toggle.type = 'button';
    toggle.title = 'Smart X-Ray';
    toggle.setAttribute('aria-controls', panel.id);
    toggle.setAttribute('aria-expanded', 'false');
    toggle.append(element('span', 'sxr-label', 'X-Ray'));

    const isId = value => /^(?:[a-f\d]{32}|[a-f\d]{8}-(?:[a-f\d]{4}-){3}[a-f\d]{12})$/i.test(value);
    // Unmodified official TMDB short logo, downloaded from
    // https://www.themoviedb.org/about/logos-attribution on 2026-12-28 and embedded for offline use.
    const TMDB_LOGO = 'data:image/svg+xml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHhtbG5zOnhsaW5rPSJodHRwOi8vd3d3LnczLm9yZy8xOTk5L3hsaW5rIiB2aWV3Qm94PSIwIDAgMjczLjQyIDM1LjUyIj48ZGVmcz48c3R5bGU+LmNscy0xe2ZpbGw6dXJsKCNsaW5lYXItZ3JhZGllbnQpO308L3N0eWxlPjxsaW5lYXJHcmFkaWVudCBpZD0ibGluZWFyLWdyYWRpZW50IiB5MT0iMTcuNzYiIHgyPSIyNzMuNDIiIHkyPSIxNy43NiIgZ3JhZGllbnRVbml0cz0idXNlclNwYWNlT25Vc2UiPjxzdG9wIG9mZnNldD0iMCIgc3RvcC1jb2xvcj0iIzkwY2VhMSIvPjxzdG9wIG9mZnNldD0iMC41NiIgc3RvcC1jb2xvcj0iIzNjYmVjOSIvPjxzdG9wIG9mZnNldD0iMSIgc3RvcC1jb2xvcj0iIzAwYjNlNSIvPjwvbGluZWFyR3JhZGllbnQ+PC9kZWZzPjx0aXRsZT5Bc3NldCAzPC90aXRsZT48ZyBpZD0iTGF5ZXJfMiIgZGF0YS1uYW1lPSJMYXllciAyIj48ZyBpZD0iTGF5ZXJfMS0yIiBkYXRhLW5hbWU9IkxheWVyIDEiPjxwYXRoIGNsYXNzPSJjbHMtMSIgZD0iTTE5MS44NSwzNS4zN2g2My45QTE3LjY3LDE3LjY3LDAsMCwwLDI3My40MiwxNy43aDBBMTcuNjcsMTcuNjcsMCwwLDAsMjU1Ljc1LDBoLTYzLjlBMTcuNjcsMTcuNjcsMCwwLDAsMTc0LjE4LDE3LjdoMEExNy42NywxNy42NywwLDAsMCwxOTEuODUsMzUuMzdaTTEwLjEsMzUuNDJoNy44VjYuOTJIMjhWMEgwdjYuOUgxMC4xWm0yOC4xLDBINDZWOC4yNWguMUw1NS4wNSwzNS40aDZMNzAuMyw4LjI1aC4xVjM1LjRoNy44VjBINjYuNDVsLTguMiwyMy4xaC0uMUw1MCwwSDM4LjJaTTg5LjE0LjEyaDExLjdhMzMuNTYsMzMuNTYsMCwwLDEsOC4wOCwxLDE4LjUyLDE4LjUyLDAsMCwxLDYuNjcsMy4wOCwxNS4wOSwxNS4wOSwwLDAsMSw0LjUzLDUuNTIsMTguNSwxOC41LDAsMCwxLDEuNjcsOC4yNSwxNi45MSwxNi45MSwwLDAsMS0xLjYyLDcuNTgsMTYuMywxNi4zLDAsMCwxLTQuMzgsNS41LDE5LjI0LDE5LjI0LDAsMCwxLTYuMzUsMy4zNywyNC41MywyNC41MywwLDAsMS03LjU1LDEuMTVIODkuMTRabTcuOCwyOC4yaDRhMjEuNjYsMjEuNjYsMCwwLDAsNS0uNTVBMTAuNTgsMTAuNTgsMCwwLDAsMTEwLDI2YTguNzMsOC43MywwLDAsMCwyLjY4LTMuMzUsMTEuOSwxMS45LDAsMCwwLDEtNS4wOCw5Ljg3LDkuODcsMCwwLDAtMS00LjUyLDkuMTcsOS4xNywwLDAsMC0yLjYzLTMuMThBMTEuNjEsMTEuNjEsMCwwLDAsMTA2LjIyLDhhMTcuMDYsMTcuMDYsMCwwLDAtNC42OC0uNjNoLTQuNlpNMTMzLjA5LjEyaDEzLjJhMzIuODcsMzIuODcsMCwwLDEsNC42My4zMywxMi42NiwxMi42NiwwLDAsMSw0LjE3LDEuMyw3Ljk0LDcuOTQsMCwwLDEsMywyLjcyLDguMzQsOC4zNCwwLDAsMSwxLjE1LDQuNjUsNy40OCw3LjQ4LDAsMCwxLTEuNjcsNSw5LjEzLDkuMTMsMCwwLDEtNC40MywyLjgyVjE3YTEwLjI4LDEwLjI4LDAsMCwxLDMuMTgsMSw4LjUxLDguNTEsMCwwLDEsMi40NSwxLjg1LDcuNzksNy43OSwwLDAsMSwxLjU3LDIuNjIsOS4xNiw5LjE2LDAsMCwxLC41NSwzLjIsOC41Miw4LjUyLDAsMCwxLTEuMiw0LjY4LDkuMzIsOS4zMiwwLDAsMS0zLjEsM0ExMy4zOCwxMy4zOCwwLDAsMSwxNTIuMzIsMzVhMjIuNSwyMi41LDAsMCwxLTQuNzMuNWgtMTQuNVptNy44LDE0LjE1aDUuNjVhNy42NSw3LjY1LDAsMCwwLDEuNzgtLjIsNC43OCw0Ljc4LDAsMCwwLDEuNTctLjY1LDMuNDMsMy40MywwLDAsMCwxLjEzLTEuMiwzLjYzLDMuNjMsMCwwLDAsLjQyLTEuOEEzLjMsMy4zLDAsMCwwLDE1MSw4LjZhMy40MiwzLjQyLDAsMCwwLTEuMjMtMS4xM0E2LjA3LDYuMDcsMCwwLDAsMTQ4LDYuOWE5LjksOS45LDAsMCwwLTEuODUtLjE4aC01LjNabTAsMTQuNjVoN2E4LjI3LDguMjcsMCwwLDAsMS44My0uMiw0LjY3LDQuNjcsMCwwLDAsMS42Ny0uNywzLjkzLDMuOTMsMCwwLDAsMS4yMy0xLjMsMy44LDMuOCwwLDAsMCwuNDctMS45NSwzLjE2LDMuMTYsMCwwLDAtLjYyLTIsNCw0LDAsMCwwLTEuNTgtMS4xOCw4LjIzLDguMjMsMCwwLDAtMi0uNTUsMTUuMTIsMTUuMTIsMCwwLDAtMi4wNS0uMTVoLTUuOVoiLz48L2c+PC9nPjwvc3ZnPg==';
    const normalize = obj => Object.fromEntries(Object.entries(obj).map(([k, v]) => [k[0].toLowerCase() + k.slice(1), v]));
    const includes = (data, pos) => data && data.startMs <= pos && pos < data.endMs;
    let active, displayed, refreshAt = 0, busy = false, timer, observer;
    // Hover state: the panel opens on pointer movement, stays open over player or panel and closes after a short delay.
    // An explicit click pins it; closing it explicitly blocks only the rest of the current hover.
    const HOVER_CLOSE_MS = 400;
    let hovering = false, hoverBlocked = false, pinned = false, hoverFor, closeTimer, lastTouch = -1e9;
    const images = new Set();

    function clear() {
        displayed = null;
        observer?.disconnect();
        observer = undefined;
        panel.replaceChildren(header);
        for (const url of images) URL.revokeObjectURL(url);
        images.clear();
    }

    function message(text) {
        clear();
        title.textContent = 'Smart X-Ray';
        panel.append(element('p', 'sxr-note', text));
    }

    function clearClose() {
        if (closeTimer === undefined) return;
        clearTimeout(closeTimer);
        closeTimer = undefined;
    }

    function resetHover() {
        clearClose();
        hovering = false;
        hoverBlocked = false;
        pinned = false;
        hoverFor = undefined;
    }

    function hide() {
        clearClose();
        pinned = false;
        panel.hidden = true;
        toggle.setAttribute('aria-expanded', 'false');
        active = undefined;
        clear();
    }

    function dismiss() {
        // Stay closed until the pointer has left player and panel; the next hover or a click opens again.
        const inside = hovering;
        hide();
        hoverBlocked = inside;
        toggle.focus({ preventScroll: true });
    }

    function reveal(focusClose) {
        clearClose();
        panel.hidden = false;
        toggle.setAttribute('aria-expanded', 'true');
        update();
        if (focusClose) close.focus({ preventScroll: true });
    }

    function adopt(ctx) {
        // A rebuilt player starts with fresh hover state. Only an explicitly pinned panel survives it.
        if (hoverFor && hoverFor.page === ctx.page && hoverFor.video === ctx.video) return;
        const keep = pinned && !panel.hidden;
        hovering = false;
        hoverBlocked = false;
        hoverFor = { page: ctx.page, video: ctx.video };
        if (keep) return;
        pinned = false;
        if (!panel.hidden) hide();
        else clearClose();
    }

    function time(ms) {
        const seconds = Math.floor(ms / 1000);
        const units = [Math.floor(seconds / 60) % 60, seconds % 60];
        if (seconds >= 3600) units.unshift(Math.floor(seconds / 3600));
        return units.map(unit => String(unit).padStart(2, '0')).join(':');
    }

    function trackLanguage(video) {
        const tracks = Array.from(video.audioTracks || []).filter(t => t.enabled);
        const tag = tracks.length === 1 ? tracks[0].language : '';
        return /^(?!und$|zxx$|mul$)[a-z]{2,3}(-[a-z]{2})?$/i.test(tag) ? tag : '';
    }

    function position(video) {
        // Jellyfin Web's progressive transcodes may start a new clock at zero.
        let ms = video.currentTime * 1000;
        if (/^https?:/i.test(video.currentSrc)) {
            const src = new URL(video.currentSrc.toLowerCase());
            const args = src.searchParams;
            if (!src.pathname.endsWith('.m3u8') && args.get('static') !== 'true' && args.get('copytimestamps') !== 'true') {
                ms += Number(args.get('starttimeticks') || 0) / 10000;
            }
        }
        return Math.floor(ms);
    }

    async function portrait(face, entry, itemId, api) {
        const id = entry.characterImageId || entry.imageId;
        const photo = element('img');
        photo.alt = '';
        photo.loading = 'lazy';
        photo.onerror = () => photo.remove();
        try {
            // Local character portraits and TMDB display portraits share this authenticated route; the server decides what it serves.
            if ((id === 'local' || id === 'tmdb') && isId(itemId) && /^[a-zA-Z0-9_-]{1,80}$/.test(entry.key)) {
                const key = encodeURIComponent(entry.key);
                const url = api.getUrl('SmartXRay/Items/' + itemId + '/Characters/' + key + '/Image');
                const response = await api.ajax({ type: 'GET', url });
                const blob = await response.blob();
                if (!face.isConnected || !/^image\/(jpeg|png|webp)$/i.test(blob.type)) return;
                photo.src = URL.createObjectURL(blob);
                images.add(photo.src);
            } else if (isId(id)) {
                photo.src = api.getImageUrl(id, { type: 'Primary', maxWidth: 140, maxHeight: 180 });
            } else return;
            face.append(photo);
        } catch { /* Missing pictures keep the initials. */ }
    }

    function show(data, api) {
        if (displayed && JSON.stringify(displayed) === JSON.stringify(data)) return;
        clear();
        displayed = data;
        title.textContent = data.inScene ? 'In dieser Szene' : 'Allgemeine Besetzung';
        const details = [];
        if (data.inScene) details.push(time(data.startMs) + ' – ' + time(data.endMs));
        else details.push('Ohne Szenenzuordnung');
        if (data.language) details.push('Ton ' + data.language.toUpperCase());
        title.append(element('span', 'sxr-meta', details.join(' · ')));
        const list = element('ul', 'sxr-list');
        panel.append(list);
        list.tabIndex = 0;
        // A series can have hundreds of cast members. Only request pictures near the viewport.
        const deferred = new WeakMap();
        if (window.IntersectionObserver) {
            observer = new IntersectionObserver((records, io) => {
                for (const { target, isIntersecting } of records) {
                    if (!isIntersecting || !target.isConnected) continue;
                    io.unobserve(target);
                    void portrait(target, deferred.get(target), data.itemId, api);
                }
            }, { root: list, rootMargin: '100px' });
        }
        if (!data.entries.length) list.append(element('li', 'sxr-detail', 'Keine Besetzungsdaten verfügbar.'));
        for (const raw of data.entries) {
            const entry = normalize(raw);
            const row = element('li');
            const initials = entry.name.split(/\s+/).slice(0, 2).map(s => s[0]).join('');
            const face = element('span', 'sxr-face', initials);
            face.setAttribute('aria-hidden', 'true');
            const text = element('div');
            text.append(element('strong', '', entry.name));
            if (entry.role && entry.role !== entry.name) text.append(element('span', 'sxr-detail', entry.role));
            if (entry.originalVoice) {
                const original = element('span', 'sxr-detail', 'Originalstimme · ' + entry.originalVoice);
                original.title = entry.originalSource || '';
                text.append(original);
            }
            if (entry.dubVoice) {
                const dub = element('span', 'sxr-voice', 'Synchronstimme · ' + entry.dubVoice);
                dub.title = entry.dubSource || '';
                text.append(dub);
            }
            if (data.inScene && entry.source) {
                if (typeof entry.source === 'string' && entry.source.startsWith('Lokaler Gesichtsabgleich')) {
                    const score = Number.isFinite(entry.confidence)
                        ? ' · Ähnlichkeit ' + entry.confidence.toLocaleString('de-DE', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
                        : '';
                    text.append(element('span', 'sxr-estimate', 'Geschätzt' + score));
                    row.title = entry.source + score;
                } else {
                    row.title = entry.source + ' · ' + Math.round(100 * entry.confidence) + ' %';
                }
            }
            row.append(face, text);
            list.append(row);
            if (observer) {
                deferred.set(face, entry);
                observer.observe(face);
            } else void portrait(face, entry, data.itemId, api);
        }
        if (data.tmdb === true) {
            const note = element('p', 'sxr-note sxr-tmdb-note');
            const link = element('a', 'sxr-tmdb-link');
            link.href = 'https://www.themoviedb.org';
            link.target = '_blank';
            link.rel = 'noopener noreferrer';
            const logo = element('img', 'sxr-tmdb-logo');
            logo.alt = 'TMDB';
            logo.src = TMDB_LOGO;
            link.append(logo);
            const required = element('span', 'sxr-tmdb-required',
                'This program uses TMDB and the TMDB APIs but is not endorsed, certified, or otherwise approved by TMDB.');
            required.lang = 'en';
            note.append(link, ' Besetzung und Bilder teilweise von TMDB. Nicht von TMDB unterstützt oder zertifiziert. ', required);
            panel.append(note);
        }
    }

    async function load(ctx, ms) {
        busy = true;
        try {
            const query = { positionMs: ms };
            if (ctx.language) query.language = ctx.language;
            const api = ctx.api;
            const response = await api.getJSON(api.getUrl('SmartXRay/Items/' + ctx.id, query));
            if (ctx !== active || !matches(ctx) || ctx.video.seeking) return;
            const data = normalize(response);
            if (!includes(data, ms)) {
                message('Keine Daten für diese Position.');
                refreshAt = performance.now() + 6000;
                return;
            }
            if (!includes(data, position(ctx.video))) return;
            show(data, api);
            refreshAt = performance.now() + 6000;
        } catch (reason) {
            if (ctx !== active) return;
            const disabled = [401, 403, 404].includes(reason?.status);
            message(disabled ? 'X-Ray ist für diesen Titel nicht verfügbar.' : 'Verbindung unterbrochen. Neuer Versuch folgt.');
            refreshAt = performance.now() + (disabled ? 30000 : 10000);
        } finally {
            busy = false;
        }
    }

    function current() {
        const page = document.querySelector('#videoOsdPage:not(.hide)');
        if (!page) return;
        const settings = page?.querySelector('.btnVideoOsdSettings');
        const video = document.querySelector('.videoPlayerContainer video');
        const id = page?.querySelector('.btnUserRating[data-id]')?.dataset.id;
        const api = window.ApiClient;
        const user = api?.getCurrentUserId?.();
        if (!settings || !video || !isId(id) || !user || video.ended) return;
        return { page, settings, video, id, user, api, src: video.currentSrc, language: trackLanguage(video) };
    }

    function matches(ctx, now = current()) {
        return now && Object.keys(ctx).every(k => ctx[k] === now[k]);
    }

    function update() {
        clearTimeout(timer);
        const ctx = current();
        if (!ctx) {
            if (!panel.hidden) hide();
            resetHover();
            panel.remove();
            toggle.remove();
            timer = setTimeout(update, 1600);
            return;
        }
        adopt(ctx);
        if (toggle.parentElement !== ctx.settings.parentElement) ctx.settings.before(toggle);
        if (panel.parentElement !== ctx.page) ctx.page.append(panel);
        timer = setTimeout(update, panel.hidden ? 1000 : 240);
        if (panel.hidden || document.hidden) return;
        if (active && (active.user !== ctx.user || active.api !== ctx.api)) return hide();
        if (!active || !matches(active, ctx)) {
            active = ctx;
            message('Besetzung wird geladen …');
            refreshAt = 0;
        }
        const ms = position(ctx.video);
        if (displayed && (!includes(displayed, ms) || ctx.video.seeking)) {
            message('Besetzung wird geladen …');
            refreshAt = 0;
        }
        if (busy || ctx.video.seeking || !Number.isSafeInteger(ms) || ms < 0 || performance.now() < refreshAt) return;
        refreshAt = performance.now() + 230;
        void load(active, ms);
    }

    function hoverEvent(event) {
        // Only a hovering mouse counts. Touch (and pen contact) stays on the click path.
        if (event.pointerType && event.pointerType !== 'mouse') return false;
        if (event.sourceCapabilities?.firesTouchEvents) return false;
        return Boolean(event.pointerType) || performance.now() - lastTouch > 1000;
    }

    function hoverTarget(target) {
        const node = target?.closest ? target : target?.parentElement;
        if (!node || typeof node.closest !== 'function') return false;
        return panel.contains(node) || toggle.contains(node) ||
            // Video container and OSD page hold the picture and controls; Jellyfin puts the title/back bar in .osdHeader.
            Boolean(node.closest('.videoPlayerContainer, #videoOsdPage, .osdHeader'));
    }

    function openHover() {
        if (!panel.hidden || hoverBlocked || pinned) return;
        if (!panel.isConnected || !toggle.isConnected || !current()) return;
        reveal(false);
    }

    function scheduleClose() {
        clearClose();
        if (pinned || panel.hidden) return;
        closeTimer = setTimeout(() => {
            closeTimer = undefined;
            if (hovering || pinned || panel.hidden) return;
            hide();
        }, HOVER_CLOSE_MS);
    }

    function leaveHover() {
        hovering = false;
        hoverBlocked = false;
        scheduleClose();
    }

    function onHoverMove(event) {
        if (!hoverEvent(event)) return;
        if (!hoverTarget(event.target)) {
            if (!hovering && panel.hidden) return;
            hovering = false;
            hoverBlocked = false;
            scheduleClose();
            return;
        }
        hovering = true;
        clearClose();
        if (panel.hidden) openHover();
    }

    function onHoverOut(event) {
        // relatedTarget is null only when the pointer leaves the document, not when it moves to the panel.
        if (!hoverEvent(event) || event.relatedTarget) return;
        leaveHover();
    }

    toggle.addEventListener('click', () => {
        clearClose();
        if (!panel.hidden) {
            // A click on a panel that only appeared on hover pins it; the next click closes it again.
            if (!pinned) {
                pinned = true;
                return;
            }
            const inside = hovering;
            hide();
            hoverBlocked = inside;
            return;
        }
        hoverBlocked = false;
        pinned = true;
        reveal(true);
    });
    close.addEventListener('click', dismiss);
    for (const name of ['pointerdown', 'click', 'dblclick']) panel.addEventListener(name, e => e.stopPropagation());
    const hoverMove = window.PointerEvent ? 'pointermove' : 'mousemove';
    const hoverOut = window.PointerEvent ? 'pointerout' : 'mouseout';
    document.addEventListener(hoverMove, onHoverMove, { passive: true });
    document.addEventListener(hoverOut, onHoverOut, { passive: true });
    document.addEventListener('pointerdown', event => {
        if (event.pointerType === 'touch') lastTouch = performance.now();
    }, { capture: true, passive: true });
    document.addEventListener('touchstart', () => { lastTouch = performance.now(); }, { capture: true, passive: true });
    window.addEventListener('blur', leaveHover);
    document.addEventListener('keydown', e => {
        if (e.key !== 'Escape' || panel.hidden) return;
        e.stopPropagation();
        e.preventDefault();
        dismiss();
    }, true);
    for (const name of ['seeking', 'seeked', 'loadedmetadata', 'ended']) {
        document.addEventListener(name, event => {
            if (event.target.matches?.('.videoPlayerContainer video')) update();
        }, true);
    }
    document.addEventListener('visibilitychange', update);
    update();
})();
