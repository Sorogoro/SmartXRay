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
    #sxr-panel{position:fixed;z-index:1100;right:max(1rem,env(safe-area-inset-right));top:max(4.25rem,env(safe-area-inset-top));
      width:min(19rem,calc(100vw - 2rem));color:#fff;font-size:.9rem;line-height:1.32;
      border:1px solid #ffffff29;border-radius:.9rem;background:linear-gradient(140deg,rgba(10,16,24,.62),rgba(4,7,11,.42));
      box-shadow:0 .5rem 2rem #0005;backdrop-filter:blur(16px) saturate(1.25);-webkit-backdrop-filter:blur(16px) saturate(1.25);overflow:hidden;pointer-events:auto}
    #sxr-panel[hidden]{display:none}
    #sxr-panel header{display:flex;align-items:center;justify-content:space-between;padding:.65rem .7rem .4rem .85rem}
    #sxr-panel h2{color:#fff;font-size:1.02em;font-weight:650;line-height:1.3;margin:0}
    #sxr-panel .sxr-meta{color:#83dfff;display:block;font-size:.77em;margin-top:.12rem;font-variant-numeric:tabular-nums}
    #sxr-panel .sxr-close{border:0;cursor:pointer;background:#ffffff13;color:inherit;width:1.9rem;height:1.9rem;
      font:inherit;font-size:1.35em;border-radius:50%;line-height:1;padding:0;flex:none}
    #sxr-panel .sxr-close:hover{background:#ffffff30}
    #sxr-panel :focus-visible,.sxr-toggle:focus-visible{outline:2px solid #74e4ff;outline-offset:-2px}
    #sxr-panel .sxr-list{max-height:max(5rem,calc(100vh - 20rem));margin:0;overflow:auto;list-style:none;padding:.15rem .8rem .4rem;scrollbar-width:thin}
    #sxr-panel li{display:flex;gap:.65rem;align-items:center;border-top:1px solid #ffffff19;padding:.55rem 0}
    #sxr-panel li div{overflow-wrap:anywhere;min-width:0}
    #sxr-panel .sxr-face{position:relative;display:grid;place-items:center;flex:none;width:2.8em;height:3.45em;
      background:#263c50;color:#b1dbf5;border-radius:.55rem;overflow:hidden;font-weight:600}
    #sxr-panel img{position:absolute;width:100%;height:100%;inset:0;object-fit:cover}
    #sxr-panel .sxr-detail{display:block;color:#c5d0df;font-size:.82em;margin-top:.1em}
    #sxr-panel .sxr-estimate{display:block;color:#ffdc91;font-size:.76em;margin-top:.18em}
    #sxr-panel .sxr-voice{display:block;color:#99eaff;font-size:.82em;margin-top:.1em}
    #sxr-panel .sxr-note{padding:.4rem .8rem .5rem;color:#c5d0df;margin:0;font-size:.78em;line-height:1.35}
    #sxr-panel .sxr-note .sxr-tmdb-link{color:inherit}
    @media(max-height:30rem){#sxr-panel{top:.75rem;font-size:.78rem}#sxr-panel .sxr-list{max-height:max(4rem,calc(100vh - 13rem))}}
    .sxr-scene-toggle{font-weight:650;letter-spacing:-.03em;white-space:nowrap;line-height:1.75;min-height:44px;min-width:44px;cursor:pointer}
    .sxr-scene-toggle .sxr-label{font-size:.77em;padding:0 .24em}
    .sxr-scene-toggle[aria-expanded=true]{color:#74e4ff;background:#0079a54a}
    .sxr-scene-toggle[hidden]{display:none}
    .sxr-scene-toggle:focus-visible{outline:2px solid #74e4ff;outline-offset:-2px}
    /* Player sheet with Swiftfin-style capsule tabs, as a native Jellyfin Web overlay. */
    #sxr-sheet{--sxr-accent:var(--jf-palette-secondary-main,var(--theme-accent-color,#74e4ff));
      --sxr-primary:var(--jf-palette-primary-main,var(--theme-primary-color,#00a4dc));
      --sxr-ink:#fff;--sxr-muted:#e2e9f1;
      position:fixed;z-index:1050;left:max(.75rem,env(safe-area-inset-left));right:auto;bottom:max(4.75rem,env(safe-area-inset-bottom));transform:none;
      width:min(30rem,calc(100vw - 1.5rem));max-height:40vh;max-height:min(40vh,calc(100dvh - 5.75rem));display:flex;flex-direction:column;
      color:var(--sxr-ink);font-size:.82rem;line-height:1.32;border:1px solid #ffffff29;border-radius:.9rem;
      background:linear-gradient(140deg,rgba(10,16,24,.60),rgba(4,7,11,.38));
      box-shadow:0 .5rem 2rem #0005;backdrop-filter:blur(16px) saturate(1.25);-webkit-backdrop-filter:blur(16px) saturate(1.25);overflow:hidden;pointer-events:auto}
    #sxr-sheet[hidden]{display:none}
    #sxr-sheet .sxr-sheet-head{display:flex;align-items:flex-start;justify-content:space-between;gap:.5rem;padding:.4rem .65rem .16rem;text-shadow:0 1px 2px #0009}
    #sxr-sheet .sxr-sheet-titles{min-width:0}
    #sxr-sheet h2{color:var(--sxr-ink);font-size:1em;font-weight:650;line-height:1.3;margin:0}
    #sxr-sheet .sxr-meta{color:var(--sxr-accent);display:block;font-size:.78em;margin-top:.1rem;font-variant-numeric:tabular-nums;overflow-wrap:anywhere}
    #sxr-sheet .sxr-sheet-close{appearance:none;border:0;cursor:pointer;background:#ffffff1c;color:inherit;min-width:44px;min-height:44px;
      width:2.4rem;height:2.4rem;font:inherit;font-size:1.35em;border-radius:50%;line-height:1;padding:0;flex:none}
    #sxr-sheet .sxr-sheet-close:hover{background:#ffffff30}
    #sxr-sheet .sxr-tablist{display:flex;align-items:center;gap:.3rem;padding:.02rem .65rem .3rem;overflow-x:auto;scrollbar-width:none}
    #sxr-sheet .sxr-tablist::-webkit-scrollbar{display:none}
    #sxr-sheet .sxr-tab{appearance:none;border:0;background:#ffffff1c;color:var(--sxr-muted);font:inherit;font-weight:650;cursor:pointer;
      min-height:44px;padding:.25rem .7rem;border-radius:999px;white-space:nowrap;font-size:.86em;text-shadow:0 1px 2px #0008}
    #sxr-sheet .sxr-tab:hover{color:var(--sxr-ink);background:#ffffff2e}
    #sxr-sheet .sxr-tab[aria-selected=true]{color:var(--jf-palette-primary-contrastText,#04121b);background:var(--sxr-primary);box-shadow:0 .15rem .6rem #0003}
    #sxr-sheet .sxr-tabpanel{flex:1 1 auto;min-height:0;overflow:auto;padding:.05rem 0 .25rem;scrollbar-width:thin}
    #sxr-sheet .sxr-tabpanel[hidden]{display:none}
    #sxr-sheet .sxr-tab:focus-visible,#sxr-sheet .sxr-sheet-close:focus-visible,#sxr-sheet .sxr-tabpanel:focus-visible{outline:2px solid var(--sxr-accent);outline-offset:-2px}
    .sxr-cards{display:flex;flex-direction:row;gap:.45rem;align-items:stretch;list-style:none;margin:0;padding:.28rem .65rem .38rem;
      overflow-x:auto;overflow-y:hidden;scroll-snap-type:x mandatory;scroll-padding-inline:.65rem;scroll-behavior:smooth;
      -webkit-overflow-scrolling:touch;overscroll-behavior-x:contain;scrollbar-width:thin;touch-action:pan-x}
    .sxr-cards::-webkit-scrollbar{height:.5rem}
    .sxr-cards::-webkit-scrollbar-thumb{background:#ffffff2e;border-radius:1rem}
    .sxr-card-item{flex:0 0 auto;display:flex;scroll-snap-align:start;scroll-snap-stop:always;width:clamp(4.9rem,7.4vw,5.9rem);max-width:78vw}
    .sxr-card{display:flex;flex-direction:column;width:100%;min-width:0;color:#fff;background:transparent;
      border:0;border-radius:.7rem;overflow:hidden;cursor:pointer;transition:background .16s ease}
    .sxr-card:hover{background:#ffffff12}
    .sxr-card[aria-expanded=true]{background:#ffffff10}
    .sxr-card:focus-visible{outline:2px solid var(--jf-palette-secondary-main,var(--theme-accent-color,#74e4ff));outline-offset:2px}
    .sxr-card-summary{display:flex;flex-direction:column;min-width:0}
    .sxr-card-media{position:relative;width:100%;aspect-ratio:2/3;background:linear-gradient(160deg,#263c50cc,#162434b8);flex:none;overflow:hidden;border-radius:.6rem}
    .sxr-card-face{position:absolute;inset:0;display:grid;place-items:center;color:#b1dbf5;font-weight:700;font-size:1.7em;letter-spacing:.04em}
    .sxr-card-face img{position:absolute;inset:0;width:100%;height:100%;object-fit:cover}
    .sxr-card-body{display:flex;flex-direction:column;gap:.16rem;padding:.38rem .15rem .42rem;min-width:0;text-shadow:0 1px 2px #000a}
    .sxr-card-name{font-size:.92em;font-weight:700;line-height:1.25;margin:0;overflow-wrap:anywhere}
    .sxr-card-role{margin:0;color:#fff;font-weight:600;font-size:.84em;overflow-wrap:anywhere}
    .sxr-card-character{margin:0;color:#c5d0df;font-size:.74em;overflow-wrap:anywhere}
    .sxr-card-badges{display:flex;flex-wrap:wrap;gap:.25rem;margin-top:.05rem}
    .sxr-badge{display:inline-flex;align-items:center;font-size:.66em;line-height:1.5;font-weight:650;padding:0 .35rem;border-radius:999px;background:#ffffff19;color:#fff;white-space:nowrap}
    .sxr-badge-lang{background:#0d5f7a;color:#dff7ff;letter-spacing:.04em}
    .sxr-badge-mask{background:#7a3b2a;color:#ffe3d4}
    .sxr-badge-estimate{background:#6b5216;color:#ffe6a8}
    .sxr-badge-twin{background:#3b356b;color:#ded8ff}
    .sxr-card-voice{display:flex;flex-wrap:wrap;align-items:center;gap:.2rem;margin:.08rem 0 0;font-size:.74em;line-height:1.3;overflow-wrap:anywhere}
    .sxr-voice-label{color:#c5d0df}
    .sxr-card-dub .sxr-voice-label{color:#74e4ff}
    .sxr-voice-name{color:#fff;font-weight:600}
    .sxr-card-detail{border-top:1px solid #ffffff2b;margin:0 .35rem;padding:.38rem 0 .45rem;font-size:.78em;color:#dbe4ee;overflow-wrap:anywhere;text-shadow:0 1px 2px #0008}
    .sxr-card-detail[hidden]{display:none}
    .sxr-card-detail p{margin:0 0 .3rem}
    .sxr-card-detail p:last-child{margin-bottom:0}
    .sxr-card-detail strong{color:#fff;font-weight:650}
    .sxr-card-empty{list-style:none;flex:1 1 auto;min-width:100%}
    #sxr-sheet .sxr-note,.sxr-host-panel .sxr-note{padding:.3rem .7rem .42rem;color:#dbe4ee;margin:0;font-size:.76em;line-height:1.35;text-shadow:0 1px 2px #0008}
    #sxr-sheet .sxr-list{list-style:none;margin:0;padding:.1rem .7rem .3rem;overflow:auto;scrollbar-width:thin;text-shadow:0 1px 2px #0008}
    #sxr-sheet .sxr-list li{display:flex;gap:.55rem;align-items:center;border-top:1px solid #ffffff26;padding:.45rem 0}
    #sxr-sheet .sxr-list li:first-child{border-top:0}
    #sxr-sheet .sxr-list li div{overflow-wrap:anywhere;min-width:0}
    #sxr-sheet .sxr-list .sxr-face{position:relative;display:grid;place-items:center;flex:none;width:2.5em;height:3.1em;
      background:#263c50;color:#b1dbf5;border-radius:.55rem;overflow:hidden;font-weight:600}
    #sxr-sheet .sxr-list img{position:absolute;width:100%;height:100%;inset:0;object-fit:cover}
    #sxr-sheet .sxr-list .sxr-detail{display:block;color:#c5d0df;font-size:.82em;margin-top:.1em}
    #sxr-sheet .sxr-list .sxr-estimate{display:block;color:#ffdc91;font-size:.76em;margin-top:.18em}
    #sxr-sheet .sxr-list .sxr-voice{display:block;color:#99eaff;font-size:.82em;margin-top:.1em}
    .sxr-tmdb-note{display:flex;flex-wrap:wrap;align-items:center;gap:.3rem}
    #sxr-panel .sxr-tmdb-logo,#sxr-sheet .sxr-tmdb-logo,.sxr-host-panel .sxr-tmdb-logo{position:static;inset:auto;display:inline-block;width:auto;height:1.05em;object-fit:contain;vertical-align:-.15em;flex:none}
    .sxr-tmdb-link{display:inline-flex;align-items:center;color:inherit;text-decoration:none;flex:none}
    .sxr-tmdb-info{appearance:none;border:0;background:#ffffff14;color:#c5d0df;font:inherit;font-style:normal;font-weight:700;
      line-height:1;cursor:pointer;width:1.55rem;height:1.55rem;border-radius:50%;padding:0;flex:none}
    .sxr-tmdb-info:hover,.sxr-tmdb-info[aria-expanded=true]{background:#ffffff2a;color:#fff}
    .sxr-tmdb-info:focus-visible{outline:2px solid #74e4ff;outline-offset:-2px}
    .sxr-tmdb-detail{flex:1 1 100%;min-width:0;padding-top:.15rem}
    .sxr-tmdb-detail[hidden]{display:none}
    .sxr-tmdb-required{display:block;color:#c5d0df}
    .sxr-tmdb-hint{display:block;margin-top:.1rem;color:#aeb9c8}
    .sxr-host-panel{color:#fff;font-size:1rem;line-height:1.35;padding:.35rem 0 .75rem;min-width:0}
    .sxr-host-panel[hidden]{display:none}
    .sxr-host-tab{appearance:none;border:0;background:#ffffff12;color:inherit;font:inherit;font-weight:650;cursor:pointer;
      min-height:44px;padding:.45rem 1rem;border-radius:999px;white-space:nowrap}
    .sxr-host-tab[aria-selected=true]{background:var(--jf-palette-primary-main,var(--theme-primary-color,#00a4dc));color:var(--jf-palette-primary-contrastText,#04121b)}
    .sxr-host-tab:focus-visible{outline:2px solid var(--jf-palette-secondary-main,var(--theme-accent-color,#74e4ff));outline-offset:-2px}
    @media(max-width:34rem){
      #sxr-sheet{left:0;right:0;bottom:0;transform:none;width:100vw;max-width:100vw;max-height:70vh;max-height:min(70vh,calc(100dvh - .5rem));border-radius:.9rem .9rem 0 0}
      #sxr-sheet .sxr-sheet-head{padding:.45rem .65rem .2rem}
      #sxr-sheet .sxr-tablist{padding:.02rem .5rem .3rem}
      #sxr-sheet .sxr-cards,.sxr-host-panel .sxr-cards{padding:.3rem .55rem .4rem;scroll-padding-inline:.55rem}
      .sxr-card-item{width:min(46vw,6.1rem)}
    }
    @media(max-height:30rem){
      #sxr-sheet{font-size:.8rem;bottom:.25rem;max-height:calc(100vh - .5rem);max-height:calc(100dvh - .5rem)}
      #sxr-sheet .sxr-sheet-head{padding-top:.4rem}
      .sxr-card-item{width:clamp(4.4rem,8.5vw,5.4rem)}
    }
    @media(prefers-reduced-motion:reduce){
      .sxr-cards{scroll-behavior:auto}
      .sxr-card{transition:none}
      #sxr-sheet .sxr-tab,#sxr-sheet .sxr-sheet-close{transition:none}
    }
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

    const textOf = value => typeof value === 'string' ? value.trim() : '';
    const scalarOf = value => typeof value === 'number' && Number.isFinite(value) ? String(value) : textOf(value);
    const LANG_ALIASES = { deu: 'de', ger: 'de', fre: 'fr', fra: 'fr', chi: 'zh', zho: 'zh', dut: 'nl', nld: 'nl',
        cze: 'cs', ces: 'cs', gre: 'el', ell: 'el', eng: 'en', jpn: 'ja', ita: 'it', spa: 'es', por: 'pt',
        rus: 'ru', kor: 'ko', pol: 'pl', tur: 'tr', hun: 'hu', swe: 'sv', nor: 'no', dan: 'da', fin: 'fi' };

    // Voice data is normalised defensively: older servers only send originalVoice/dubVoice,
    // newer catalogs add voice arrays with language and source per voice.
    function voiceLanguage(value) {
        if (typeof value !== 'string') return '';
        const code = value.trim().toLowerCase().split(/[-_]/)[0];
        if (!/^[a-z]{2,3}$/.test(code)) return '';
        const normalized = LANG_ALIASES[code] || code;
        return /^[a-z]{2}$/.test(normalized) && !['und', 'mul', 'zxx', 'iv'].includes(normalized) ? normalized : '';
    }

    function aliasList(value) {
        if (!Array.isArray(value)) return [];
        const result = [];
        for (const raw of value) {
            const alias = typeof raw === 'string' ? raw.trim() : textOf(raw?.name);
            if (alias && !result.includes(alias)) result.push(alias);
        }
        return result;
    }

    function voiceList(value, fallbackOriginal) {
        if (!Array.isArray(value)) return [];
        const result = [];
        for (const raw of value) {
            if (!raw || typeof raw !== 'object') continue;
            const voice = normalize(raw);
            const name = textOf(voice.name);
            if (!name) continue;
            result.push({
                name,
                language: voiceLanguage(voice.language),
                source: textOf(voice.source),
                original: typeof voice.original === 'boolean' ? voice.original : fallbackOriginal
            });
        }
        return result;
    }

    function entryInfo(raw) {
        const entry = normalize(raw && typeof raw === 'object' ? raw : {});
        const characterName = textOf(entry.characterName);
        const role = textOf(entry.role);
        return {
            entry,
            actorName: textOf(entry.name) || textOf(entry.actorName),
            roleName: role || characterName,
            characterName,
            aliases: aliasList(entry.characterAliases),
            masked: entry.masked === true,
            twinGroup: scalarOf(entry.twinGroup),
            actorId: scalarOf(entry.actorId),
            characterId: scalarOf(entry.characterId),
            certainty: textOf(entry.assignmentCertainty).toLowerCase()
        };
    }

    function voiceLines(entry, activeLanguage) {
        const all = [...voiceList(entry.originalVoices, true), ...voiceList(entry.dubVoices, false)];
        let originals = all.filter(voice => voice.original);
        let dubs = all.filter(voice => !voice.original);
        if (!originals.length) {
            const name = textOf(entry.originalVoice);
            if (name) originals = [{ name, language: '', source: textOf(entry.originalSource), original: true }];
        }
        if (!dubs.length) {
            const name = textOf(entry.dubVoice);
            if (name) dubs = [{ name, language: activeLanguage, source: textOf(entry.dubSource), original: false }];
        }
        const unique = list => {
            const seen = new Set();
            return list.filter(voice => {
                const key = [voice.name, voice.language, voice.source, voice.original].join('\u0001');
                if (seen.has(key)) return false;
                seen.add(key);
                return true;
            });
        };
        originals = unique(originals);
        dubs = unique(dubs);
        return {
            originals,
            dubs,
            activeDubs: activeLanguage ? dubs.filter(voice => voice.language === activeLanguage) : []
        };
    }

    // "estimated" describes the role/performer mapping. A masked assignment without an explicit
    // value is estimated (the server applies the same rule); the separate top-level "estimated"
    // flag only marks face-derived scene presence and must not be conflated with it.
    function assignmentEstimated(info) {
        return info.certainty === 'estimated' || (!info.certainty && info.masked);
    }

    // Shared state of the single loader. The hover/pin panel and the scene views are
    // just different renderings of the same response and the same race/refresh guards.
    let active, displayed, refreshAt = 0, busy = false, timer, dataApi;
    let messageText = '';
    let panelObserver, panelKeySet = false, panelKeyData, panelKeyMessage;
    const panelImages = new Set();
    let sheetOpen = false, sheetTab = 'scene';
    let sheetObserver, sheetKeySet = false, sheetKeyData, sheetKeyMessage, sheetKeyTab;
    const sheetImages = new Set();
    let adapter, adapterObserver, adapterKeySet = false, adapterKeyData, adapterKeyMessage;
    const adapterImages = new Set();
    let cardSeq = 0;

    // The player sheet: tab bar plus the horizontal "In dieser Szene" cards and the X-Ray list.
    const sheet = element('section', 'sxr-sheet');
    sheet.id = 'sxr-sheet';
    sheet.hidden = true;
    sheet.setAttribute('role', 'dialog');
    sheet.setAttribute('aria-modal', 'false');
    sheet.setAttribute('aria-labelledby', 'sxr-sheet-title');
    const sheetHead = element('header', 'sxr-sheet-head');
    const sheetTitles = element('div', 'sxr-sheet-titles');
    const sheetTitle = element('h2', 'sxr-sheet-title', 'Smart X-Ray');
    sheetTitle.id = 'sxr-sheet-title';
    const sheetMeta = element('span', 'sxr-meta');
    sheetTitles.append(sheetTitle, sheetMeta);
    const sheetClose = element('button', 'sxr-sheet-close', '×');
    sheetClose.type = 'button';
    sheetClose.setAttribute('aria-label', 'In dieser Szene schließen');
    sheetHead.append(sheetTitles, sheetClose);
    const tablist = element('div', 'sxr-tablist');
    tablist.setAttribute('role', 'tablist');
    tablist.setAttribute('aria-label', 'Smart X-Ray');
    tablist.setAttribute('aria-orientation', 'horizontal');
    const sceneTab = element('button', 'sxr-tab', 'In dieser Szene');
    sceneTab.type = 'button';
    sceneTab.id = 'sxr-tab-scene';
    sceneTab.setAttribute('role', 'tab');
    sceneTab.setAttribute('aria-selected', 'true');
    sceneTab.setAttribute('aria-controls', 'sxr-tabpanel-scene');
    sceneTab.tabIndex = 0;
    const xrayTab = element('button', 'sxr-tab', 'X-Ray');
    xrayTab.type = 'button';
    xrayTab.id = 'sxr-tab-xray';
    xrayTab.setAttribute('role', 'tab');
    xrayTab.setAttribute('aria-selected', 'false');
    xrayTab.setAttribute('aria-controls', 'sxr-tabpanel-xray');
    xrayTab.tabIndex = -1;
    tablist.append(sceneTab, xrayTab);
    const scenePanel = element('div', 'sxr-tabpanel sxr-scene-panel');
    scenePanel.id = 'sxr-tabpanel-scene';
    scenePanel.setAttribute('role', 'tabpanel');
    scenePanel.setAttribute('aria-labelledby', 'sxr-tab-scene');
    scenePanel.tabIndex = 0;
    const xrayPanel = element('div', 'sxr-tabpanel sxr-xray-panel');
    xrayPanel.id = 'sxr-tabpanel-xray';
    xrayPanel.setAttribute('role', 'tabpanel');
    xrayPanel.setAttribute('aria-labelledby', 'sxr-tab-xray');
    xrayPanel.tabIndex = 0;
    xrayPanel.hidden = true;
    sheet.append(sheetHead, tablist, scenePanel, xrayPanel);

    const sceneToggle = element('button', 'paper-icon-button-light autoSize sxr-scene-toggle');
    sceneToggle.type = 'button';
    sceneToggle.title = 'In dieser Szene';
    sceneToggle.setAttribute('aria-label', 'In dieser Szene');
    sceneToggle.setAttribute('aria-haspopup', 'dialog');
    sceneToggle.setAttribute('aria-controls', sheet.id);
    sceneToggle.setAttribute('aria-expanded', 'false');
    sceneToggle.append(element('span', 'sxr-label', 'Szene'));

    // Hover state: the panel opens on pointer movement, stays open over player or panel and closes after a short delay.
    // An explicit click pins it; closing it explicitly blocks only the rest of the current hover.
    const HOVER_CLOSE_MS = 400;
    let hovering = false, hoverBlocked = false, pinned = false, hoverFor, closeTimer, lastTouch = -1e9;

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

    let tmdbNoteSeq = 0;
    function tmdbNote(data) {
        if (data.tmdb !== true) return null;
        // A compact brand mark keeps the player quiet. The full required notice stays available
        // here through the info toggle and permanently in the admin "Quellen und Lizenzen" section.
        const note = element('div', 'sxr-note sxr-tmdb-note');
        const link = element('a', 'sxr-tmdb-link');
        link.href = 'https://www.themoviedb.org';
        link.target = '_blank';
        link.rel = 'noopener noreferrer';
        link.setAttribute('aria-label', 'TMDB');
        const logo = element('img', 'sxr-tmdb-logo');
        logo.alt = 'TMDB';
        logo.src = TMDB_LOGO;
        link.append(logo);
        const info = element('button', 'sxr-tmdb-info', 'i');
        info.type = 'button';
        info.title = 'TMDB-Quellenhinweis';
        info.setAttribute('aria-label', 'TMDB-Quellenhinweis anzeigen');
        const detail = element('span', 'sxr-tmdb-detail');
        detail.id = 'sxr-tmdb-detail-' + (++tmdbNoteSeq);
        detail.hidden = true;
        const required = element('span', 'sxr-tmdb-required',
            'This program uses TMDB and the TMDB APIs but is not endorsed, certified, or otherwise approved by TMDB.');
        required.lang = 'en';
        const hint = element('span', 'sxr-tmdb-hint',
            'Besetzung und Bilder teilweise von TMDB. Nicht von TMDB unterstützt oder zertifiziert.');
        detail.append(required, hint);
        info.setAttribute('aria-expanded', 'false');
        info.setAttribute('aria-controls', detail.id);
        info.addEventListener('click', () => {
            const opening = detail.hidden;
            detail.hidden = !opening;
            info.setAttribute('aria-expanded', String(opening));
        });
        note.append(link, info, detail);
        return note;
    }

    async function portrait(face, entry, itemId, api, urls = panelImages) {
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
                urls.add(photo.src);
            } else if (isId(id)) {
                photo.src = api.getImageUrl(id, { type: 'Primary', maxWidth: 140, maxHeight: 180 });
            } else return;
            face.append(photo);
        } catch { /* Missing pictures keep the initials. */ }
    }

    // The classic vertical list, used by the X-Ray panel and the X-Ray tab of the sheet.
    function buildList(data, api, urls, onObserver) {
        const list = element('ul', 'sxr-list');
        list.tabIndex = 0;
        // A series can have hundreds of cast members. Only request pictures near the viewport.
        const deferred = new WeakMap();
        let watch;
        if (window.IntersectionObserver) {
            watch = new IntersectionObserver((records, io) => {
                for (const { target, isIntersecting } of records) {
                    if (!isIntersecting || !target.isConnected) continue;
                    io.unobserve(target);
                    void portrait(target, deferred.get(target), data.itemId, api, urls);
                }
            }, { root: list, rootMargin: '100px' });
            onObserver(watch);
        }
        if (!data.entries.length) list.append(element('li', 'sxr-detail', 'Keine Besetzungsdaten verfügbar.'));
        for (const raw of data.entries) {
            const entry = normalize(raw);
            const row = element('li');
            const name = textOf(entry.name);
            const initials = name.split(/\s+/).filter(Boolean).slice(0, 2).map(s => s[0]).join('');
            const face = element('span', 'sxr-face', initials);
            face.setAttribute('aria-hidden', 'true');
            const text = element('div');
            text.append(element('strong', '', name));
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
            if (watch) {
                deferred.set(face, entry);
                watch.observe(face);
            } else void portrait(face, entry, data.itemId, api, urls);
        }
        return { list, note: tmdbNote(data) };
    }

    function fillCardDetail(detail, info, voices) {
        const add = (label, value) => {
            if (!value) return;
            const line = element('p');
            line.append(element('strong', '', label + ': '), value);
            detail.append(line);
        };
        if (info.aliases.length) add('Alternativnamen', info.aliases.join(', '));
        const describe = voice => {
            const parts = [voice.name];
            if (voice.language) parts.push('(' + voice.language.toUpperCase() + ')');
            if (voice.source) parts.push('– ' + voice.source);
            return parts.join(' ');
        };
        for (const voice of voices.originals) add('Originalstimme', describe(voice));
        for (const voice of voices.dubs) add('Synchronstimme', describe(voice));
        const source = textOf(info.entry.source);
        if (source) {
            let label = source;
            if (Number.isFinite(info.entry.confidence)) {
                label += source.startsWith('Lokaler Gesichtsabgleich')
                    ? ' · Ähnlichkeit ' + info.entry.confidence.toLocaleString('de-DE', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
                    : ' · ' + Math.round(100 * info.entry.confidence) + ' %';
            }
            add('Quelle', label);
        }
        if (assignmentEstimated(info)) add('Zuordnung', 'geschätzt');
        else if (info.certainty === 'confirmed') add('Zuordnung', 'bestätigt');
        if (info.masked) add('Hinweis', 'Der Charakter ist maskiert.');
        if (info.twinGroup) add('Hinweis', 'Zwillingsrolle – getrennt von anderen Rollen geführt.');
        if (!detail.childElementCount) detail.append(element('p', 'sxr-detail-empty', 'Keine weiteren Angaben.'));
    }

    function prefersReducedMotion() {
        try { return Boolean(window.matchMedia?.('(prefers-reduced-motion: reduce)').matches); } catch { return false; }
    }

    function onCardsWheel(event) {
        const list = event.currentTarget;
        if (Math.abs(event.deltaY) <= Math.abs(event.deltaX)) return;
        if (list.scrollWidth <= list.clientWidth + 1) return;
        event.preventDefault();
        list.scrollLeft += event.deltaY;
    }

    // Jellyfin Web adjusts the player volume from a document-level wheel listener. Wheel input
    // over our overlays belongs to those surfaces and must never reach that handler. The
    // listener is passive, so native scrolling of the X-Ray lists stays untouched.
    function containWheel(event) {
        event.stopPropagation();
    }

    function onCardsKeydown(event) {
        if (event.defaultPrevented || event.altKey || event.ctrlKey || event.metaKey) return;
        if (!['ArrowLeft', 'ArrowRight', 'Home', 'End'].includes(event.key)) return;
        const list = event.currentTarget;
        const card = event.target?.closest?.('.sxr-card');
        if (!card || !list.contains(card)) return;
        event.preventDefault();
        event.stopPropagation();
        const behavior = prefersReducedMotion() ? 'auto' : 'smooth';
        const item = list.querySelector('.sxr-card-item');
        const width = item?.getBoundingClientRect?.().width || 0;
        const step = width > 0 ? width + 13 : Math.max(160, Math.round((list.clientWidth || 300) * 0.8));
        if (event.key === 'Home' || event.key === 'End') {
            const left = event.key === 'Home' ? 0 : Math.max(0, list.scrollWidth - list.clientWidth);
            if (typeof list.scrollTo === 'function') list.scrollTo({ left, behavior });
            else list.scrollLeft = left;
            return;
        }
        const delta = event.key === 'ArrowRight' ? step : -step;
        if (typeof list.scrollBy === 'function') list.scrollBy({ left: delta, behavior });
        else list.scrollLeft = Math.max(0, list.scrollLeft + delta);
    }

    // The horizontal card row. Every server entry becomes its own card: two roles of the same
    // actor, two actors for the same role and twins are never merged.
    function buildCards(data, api, urls, onObserver) {
        const list = element('ul', 'sxr-cards');
        list.setAttribute('role', 'list');
        list.setAttribute('aria-label', 'Darstellerkarten');
        list.addEventListener('wheel', onCardsWheel, { passive: false });
        list.addEventListener('keydown', onCardsKeydown);
        if (!data.entries.length) {
            const empty = element('li', 'sxr-card-empty');
            empty.append(element('p', 'sxr-note', 'Keine Besetzungsdaten verfügbar.'));
            list.append(empty);
            return { list, note: tmdbNote(data) };
        }
        const activeLanguage = voiceLanguage(data.language);
        const deferred = new WeakMap();
        let watch;
        if (window.IntersectionObserver) {
            watch = new IntersectionObserver((records, io) => {
                for (const { target, isIntersecting } of records) {
                    if (!isIntersecting || !target.isConnected) continue;
                    io.unobserve(target);
                    void portrait(target, deferred.get(target), data.itemId, api, urls);
                }
            }, { root: list, rootMargin: '160px' });
            onObserver(watch);
        }
        for (const raw of data.entries) {
            const info = entryInfo(raw);
            const entry = info.entry;
            const voices = voiceLines(entry, activeLanguage);
            const item = element('li', 'sxr-card-item');
            const card = element('article', 'sxr-card');
            card.tabIndex = 0;
            card.setAttribute('role', 'button');
            card.setAttribute('aria-expanded', 'false');
            const detailId = 'sxr-card-detail-' + (++cardSeq);
            card.setAttribute('aria-controls', detailId);
            if (info.actorId) card.dataset.actorId = info.actorId;
            if (info.characterId) card.dataset.characterId = info.characterId;
            if (info.twinGroup) card.dataset.twinGroup = info.twinGroup;
            if (info.certainty) card.dataset.assignmentCertainty = info.certainty;

            const summary = element('div', 'sxr-card-summary');
            const media = element('div', 'sxr-card-media');
            const face = element('span', 'sxr-card-face');
            face.setAttribute('aria-hidden', 'true');
            face.textContent = info.actorName.split(/\s+/).filter(Boolean).slice(0, 2).map(part => part[0]).join('');
            media.append(face);
            const body = element('div', 'sxr-card-body');
            body.append(element('h3', 'sxr-card-name', info.actorName || '—'));
            if (info.roleName) body.append(element('p', 'sxr-card-role', info.roleName));
            if (info.characterName && info.characterName !== info.roleName) {
                body.append(element('p', 'sxr-card-character', 'Figur: ' + info.characterName));
            }
            const badges = element('div', 'sxr-card-badges');
            if (info.masked) badges.append(element('span', 'sxr-badge sxr-badge-mask', 'Maskiert'));
            if (assignmentEstimated(info)) {
                badges.append(element('span', 'sxr-badge sxr-badge-estimate', 'Zuordnung geschätzt'));
            }
            if (info.twinGroup) {
                const twin = element('span', 'sxr-badge sxr-badge-twin', 'Zwilling');
                twin.title = 'Zwillingsrolle – getrennte Zuordnung';
                badges.append(twin);
            }
            if (badges.childElementCount) body.append(badges);
            // All documented original voices are shown regardless of the active track; dub voices
            // only for the active audio language. Multiple speakers stay separate lines.
            for (const voice of voices.originals) {
                const line = element('p', 'sxr-card-voice sxr-card-original');
                line.append(element('span', 'sxr-voice-label', 'Originalstimme'));
                if (voice.language) {
                    const badge = element('span', 'sxr-badge sxr-badge-lang', voice.language.toUpperCase());
                    badge.lang = voice.language;
                    line.append(badge);
                }
                line.append(element('span', 'sxr-voice-name', voice.name));
                body.append(line);
            }
            for (const voice of voices.activeDubs) {
                const line = element('p', 'sxr-card-voice sxr-card-dub');
                line.append(element('span', 'sxr-voice-label', 'Synchronstimme'));
                const badge = element('span', 'sxr-badge sxr-badge-lang', voice.language.toUpperCase());
                badge.lang = voice.language;
                line.append(badge, element('span', 'sxr-voice-name', voice.name));
                body.append(line);
            }
            summary.append(media, body);
            card.append(summary);

            const detail = element('div', 'sxr-card-detail');
            detail.id = detailId;
            detail.hidden = true;
            fillCardDetail(detail, info, voices);
            card.append(detail);
            const toggle = () => {
                const open = detail.hidden;
                detail.hidden = !open;
                card.setAttribute('aria-expanded', String(open));
            };
            // Click and tap operate the same toggle; Enter/Space do it from the keyboard.
            card.addEventListener('click', event => { if (!detail.contains(event.target)) toggle(); });
            card.addEventListener('keydown', event => {
                if (event.key === 'Enter' || event.key === ' ' || event.key === 'Spacebar') {
                    event.preventDefault();
                    event.stopPropagation();
                    toggle();
                }
            });
            item.append(card);
            list.append(item);
            if (watch) {
                deferred.set(face, entry);
                watch.observe(face);
            } else void portrait(face, entry, data.itemId, api, urls);
        }
        return { list, note: tmdbNote(data) };
    }

    function clearPanel() {
        panelObserver?.disconnect();
        panelObserver = undefined;
        panel.replaceChildren(header);
        title.textContent = 'Smart X-Ray';
        for (const url of panelImages) URL.revokeObjectURL(url);
        panelImages.clear();
    }

    function clearSheetContent() {
        sheetObserver?.disconnect();
        sheetObserver = undefined;
        scenePanel.replaceChildren();
        xrayPanel.replaceChildren();
        sheetMeta.textContent = '';
        for (const url of sheetImages) URL.revokeObjectURL(url);
        sheetImages.clear();
    }

    function clearAdapterContent(state = adapter) {
        adapterObserver?.disconnect();
        adapterObserver = undefined;
        if (state?.panel) state.panel.replaceChildren();
        for (const url of adapterImages) URL.revokeObjectURL(url);
        adapterImages.clear();
    }

    function renderPanel() {
        if (panel.hidden) {
            if (panelKeySet) {
                clearPanel();
                panelKeySet = false;
                panelKeyData = undefined;
                panelKeyMessage = undefined;
            }
            return;
        }
        const wantData = displayed || null;
        const wantMessage = displayed ? '' : messageText;
        if (panelKeySet && panelKeyData === wantData && panelKeyMessage === wantMessage) return;
        clearPanel();
        panelKeySet = true;
        panelKeyData = wantData;
        panelKeyMessage = wantMessage;
        if (wantData) {
            title.textContent = wantData.inScene ? 'In dieser Szene' : 'Allgemeine Besetzung';
            const details = [];
            if (wantData.inScene) details.push(time(wantData.startMs) + ' – ' + time(wantData.endMs));
            else details.push('Ohne Szenenzuordnung');
            if (wantData.language) details.push('Ton ' + String(wantData.language).toUpperCase());
            title.append(element('span', 'sxr-meta', details.join(' · ')));
            const built = buildList(wantData, dataApi, panelImages, io => { panelObserver = io; });
            panel.append(built.list);
            if (built.note) panel.append(built.note);
        } else if (wantMessage) {
            panel.append(element('p', 'sxr-note', wantMessage));
        }
    }

    function renderSheet() {
        if (!sheetOpen) {
            if (sheetKeySet) {
                clearSheetContent();
                sheetKeySet = false;
                sheetKeyData = undefined;
                sheetKeyMessage = undefined;
                sheetKeyTab = undefined;
            }
            return;
        }
        const wantData = displayed || null;
        const wantMessage = displayed ? '' : messageText;
        if (sheetKeySet && sheetKeyData === wantData && sheetKeyMessage === wantMessage && sheetKeyTab === sheetTab) return;
        clearSheetContent();
        sheetKeySet = true;
        sheetKeyData = wantData;
        sheetKeyMessage = wantMessage;
        sheetKeyTab = sheetTab;
        const target = sheetTab === 'scene' ? scenePanel : xrayPanel;
        if (wantData) {
            const details = [];
            if (wantData.inScene) details.push(time(wantData.startMs) + ' – ' + time(wantData.endMs));
            else details.push('Ohne Szenenzuordnung');
            if (wantData.language) details.push('Ton ' + String(wantData.language).toUpperCase());
            sheetMeta.textContent = (wantData.inScene ? 'In dieser Szene' : 'Allgemeine Besetzung') + ' · ' + details.join(' · ');
            const built = sheetTab === 'scene'
                ? buildCards(wantData, dataApi, sheetImages, io => { sheetObserver = io; })
                : buildList(wantData, dataApi, sheetImages, io => { sheetObserver = io; });
            target.append(built.list);
            if (built.note) target.append(built.note);
        } else if (wantMessage) {
            target.append(element('p', 'sxr-note', wantMessage));
        }
    }

    function renderAdapter() {
        const state = adapter;
        if (!state || !state.active) {
            if (adapterKeySet) {
                clearAdapterContent(state);
                adapterKeySet = false;
                adapterKeyData = undefined;
                adapterKeyMessage = undefined;
            }
            return;
        }
        const wantData = displayed || null;
        const wantMessage = displayed ? '' : messageText;
        if (adapterKeySet && adapterKeyData === wantData && adapterKeyMessage === wantMessage) return;
        clearAdapterContent(state);
        adapterKeySet = true;
        adapterKeyData = wantData;
        adapterKeyMessage = wantMessage;
        if (wantData) {
            const built = buildCards(wantData, dataApi, adapterImages, io => { adapterObserver = io; });
            state.panel.append(built.list);
            if (built.note) state.panel.append(built.note);
        } else if (wantMessage) {
            state.panel.append(element('p', 'sxr-note', wantMessage));
        }
    }

    function renderViews() {
        renderPanel();
        renderSheet();
        renderAdapter();
    }

    function show(data, api) {
        dataApi = api;
        if (displayed && JSON.stringify(displayed) === JSON.stringify(data)) {
            renderViews();
            return;
        }
        displayed = data;
        messageText = '';
        renderViews();
    }

    function message(text) {
        messageText = text;
        displayed = null;
        renderViews();
    }

    function hidePanel() {
        clearClose();
        pinned = false;
        panel.hidden = true;
        toggle.setAttribute('aria-expanded', 'false');
        clearPanel();
        panelKeySet = false;
        panelKeyData = undefined;
        panelKeyMessage = undefined;
        if (!sheetOpen && !adapter?.active) {
            active = undefined;
            displayed = null;
            messageText = '';
            refreshAt = 0;
            renderSheet();
            renderAdapter();
        }
    }

    function dismiss() {
        // Stay closed until the pointer has left player and panel; the next hover or a click opens again.
        const inside = hovering;
        hidePanel();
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
        if (!panel.hidden) hidePanel();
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

    function updateSheetTabs() {
        const sceneSelected = sheetTab === 'scene';
        sceneTab.setAttribute('aria-selected', String(sceneSelected));
        sceneTab.tabIndex = sceneSelected ? 0 : -1;
        xrayTab.setAttribute('aria-selected', String(!sceneSelected));
        xrayTab.tabIndex = sceneSelected ? -1 : 0;
        scenePanel.hidden = !sceneSelected;
        xrayPanel.hidden = sceneSelected;
    }

    function setSheetTab(name, { focus = false } = {}) {
        if (name !== 'scene' && name !== 'xray') return;
        sheetTab = name;
        updateSheetTabs();
        if (focus) (name === 'scene' ? sceneTab : xrayTab).focus({ preventScroll: true });
        renderSheet();
    }

    function openSheet() {
        if (sheetOpen || adapter) return;
        sheetOpen = true;
        sheet.hidden = false;
        sheetTab = 'scene';
        updateSheetTabs();
        sceneToggle.setAttribute('aria-expanded', 'true');
        clearClose();
        update();
        sceneTab.focus({ preventScroll: true });
    }

    function closeSheet({ focusTrigger = true } = {}) {
        if (!sheetOpen) return;
        sheetOpen = false;
        sheet.hidden = true;
        sceneToggle.setAttribute('aria-expanded', 'false');
        clearSheetContent();
        sheetKeySet = false;
        sheetKeyData = undefined;
        sheetKeyMessage = undefined;
        sheetKeyTab = undefined;
        if (panel.hidden && !adapter?.active) {
            active = undefined;
            displayed = null;
            messageText = '';
            refreshAt = 0;
        }
        renderPanel();
        renderAdapter();
        if (focusTrigger) {
            if (sceneToggle.isConnected && !sceneToggle.hidden) sceneToggle.focus({ preventScroll: true });
            else if (adapter?.tab?.isConnected) adapter.tab.focus({ preventScroll: true });
        }
    }

    function closeAllViews() {
        if (!panel.hidden) hidePanel();
        if (sheetOpen) closeSheet({ focusTrigger: false });
        if (adapter?.active) deactivateAdapter(adapter, { keepHostSelection: false });
        active = undefined;
        displayed = null;
        messageText = '';
        refreshAt = 0;
        renderViews();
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

    // ---------------------------------------------------------------------------------------
    // Optional generic host adapter: a player skin (for example Swiftfin) may render its own
    // role=tablist with Info, Chapters or Queue tabs. When such a tablist exists inside the
    // player, hang a real tab + tabpanel into it. Jellyfin Web 12.4 has no such tab bar; there
    // the native OSD button and the sheet with its capsule-style tab bar take over.
    // ---------------------------------------------------------------------------------------
    const HOST_TAB_LABEL = /^(?:info|information|informationen|chapters?|kapitel|queue|warteschlange|episodes?|episoden)(?:\s*[\(\[]?\d+[\)\]]?)?$/i;

    function hostTabLabel(tab) {
        return (tab.getAttribute('aria-label') || tab.textContent || '').trim().toLowerCase().replace(/\s+/g, ' ');
    }

    function findHostTablist(page) {
        const found = new Set();
        for (const root of [page, document.querySelector('.videoPlayerContainer')]) {
            if (!root) continue;
            if (root.matches?.('[role="tablist"]')) found.add(root);
            for (const list of root.querySelectorAll('[role="tablist"]')) found.add(list);
        }
        let best = null, bestScore = 0;
        for (const list of found) {
            if (list.closest('#sxr-sheet, #sxr-panel, .sxr-host-panel')) continue;
            if (!list.closest('#videoOsdPage, .videoPlayerContainer, .osdHeader') && list !== page) continue;
            const tabs = Array.from(list.querySelectorAll('[role="tab"]')).filter(tab => tab.id !== 'sxr-host-tab');
            if (!tabs.length) continue;
            const score = tabs.filter(tab => HOST_TAB_LABEL.test(hostTabLabel(tab))).length;
            if (score > bestScore) {
                best = list;
                bestScore = score;
            }
        }
        return best;
    }

    function adapterTabs(state) {
        return Array.from(state.tablist.querySelectorAll('[role="tab"]')).filter(tab => tab !== state.tab);
    }

    function activateAdapter(state) {
        if (!state || adapter !== state) return;
        if (state.active) {
            if (state.tab.isConnected) state.tab.focus({ preventScroll: true });
            return;
        }
        state.active = true;
        state.previous.clear();
        state.hiddenPanels.clear();
        for (const tab of adapterTabs(state)) {
            state.previous.set(tab, { selected: tab.getAttribute('aria-selected'), tabindex: tab.getAttribute('tabindex') });
            tab.setAttribute('aria-selected', 'false');
            tab.setAttribute('tabindex', '-1');
            const panelId = tab.getAttribute('aria-controls');
            const target = panelId ? document.getElementById(panelId) : null;
            if (target && !state.hiddenPanels.has(target)) {
                state.hiddenPanels.set(target, target.hidden);
                target.hidden = true;
            }
        }
        state.tab.setAttribute('aria-selected', 'true');
        state.tab.tabIndex = 0;
        state.panel.hidden = false;
        update();
    }

    // keepHostSelection is used when a host tab was clicked: the host's own handler may already
    // have selected that tab and toggled its panel, so only the state we forced is undone.
    function deactivateAdapter(state = adapter, { keepHostSelection = true } = {}) {
        if (!state || !state.active) return;
        state.active = false;
        const tabs = adapterTabs(state);
        const hiddenPanels = [...state.hiddenPanels.keys()];
        if (!keepHostSelection) {
            for (const [tab, saved] of state.previous) {
                if (!tab.isConnected) continue;
                if (saved.selected == null) tab.removeAttribute('aria-selected');
                else tab.setAttribute('aria-selected', saved.selected);
                if (saved.tabindex == null) tab.removeAttribute('tabindex');
                else tab.setAttribute('tabindex', saved.tabindex);
            }
            for (const [target, savedHidden] of state.hiddenPanels) {
                if (target.isConnected) target.hidden = savedHidden;
            }
        } else {
            // A host tab was clicked. Its own handler owns aria-selected/tabindex and may run
            // before or after this delegated listener, so never restore stale tab state here.
            // Only the panels we hid are reconciled, once now and once after all click handlers.
            const reconcile = () => {
                if (adapter !== state) return;
                for (const target of hiddenPanels) {
                    if (!target.isConnected) continue;
                    const owner = tabs.find(tab => tab.getAttribute('aria-controls') === target.id);
                    target.hidden = !(owner && owner.getAttribute('aria-selected') === 'true');
                }
            };
            reconcile();
            queueMicrotask(reconcile);
        }
        state.tab.setAttribute('aria-selected', 'false');
        state.tab.tabIndex = -1;
        state.panel.hidden = true;
        state.previous.clear();
        state.hiddenPanels.clear();
        if (adapter === state) {
            clearAdapterContent(state);
            adapterKeySet = false;
            adapterKeyData = undefined;
            adapterKeyMessage = undefined;
            if (panel.hidden && !sheetOpen) {
                active = undefined;
                displayed = null;
                messageText = '';
                refreshAt = 0;
            }
            renderPanel();
            renderSheet();
        }
    }

    function releaseAdapter() {
        const state = adapter;
        if (!state) return;
        if (state.active) deactivateAdapter(state, { keepHostSelection: false });
        adapter = null;
        state.tablist.removeEventListener('click', state.onClick);
        state.tablist.removeEventListener('keydown', state.onKey);
        state.tab.remove();
        state.panel.remove();
        clearAdapterContent(state);
        adapterKeySet = false;
        adapterKeyData = undefined;
        adapterKeyMessage = undefined;
        if (panel.hidden && !sheetOpen) {
            active = undefined;
            displayed = null;
            messageText = '';
            refreshAt = 0;
        }
    }

    function onAdapterClick(event, state) {
        if (adapter !== state) return;
        const target = event.target?.closest?.('[role="tab"]');
        if (!target || !state.tablist.contains(target)) return;
        if (target === state.tab) {
            activateAdapter(state);
            return;
        }
        if (state.active) deactivateAdapter(state, { keepHostSelection: true });
    }

    function onAdapterKeydown(event, state) {
        if (adapter !== state || event.defaultPrevented || event.altKey || event.ctrlKey || event.metaKey) return;
        const target = event.target?.closest?.('[role="tab"]');
        if (!target || !state.tablist.contains(target)) return;
        const tabs = Array.from(state.tablist.querySelectorAll('[role="tab"]'));
        const index = tabs.indexOf(target);
        if (index < 0) return;
        let next;
        if (event.key === 'ArrowRight') next = tabs[(index + 1) % tabs.length];
        else if (event.key === 'ArrowLeft') next = tabs[(index - 1 + tabs.length) % tabs.length];
        else if (event.key === 'Home') next = tabs[0];
        else if (event.key === 'End') next = tabs[tabs.length - 1];
        else return;
        event.preventDefault();
        event.stopPropagation();
        if (next === state.tab) {
            activateAdapter(state);
            state.tab.focus({ preventScroll: true });
            return;
        }
        if (state.active) deactivateAdapter(state, { keepHostSelection: false });
        next.focus({ preventScroll: true });
        next.click();
    }

    function syncAdapter(ctx) {
        const host = findHostTablist(ctx.page);
        if (!host) {
            releaseAdapter();
            return;
        }
        if (adapter && adapter.tablist === host && adapter.tab.isConnected && adapter.panel.isConnected) return;
        releaseAdapter();
        if (sheetOpen) closeSheet({ focusTrigger: false });
        const tab = element('button', 'sxr-tab sxr-host-tab', 'In dieser Szene');
        tab.type = 'button';
        tab.id = 'sxr-host-tab';
        tab.setAttribute('role', 'tab');
        tab.setAttribute('aria-selected', 'false');
        tab.setAttribute('aria-controls', 'sxr-host-panel');
        tab.setAttribute('aria-label', 'In dieser Szene');
        tab.tabIndex = -1;
        const hostPanel = element('div', 'sxr-host-panel');
        hostPanel.id = 'sxr-host-panel';
        hostPanel.setAttribute('role', 'tabpanel');
        hostPanel.setAttribute('aria-labelledby', 'sxr-host-tab');
        hostPanel.hidden = true;
        hostPanel.addEventListener('wheel', containWheel, { passive: true });
        const existing = Array.from(host.querySelectorAll('[role="tab"]')).filter(t => t !== tab);
        let lastPanel = null;
        for (const t of existing) {
            const id = t.getAttribute('aria-controls');
            const target = id ? document.getElementById(id) : null;
            if (target) lastPanel = target;
        }
        if (lastPanel?.parentElement) lastPanel.parentElement.insertBefore(hostPanel, lastPanel.nextSibling);
        else host.insertAdjacentElement('afterend', hostPanel);
        host.append(tab);
        const state = { tablist: host, tab, panel: hostPanel, active: false, previous: new Map(), hiddenPanels: new Map() };
        state.onClick = event => onAdapterClick(event, state);
        state.onKey = event => onAdapterKeydown(event, state);
        host.addEventListener('click', state.onClick);
        host.addEventListener('keydown', state.onKey);
        adapter = state;
    }

    function update() {
        clearTimeout(timer);
        const ctx = current();
        if (!ctx) {
            if (!panel.hidden) hidePanel();
            if (sheetOpen) closeSheet({ focusTrigger: false });
            releaseAdapter();
            resetHover();
            panel.remove();
            toggle.remove();
            sceneToggle.remove();
            sheet.remove();
            active = undefined;
            displayed = null;
            messageText = '';
            refreshAt = 0;
            renderViews();
            timer = setTimeout(update, 1600);
            return;
        }
        adopt(ctx);
        if (toggle.parentElement !== ctx.settings.parentElement) ctx.settings.before(toggle);
        if (sceneToggle.parentElement !== ctx.settings.parentElement) toggle.after(sceneToggle);
        if (panel.parentElement !== ctx.page) ctx.page.append(panel);
        if (sheet.parentElement !== ctx.page) ctx.page.append(sheet);
        syncAdapter(ctx);
        sceneToggle.hidden = Boolean(adapter);
        const visible = !panel.hidden || sheetOpen || Boolean(adapter?.active);
        timer = setTimeout(update, visible ? 240 : 1000);
        if (!visible || document.hidden) {
            renderViews();
            return;
        }
        if (active && (active.user !== ctx.user || active.api !== ctx.api)) {
            closeAllViews();
            return;
        }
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
        renderViews();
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
        // The X-Ray panel's own buttons and the scene sheet/tab are not the video surface.
        if (node.closest('.sxr-scene-toggle, #sxr-sheet, .sxr-host-tab, .sxr-host-panel')) return false;
        return panel.contains(node) || toggle.contains(node) ||
            // Video container and OSD page hold the picture and controls; Jellyfin puts the title/back bar in .osdHeader.
            Boolean(node.closest('.videoPlayerContainer, #videoOsdPage, .osdHeader'));
    }

    function openHover() {
        if (!panel.hidden || hoverBlocked || pinned || sheetOpen) return;
        if (!panel.isConnected || !toggle.isConnected || !current()) return;
        reveal(false);
    }

    function scheduleClose() {
        clearClose();
        if (pinned || panel.hidden) return;
        closeTimer = setTimeout(() => {
            closeTimer = undefined;
            if (hovering || pinned || panel.hidden) return;
            hidePanel();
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
            hidePanel();
            hoverBlocked = inside;
            return;
        }
        hoverBlocked = false;
        pinned = true;
        reveal(true);
    });
    close.addEventListener('click', dismiss);
    for (const name of ['pointerdown', 'click', 'dblclick']) panel.addEventListener(name, e => e.stopPropagation());
    for (const name of ['pointerdown', 'click', 'dblclick']) sheet.addEventListener(name, e => e.stopPropagation());
    panel.addEventListener('wheel', containWheel, { passive: true });
    sheet.addEventListener('wheel', containWheel, { passive: true });
    // Keys used inside the sheet belong to its controls and must not trigger player shortcuts.
    sheet.addEventListener('keydown', event => event.stopPropagation());

    sceneToggle.addEventListener('click', () => {
        clearClose();
        if (sheetOpen) closeSheet();
        else openSheet();
    });
    sheetClose.addEventListener('click', () => closeSheet());
    sceneTab.addEventListener('click', () => setSheetTab('scene'));
    xrayTab.addEventListener('click', () => setSheetTab('xray'));
    tablist.addEventListener('keydown', event => {
        const target = event.target?.closest?.('[role="tab"]');
        if (!target || !tablist.contains(target)) return;
        const tabs = [sceneTab, xrayTab];
        const index = tabs.indexOf(target);
        if (index < 0) return;
        let next;
        if (event.key === 'ArrowRight') next = tabs[(index + 1) % tabs.length];
        else if (event.key === 'ArrowLeft') next = tabs[(index - 1 + tabs.length) % tabs.length];
        else if (event.key === 'Home') next = tabs[0];
        else if (event.key === 'End') next = tabs[tabs.length - 1];
        else return;
        event.preventDefault();
        event.stopPropagation();
        setSheetTab(next === sceneTab ? 'scene' : 'xray', { focus: true });
    });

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
        if (e.key !== 'Escape') return;
        if (sheetOpen) {
            e.stopPropagation();
            e.preventDefault();
            closeSheet();
            return;
        }
        if (panel.hidden) return;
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
    updateSheetTabs();
    update();
})();
