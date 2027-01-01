/*!
 * shokohome - anime-centric homepage for Jellyfin.
 * Injected by the shokohome plugin. Mounts into its own root inside the home tab and
 * replaces the stock home sections visually; it never modifies Jellyfin's scripts.
 * All data comes from the plugin's own authenticated endpoints. Jellyfin serialises API
 * payloads in PascalCase, so DTO properties are read with PascalCase names.
 */
(function () {
    'use strict';

    if (window.__shokohomeLoaded) {
        return;
    }
    window.__shokohomeLoaded = true;

    var ROOT_ID = 'shokohome-root';
    var SEASONS = ['Winter', 'Spring', 'Summer', 'Fall'];
    var state = {
        root: null,
        sectionsEl: null,
        loadToken: 0,
        viewToken: 0,
        home: null,
        view: { name: 'home' },
        heroTimer: null,
        heroIndex: 0,
        heroDots: [],
        seasons: null
    };

    var reduceMotion = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;

    // ------------------------------------------------------------------ API

    function apiClient() {
        return window.ApiClient || null;
    }

    function accessToken() {
        var ac = apiClient();
        return ac && typeof ac.accessToken === 'function' ? ac.accessToken() : null;
    }

    function serverId() {
        var ac = apiClient();
        return ac && typeof ac.serverId === 'function' ? ac.serverId() : '';
    }

    function apiUrl(path, params) {
        var ac = apiClient();
        if (!ac) {
            return null;
        }
        var query = {};
        var key;
        if (params) {
            for (key in params) {
                if (Object.prototype.hasOwnProperty.call(params, key) && params[key] != null && params[key] !== '') {
                    query[key] = params[key];
                }
            }
        }
        var token = accessToken();
        if (token) {
            // "ApiKey" is Jellyfin's current query-string credential; the legacy "api_key"
            // parameter is rejected on Jellyfin 12 servers with legacy authorization disabled.
            query.ApiKey = token;
        }
        return ac.getUrl(path, Object.keys(query).length ? query : undefined);
    }

    function apiGet(path) {
        var ac = apiClient();
        if (!ac) {
            return Promise.reject(new Error('Not signed in'));
        }
        var url = ac.getUrl(path);
        if (typeof ac.getJSON === 'function') {
            return ac.getJSON(url);
        }
        return fetch(url, { credentials: 'same-origin', headers: { Accept: 'application/json' } }).then(function (res) {
            if (!res.ok) {
                var err = new Error('HTTP ' + res.status);
                err.status = res.status;
                throw err;
            }
            return res.json();
        });
    }

    function statusOf(err) {
        if (!err) {
            return 0;
        }
        return err.status || err.statusCode || (err.response && err.response.status) || (err.xhr && err.xhr.status) || 0;
    }

    // ------------------------------------------------------------------ DOM helpers

    function h(tag, props) {
        var el = document.createElement(tag);
        var key;
        if (props) {
            for (key in props) {
                if (!Object.prototype.hasOwnProperty.call(props, key)) {
                    continue;
                }
                var value = props[key];
                if (value == null || value === false) {
                    continue;
                }
                if (key === 'class') {
                    el.className = value;
                } else if (key === 'text') {
                    el.textContent = value;
                } else if (key === 'dataset') {
                    for (var d in value) {
                        if (Object.prototype.hasOwnProperty.call(value, d) && value[d] != null) {
                            el.dataset[d] = String(value[d]);
                        }
                    }
                } else if (key === 'style' && typeof value === 'object') {
                    for (var s in value) {
                        if (Object.prototype.hasOwnProperty.call(value, s)) {
                            el.style[s] = value[s];
                        }
                    }
                } else if (key.indexOf('on') === 0 && typeof value === 'function') {
                    el.addEventListener(key.slice(2).toLowerCase(), value);
                } else if (value === true) {
                    el.setAttribute(key, '');
                } else {
                    el.setAttribute(key, String(value));
                }
            }
        }
        for (var i = 2; i < arguments.length; i++) {
            append(el, arguments[i]);
        }
        return el;
    }

    function append(parent, child) {
        if (child == null || child === false) {
            return;
        }
        if (Array.isArray(child)) {
            child.forEach(function (c) { append(parent, c); });
            return;
        }
        parent.appendChild(child instanceof Node ? child : document.createTextNode(String(child)));
    }

    function icon(name) {
        var ns = 'http://www.w3.org/2000/svg';
        var svg = document.createElementNS(ns, 'svg');
        svg.setAttribute('viewBox', '0 0 24 24');
        svg.setAttribute('aria-hidden', 'true');
        svg.setAttribute('class', 'shokohome-icon');
        var path = document.createElementNS(ns, 'path');
        path.setAttribute('fill', 'currentColor');
        var d = {
            play: 'M8 5v14l11-7z',
            left: 'M15.4 7.4 14 6l-6 6 6 6 1.4-1.4L10.8 12z',
            right: 'M8.6 16.6 10 18l6-6-6-6-1.4 1.4 4.6 4.6z',
            back: 'M20 11H7.8l5.6-5.6L12 4l-8 8 8 8 1.4-1.4L7.8 13H20z',
            refresh: 'M17.65 6.35A8 8 0 1 0 19.73 14h-2.08A6 6 0 1 1 12 6c1.66 0 3.14.69 4.22 1.78L13 11h7V4z',
            close: 'M19 6.4 17.6 5 12 10.6 6.4 5 5 6.4 10.6 12 5 17.6 6.4 19 12 13.4 17.6 19 19 17.6 13.4 12z'
        };
        path.setAttribute('d', d[name] || d.play);
        svg.appendChild(path);
        return svg;
    }

    function initials(title) {
        if (!title) {
            return '?';
        }
        var parts = String(title).trim().split(/\s+/).filter(Boolean);
        if (!parts.length) {
            return '?';
        }
        var text = parts.length === 1 ? parts[0].slice(0, 2) : parts[0].charAt(0) + parts[1].charAt(0);
        return text.toUpperCase();
    }

    // ------------------------------------------------------------------ images

    function jellyfinImage(itemId, type, tag, maxWidth) {
        var params = { type: type, maxWidth: maxWidth, quality: 88 };
        if (tag) {
            params.tag = tag;
        }
        return apiUrl('Items/' + itemId + '/Images/' + type, params);
    }

    function cardImageUrl(card, mode) {
        if (card.ImageUrl) {
            return apiUrl(card.ImageUrl);
        }
        if (mode === 'poster') {
            if (card.ImageTag && card.ItemId) {
                return jellyfinImage(card.ItemId, 'Primary', card.ImageTag, 420);
            }
            if (card.SeriesImageTag && card.SeriesItemId) {
                return jellyfinImage(card.SeriesItemId, 'Primary', card.SeriesImageTag, 420);
            }
            if (card.BackdropTag && card.ItemId) {
                return jellyfinImage(card.ItemId, 'Backdrop', card.BackdropTag, 640);
            }
            return null;
        }
        if (card.ImageTag && card.ItemId) {
            return jellyfinImage(card.ItemId, 'Primary', card.ImageTag, 560);
        }
        if (card.BackdropTag && card.ItemId) {
            return jellyfinImage(card.ItemId, 'Backdrop', card.BackdropTag, 760);
        }
        if (card.SeriesImageTag && card.SeriesItemId) {
            return jellyfinImage(card.SeriesItemId, 'Primary', card.SeriesImageTag, 420);
        }
        return null;
    }

    function heroImageUrl(hero) {
        if (hero.BackdropTag && hero.ItemId) {
            return jellyfinImage(hero.ItemId, 'Backdrop', hero.BackdropTag, 1800);
        }
        if (hero.ImageTag && hero.ItemId) {
            return jellyfinImage(hero.ItemId, 'Primary', hero.ImageTag, 1400);
        }
        if (hero.ImageUrl) {
            return apiUrl(hero.ImageUrl);
        }
        return null;
    }

    function createImage(url, alt) {
        var img = document.createElement('img');
        img.loading = 'lazy';
        img.decoding = 'async';
        img.alt = alt || '';
        img.addEventListener('error', function () {
            img.classList.add('shokohome-img-failed');
        });
        if (url) {
            img.src = url;
        } else {
            img.classList.add('shokohome-img-failed');
        }
        return img;
    }

    // ------------------------------------------------------------------ formatting

    var fmtDate = new Intl.DateTimeFormat(undefined, { month: 'short', day: 'numeric' });
    var fmtDateTime = new Intl.DateTimeFormat(undefined, { weekday: 'short', month: 'short', day: 'numeric', hour: '2-digit', minute: '2-digit' });
    var fmtTime = new Intl.DateTimeFormat(undefined, { hour: '2-digit', minute: '2-digit' });
    var fmtDay = new Intl.DateTimeFormat(undefined, { weekday: 'long', month: 'long', day: 'numeric' });

    function dateOnlyToLocal(value) {
        var m = /^(\d{4})-(\d{2})-(\d{2})/.exec(value || '');
        if (!m) {
            return null;
        }
        return new Date(Number(m[1]), Number(m[2]) - 1, Number(m[3]));
    }

    function airLabel(card) {
        if (card.AirDate) {
            return fmtDateTime.format(new Date(card.AirDate));
        }
        if (card.AirDateOnly) {
            var d = dateOnlyToLocal(card.AirDateOnly);
            return d ? fmtDate.format(d) : null;
        }
        return null;
    }

    function countdownText(atMs, nowMs) {
        var diff = atMs - nowMs;
        if (diff <= 0) {
            return Math.abs(diff) <= 3 * 3600 * 1000 ? 'Airing now' : 'Aired';
        }
        var minutes = Math.floor(diff / 60000);
        if (minutes < 1) {
            return 'in <1m';
        }
        if (minutes < 60) {
            return 'in ' + minutes + 'm';
        }
        var hours = Math.floor(minutes / 60);
        var mins = minutes % 60;
        if (hours < 24) {
            return 'in ' + hours + 'h' + (mins ? ' ' + mins + 'm' : '');
        }
        var days = Math.floor(hours / 24);
        var rest = hours % 24;
        return 'in ' + days + 'd' + (rest ? ' ' + rest + 'h' : '');
    }

    function tickCountdowns() {
        if (!state.root) {
            return;
        }
        var now = Date.now();
        var nodes = state.root.querySelectorAll('[data-countdown]');
        for (var i = 0; i < nodes.length; i++) {
            var el = nodes[i];
            var at = Number(el.getAttribute('data-countdown'));
            if (!isFinite(at)) {
                continue;
            }
            var text = countdownText(at, now);
            if (el.textContent !== text) {
                el.textContent = text;
            }
        }
    }

    // ------------------------------------------------------------------ navigation / actions

    function openDetails(itemId) {
        if (!itemId) {
            return;
        }
        if (window.Emby && window.Emby.Page && typeof window.Emby.Page.showItem === 'function') {
            window.Emby.Page.showItem(itemId);
        } else {
            window.location.hash = '#/details?id=' + encodeURIComponent(itemId);
        }
    }

    function activateCard(card) {
        if (card.ItemId) {
            openDetails(card.ItemId);
        } else {
            openExternalDetails(card);
        }
    }

    function makeItemsContainer(extraClass) {
        var el;
        try {
            el = document.createElement('div', 'emby-itemscontainer');
        } catch (e) {
            el = null;
        }
        if (!el || !el.classList || !el.classList.contains('itemsContainer')) {
            el = document.createElement('div');
        }
        el.classList.add('itemsContainer');
        if (extraClass) {
            // classList.add rejects tokens containing spaces, so split multi-class strings.
            extraClass.split(/\s+/).filter(Boolean).forEach(function (name) { el.classList.add(name); });
        }
        return el;
    }

    function actionButton(card, label, extraClass) {
        var btn = h('button', {
            type: 'button',
            class: 'itemAction shokohome-play ' + (extraClass || ''),
            'aria-label': label,
            dataset: {
                action: card.PlaybackAction || 'play',
                id: card.ItemId,
                serverid: serverId(),
                type: card.ItemType || 'Episode',
                mediatype: card.MediaType || 'Video',
                isfolder: 'false',
                positionticks: card.PlaybackPositionTicks || 0
            }
        });
        btn.appendChild(icon('play'));
        return btn;
    }

    // Fallback when Jellyfin's native click routing is unavailable: the click bubbles up to
    // the root and opens the native details page, where the Play/Resume button works.
    if (!window.__shokohomeFallbackBound) {
        window.__shokohomeFallbackBound = true;
        document.addEventListener('click', function (e) {
            var target = e.target && e.target.closest ? e.target.closest('.shokohome-root .itemAction[data-action]') : null;
            if (!target || e.defaultPrevented) {
                return;
            }
            var id = target.getAttribute('data-id');
            if (id) {
                window.setTimeout(function () {
                    if (!document.querySelector('.videoOsdPage, .videoPlayerContainer, .mediaPlayerContainer, #videoOsdPage')) {
                        openDetails(id);
                    }
                }, 350);
            }
        }, false);
    }

    // ------------------------------------------------------------------ cards

    function progressPercent(card) {
        if (card.PlayedPercentage != null) {
            return Number(card.PlayedPercentage);
        }
        if (card.PlaybackPositionTicks && card.RunTimeTicks) {
            return (Number(card.PlaybackPositionTicks) / Number(card.RunTimeTicks)) * 100;
        }
        return null;
    }

    function airRow(card) {
        var label = airLabel(card);
        var ep = card.EpisodeNumber != null ? 'Ep ' + card.EpisodeNumber : null;
        if (!label && !ep) {
            return null;
        }
        var row = h('div', { class: 'shokohome-air' });
        if (ep) {
            row.appendChild(h('span', { class: 'shokohome-air-ep', text: ep }));
        }
        if (label) {
            row.appendChild(h('span', { class: 'shokohome-air-date', text: label }));
        }
        if (card.AirDate) {
            var at = new Date(card.AirDate).getTime();
            row.appendChild(h('span', { class: 'shokohome-air-countdown', 'data-countdown': String(at), text: countdownText(at, Date.now()) }));
        }
        return row;
    }

    function createCard(card, mode) {
        var imgUrl = cardImageUrl(card, mode);
        var media = h('div', { class: 'shokohome-card-media' + (imgUrl ? '' : ' no-image') });
        if (imgUrl) {
            media.appendChild(createImage(imgUrl, ''));
        } else {
            media.appendChild(h('div', { class: 'shokohome-fallback', text: initials(card.Title) }));
        }
        media.appendChild(h('div', { class: 'shokohome-card-shade' }));
        if (card.Badge) {
            media.appendChild(h('span', { class: 'shokohome-badge', text: card.Badge }));
        }
        if (card.PlaybackAction && card.IsPlayable && card.ItemId) {
            media.appendChild(actionButton(card, card.PlaybackAction === 'resume' ? 'Resume' : 'Play', 'shokohome-card-play'));
        }
        var pct = progressPercent(card);
        if (pct != null && pct > 0) {
            var width = Math.max(2, Math.min(100, pct));
            media.appendChild(h('div', { class: 'shokohome-progress' }, h('div', { class: 'shokohome-progress-fill', style: { width: width + '%' } })));
        }

        var body = h('div', { class: 'shokohome-card-body' });
        body.appendChild(h('div', { class: 'shokohome-card-title', text: card.Title || '' }));
        var meta = [];
        if (card.Subtitle) {
            meta.push(card.Subtitle);
        }
        if (card.EpisodeTitle && mode === 'landscape') {
            meta.push(card.EpisodeTitle);
        }
        if (meta.length) {
            body.appendChild(h('div', { class: 'shokohome-card-meta', text: meta.join(' \u00b7 ') }));
        }
        var air = airRow(card);
        if (air) {
            body.appendChild(air);
        }
        if (card.Note) {
            body.appendChild(h('div', { class: 'shokohome-card-note', text: card.Note }));
        }

        var el = h('article', {
            class: 'shokohome-card shokohome-card--' + mode + (card.InLibrary === false ? ' is-external' : ''),
            role: 'button',
            tabindex: '0',
            'aria-label': card.Title || 'Anime',
            dataset: { key: card.Key || '' }
        }, media, body);

        el.addEventListener('click', function (e) {
            if (e.target && e.target.closest && e.target.closest('.itemAction')) {
                return;
            }
            activateCard(card);
        });
        el.addEventListener('keydown', function (e) {
            if (e.key === 'Enter' || e.key === ' ') {
                if (e.target && e.target.closest && e.target.closest('.itemAction')) {
                    return;
                }
                e.preventDefault();
                activateCard(card);
            }
        });
        return el;
    }

    function skeletonRow(mode) {
        var row = h('div', { class: 'shokohome-skeleton-row shokohome-row--' + mode, 'aria-hidden': 'true' });
        for (var i = 0; i < 8; i++) {
            row.appendChild(h('div', { class: 'shokohome-skeleton-card' },
                h('div', { class: 'shokohome-skeleton shokohome-skeleton-media' }),
                h('div', { class: 'shokohome-skeleton shokohome-skeleton-line' }),
                h('div', { class: 'shokohome-skeleton shokohome-skeleton-line shokohome-skeleton-line--short' })));
        }
        return row;
    }

    function scrollRow(row, direction) {
        var amount = Math.max(240, row.clientWidth * 0.8) * direction;
        if (typeof row.scrollBy === 'function') {
            row.scrollBy({ left: amount, behavior: reduceMotion ? 'auto' : 'smooth' });
        } else {
            row.scrollLeft += amount;
        }
    }

    function buildRow(cards, mode) {
        var wrap = h('div', { class: 'shokohome-row-wrap' });
        var row = makeItemsContainer('shokohome-row shokohome-row--' + mode);
        cards.forEach(function (c) { row.appendChild(createCard(c, mode)); });
        var prev = h('button', { type: 'button', class: 'shokohome-row-nav shokohome-row-nav--prev', 'aria-label': 'Scroll left', onclick: function () { scrollRow(row, -1); } }, icon('left'));
        var next = h('button', { type: 'button', class: 'shokohome-row-nav shokohome-row-nav--next', 'aria-label': 'Scroll right', onclick: function () { scrollRow(row, 1); } }, icon('right'));
        append(wrap, [prev, row, next]);
        return wrap;
    }

    // ------------------------------------------------------------------ external details modal

    function openExternalDetails(card) {
        if (!state.root) {
            return;
        }
        var titleId = 'shokohome-modal-title';
        var closeBtn = h('button', { type: 'button', class: 'shokohome-modal-close', 'aria-label': 'Close' }, icon('close'));
        var modal = h('div', { class: 'shokohome-modal', role: 'dialog', 'aria-modal': 'true', 'aria-labelledby': titleId });
        var imgUrl = card.ImageUrl
            ? apiUrl(card.ImageUrl)
            : (card.SeriesImageTag && card.SeriesItemId ? jellyfinImage(card.SeriesItemId, 'Primary', card.SeriesImageTag, 600) : null);
        var art = h('div', { class: 'shokohome-modal-art' + (imgUrl ? '' : ' no-image') });
        if (imgUrl) {
            art.appendChild(createImage(imgUrl, ''));
        } else {
            art.appendChild(h('div', { class: 'shokohome-fallback', text: initials(card.Title) }));
        }

        var info = h('div', { class: 'shokohome-modal-info' });
        info.appendChild(h('h3', { class: 'shokohome-modal-title', id: titleId, text: card.Title || '' }));
        var meta = [];
        if (card.Subtitle) {
            meta.push(card.Subtitle);
        }
        if (card.TotalEpisodes != null) {
            meta.push(card.TotalEpisodes + ' episodes');
        }
        if (card.Tags && card.Tags.length) {
            meta.push(card.Tags.slice(0, 4).join(', '));
        }
        if (meta.length) {
            info.appendChild(h('div', { class: 'shokohome-modal-meta', text: meta.join(' \u00b7 ') }));
        }
        var air = airRow(card);
        if (air) {
            info.appendChild(air);
        }
        if (card.Note) {
            info.appendChild(h('div', { class: 'shokohome-card-note', text: card.Note }));
        }
        if (card.Overview) {
            info.appendChild(h('p', { class: 'shokohome-modal-overview', text: card.Overview }));
        } else {
            info.appendChild(h('p', { class: 'shokohome-modal-overview shokohome-muted', text: 'No synopsis is available for this anime yet.' }));
        }
        info.appendChild(h('p', { class: 'shokohome-modal-hint', text: 'Not in your library yet. Ask your administrator to add it if you want to watch it here.' }));

        var backdrop = h('div', { class: 'shokohome-modal-backdrop' });
        var dialog = h('div', { class: 'shokohome-modal-dialog' }, art, info, closeBtn);
        modal.appendChild(backdrop);
        modal.appendChild(dialog);

        function close() {
            document.removeEventListener('keydown', onKey);
            modal.remove();
        }
        function onKey(e) {
            if (e.key === 'Escape') {
                close();
            }
        }
        backdrop.addEventListener('click', close);
        closeBtn.addEventListener('click', close);
        document.addEventListener('keydown', onKey);
        state.root.appendChild(modal);
        closeBtn.focus();
    }

    // ------------------------------------------------------------------ hero

    function stopHeroTimer() {
        if (state.heroTimer) {
            window.clearInterval(state.heroTimer);
            state.heroTimer = null;
        }
    }

    function renderHero(heroEl, hero) {
        var bg = heroImageUrl(hero);
        heroEl.replaceChildren();
        var bgWrap = h('div', { class: 'shokohome-hero-bg' + (bg ? '' : ' no-image') });
        if (bg) {
            bgWrap.appendChild(createImage(bg, ''));
        } else {
            bgWrap.appendChild(h('div', { class: 'shokohome-fallback', text: initials(hero.Title) }));
        }
        bgWrap.appendChild(h('div', { class: 'shokohome-hero-gradient' }));
        heroEl.appendChild(bgWrap);

        var content = h('div', { class: 'shokohome-hero-content' });
        content.appendChild(h('div', { class: 'shokohome-hero-eyebrow', text: 'Featured anime' }));
        content.appendChild(h('h1', { class: 'shokohome-hero-title', text: hero.Title || '' }));
        var meta = [];
        if (hero.ProductionYear) {
            meta.push(String(hero.ProductionYear));
        }
        if (hero.CommunityRating) {
            meta.push('\u2605 ' + Number(hero.CommunityRating).toFixed(1));
        }
        if (hero.Subtitle) {
            meta.push(hero.Subtitle);
        }
        if (meta.length) {
            content.appendChild(h('div', { class: 'shokohome-hero-meta', text: meta.join('  \u00b7  ') }));
        }
        if (hero.Overview) {
            content.appendChild(h('p', { class: 'shokohome-hero-overview', text: hero.Overview }));
        }

        var actions = makeItemsContainer('shokohome-hero-actions');
        if (hero.PlayItemId && hero.PlayAction) {
            var play = actionButton({
                PlaybackAction: hero.PlayAction,
                ItemId: hero.PlayItemId,
                ItemType: 'Episode',
                MediaType: 'Video',
                PlaybackPositionTicks: hero.PlaybackPositionTicks || 0
            }, hero.PlayLabel || 'Play', 'shokohome-hero-btn shokohome-hero-btn--primary');
            play.appendChild(h('span', { text: hero.PlayLabel || 'Play' }));
            actions.appendChild(play);
        }
        if (hero.DetailsItemId) {
            var more = h('button', { type: 'button', class: 'shokohome-hero-btn shokohome-hero-btn--ghost', onclick: function () { openDetails(hero.DetailsItemId); } });
            more.appendChild(h('span', { text: 'More information' }));
            actions.appendChild(more);
        }
        content.appendChild(actions);
        heroEl.appendChild(content);
    }

    function renderHeroes(slot, heroes) {
        stopHeroTimer();
        state.heroIndex = 0;
        state.heroDots = [];
        if (!heroes || !heroes.length) {
            return;
        }

        var heroEl = h('section', { class: 'shokohome-hero', 'aria-roledescription': 'carousel', 'aria-label': 'Featured anime' });
        slot.appendChild(heroEl);

        var dots = null;
        var restart = function () {};
        var show = function (index) {
            state.heroIndex = index;
            renderHero(heroEl, heroes[index]);
            if (dots) {
                for (var i = 0; i < state.heroDots.length; i++) {
                    state.heroDots[i].classList.toggle('is-active', i === index);
                    state.heroDots[i].setAttribute('aria-current', i === index ? 'true' : 'false');
                }
            }
        };

        if (heroes.length > 1) {
            dots = h('div', { class: 'shokohome-hero-dots' });
            heroes.forEach(function (hero, index) {
                var dot = h('button', {
                    type: 'button',
                    class: 'shokohome-hero-dot' + (index === 0 ? ' is-active' : ''),
                    'aria-label': 'Show featured anime ' + (index + 1) + ': ' + (hero.Title || ''),
                    onclick: function () { show(index); restart(); }
                });
                state.heroDots.push(dot);
                dots.appendChild(dot);
            });
            heroEl.appendChild(dots);

            var advance = function () {
                if (!heroEl.isConnected) {
                    stopHeroTimer();
                    return;
                }
                if (document.hidden || heroEl.matches(':hover') || heroEl.contains(document.activeElement)) {
                    return;
                }
                show((state.heroIndex + 1) % heroes.length);
            };
            restart = function () {
                stopHeroTimer();
                if (reduceMotion) {
                    return;
                }
                state.heroTimer = window.setInterval(advance, 12000);
            };
            restart();
        }

        show(0);
    }

    // ------------------------------------------------------------------ sections

    function createSectionShell(desc) {
        var title = h('h2', { class: 'shokohome-section-title', text: desc.Title || '' });
        var sub = h('span', { class: 'shokohome-section-sub' });
        var titles = h('div', { class: 'shokohome-section-titles' }, title, sub);
        var moreSlot = h('div', { class: 'shokohome-section-more' });
        var header = h('div', { class: 'shokohome-section-head' }, titles, moreSlot);
        var body = h('div', { class: 'shokohome-section-body' }, skeletonRow(desc.DisplayMode));
        var el = h('section', { class: 'shokohome-section', dataset: { sectionId: desc.Id || '', mode: desc.DisplayMode || 'landscape' } }, header, body);
        return { el: el, desc: desc, title: title, sub: sub, moreSlot: moreSlot, body: body };
    }

    function noticeBox(kind, message, action) {
        var box = h('div', { class: 'shokohome-notice shokohome-notice--' + kind });
        box.appendChild(h('p', { class: 'shokohome-notice-text', text: message || '' }));
        if (action) {
            box.appendChild(action);
        }
        return box;
    }

    function retryButton(onClick) {
        return h('button', { type: 'button', class: 'shokohome-btn', onclick: onClick }, icon('refresh'), h('span', { text: 'Try again' }));
    }

    function viewMoreAction(viewMore) {
        if (!viewMore) {
            return null;
        }
        if (viewMore === 'schedule') {
            return { label: 'Open schedule', run: function () { openSchedule('week'); } };
        }
        if (viewMore === 'seasons') {
            return { label: 'Browse seasons', run: function () { openSeasons(); } };
        }
        if (viewMore.indexOf('seasons:') === 0) {
            var parts = viewMore.split(':');
            var year = Number(parts[1]);
            var season = parts[2];
            return { label: 'View season', run: function () { openSeasons(year, season); } };
        }
        return null;
    }

    function applySection(parts, result) {
        parts.title.textContent = (result && result.Title) || parts.desc.Title || '';
        parts.sub.textContent = (result && result.Subtitle) || '';
        parts.moreSlot.replaceChildren();
        parts.body.replaceChildren();

        var vm = viewMoreAction(result && result.ViewMore);
        if (vm) {
            parts.moreSlot.appendChild(h('button', { type: 'button', class: 'shokohome-link', onclick: vm.run, text: vm.label }));
        }

        var mode = (result && result.DisplayMode) || parts.desc.DisplayMode || 'landscape';

        if (!result || result.State === 'error') {
            parts.body.appendChild(noticeBox('error', (result && result.Message) || 'This section could not be loaded right now.', retryButton(function () { retrySection(parts); })));
            return;
        }
        if (result.State === 'unavailable') {
            parts.body.appendChild(noticeBox('unavailable', result.Message || 'This section is currently unavailable.'));
            if (vm) {
                parts.body.appendChild(h('div', { class: 'shokohome-notice-actions' }, h('button', { type: 'button', class: 'shokohome-btn', onclick: vm.run, text: vm.label })));
            }
            return;
        }
        if (result.State === 'empty' || !result.Items || !result.Items.length) {
            parts.body.appendChild(h('div', { class: 'shokohome-empty', text: 'Nothing to show here yet.' }));
            return;
        }
        parts.body.appendChild(buildRow(result.Items, mode));
    }

    function retrySection(parts) {
        parts.body.replaceChildren(skeletonRow(parts.desc.DisplayMode));
        loadSection(parts, state.loadToken);
    }

    function loadSection(parts, token) {
        return apiGet('Shokohome/Home/Sections/' + encodeURIComponent(parts.desc.Id)).then(function (result) {
            if (token !== state.loadToken || !parts.el.isConnected) {
                return;
            }
            try {
                applySection(parts, result);
            } catch (renderError) {
                // A malformed or unexpected result must never leave a section stuck on its skeleton.
                console.error('shokohome: failed to render section "' + parts.desc.Id + '"', renderError);
                parts.body.replaceChildren();
                parts.body.appendChild(noticeBox('error', 'This section could not be displayed.', retryButton(function () { retrySection(parts); })));
            }
        }, function (err) {
            if (token !== state.loadToken || !parts.el.isConnected) {
                return;
            }
            if (statusOf(err) === 404) {
                parts.el.remove();
                return;
            }
            applySection(parts, { State: 'error', Message: 'This section could not be loaded right now.', Title: parts.desc.Title });
        });
    }

    function renderFatal(shell, err) {
        shell.replaceChildren(noticeBox('error',
            statusOf(err) === 401 ? 'Your session has expired. Reload the page and sign in again.' : 'shokohome could not reach the Jellyfin server. Reload the page to try again.',
            h('button', { type: 'button', class: 'shokohome-btn', onclick: function () { loadHome(); }, text: 'Reload' })));
    }

    function loadHome() {
        var root = state.root;
        if (!root) {
            return Promise.resolve();
        }
        stopHeroTimer();
        state.view = { name: 'home' };
        var token = ++state.loadToken;
        state.home = null;

        var heroSlot = h('div', { class: 'shokohome-hero-slot' }, h('div', { class: 'shokohome-hero shokohome-hero--skeleton', 'aria-hidden': 'true' }));
        var sectionsSlot = h('div', { class: 'shokohome-sections' });
        var shell = h('div', { class: 'shokohome-home' }, heroSlot, sectionsSlot);
        root.replaceChildren(shell);
        root.classList.add('is-loading');

        return apiGet('Shokohome/Home').then(function (home) {
            if (token !== state.loadToken) {
                return;
            }
            if (!home || !home.HomepageEnabled) {
                unmount(true);
                return;
            }
            state.home = home;
            heroSlot.replaceChildren();
            renderHeroes(heroSlot, home.Heroes || []);

            if (!home.Sections || !home.Sections.length) {
                sectionsSlot.appendChild(h('div', { class: 'shokohome-empty shokohome-empty--page', text: 'No homepage sections are enabled. An administrator can turn sections on in the shokohome settings.' }));
                root.classList.remove('is-loading');
                return;
            }

            var parts = home.Sections.map(function (desc) {
                var p = createSectionShell(desc);
                sectionsSlot.appendChild(p.el);
                return p;
            });
            root.classList.remove('is-loading');
            Promise.allSettled(parts.map(function (p) { return loadSection(p, token); }));
        }).catch(function (err) {
            if (token !== state.loadToken) {
                return;
            }
            root.classList.remove('is-loading');
            renderFatal(shell, err);
        });
    }

    // ------------------------------------------------------------------ seasonal view

    function viewHeader(title, subtitle, onBack) {
        var back = h('button', { type: 'button', class: 'shokohome-back', onclick: onBack, 'aria-label': 'Back to home' }, icon('back'), h('span', { text: 'Home' }));
        var titles = h('div', { class: 'shokohome-view-titles' }, h('h1', { class: 'shokohome-view-title', text: title }), subtitle ? h('p', { class: 'shokohome-view-sub', text: subtitle }) : null);
        return h('div', { class: 'shokohome-view-head' }, h('div', { class: 'shokohome-view-head-row' }, back, titles));
    }

    function openView(builder) {
        if (!state.root) {
            return;
        }
        stopHeroTimer();
        var token = ++state.viewToken;
        var container = h('div', { class: 'shokohome-view' });
        state.root.replaceChildren(container);
        state.root.classList.remove('is-loading');
        builder(container, token);
    }

    function goHome() {
        state.viewToken++;
        loadHome();
    }

    function openSeasons(year, season) {
        state.view = { name: 'seasons' };
        openView(function (container, token) {
            var detailSlot = h('div', { class: 'shokohome-season-detail' });
            var yearSelect = h('select', { class: 'shokohome-select', 'aria-label': 'Year' });
            var seasonSelect = h('select', { class: 'shokohome-select', 'aria-label': 'Season' });
            SEASONS.forEach(function (s) {
                seasonSelect.appendChild(h('option', { value: s, text: s }));
            });

            var chipSlot = h('div', { class: 'shokohome-season-chips' });
            var current = { year: Number(year) || null, season: season || null };

            function updateChips() {
                if (!chipSlot) {
                    return;
                }
                var chips = chipSlot.querySelectorAll('.shokohome-chip');
                for (var i = 0; i < chips.length; i++) {
                    var chip = chips[i];
                    var active = Number(chip.getAttribute('data-year')) === current.year && chip.getAttribute('data-season') === current.season;
                    chip.classList.toggle('is-active', active);
                    chip.setAttribute('aria-pressed', active ? 'true' : 'false');
                }
            }

            function load(yearValue, seasonValue) {
                if (!yearValue || !seasonValue) {
                    return;
                }
                current.year = yearValue;
                current.season = seasonValue;
                yearSelect.value = String(yearValue);
                seasonSelect.value = seasonValue;
                updateChips();
                detailSlot.replaceChildren(skeletonRow('poster'));
                var detailToken = state.viewToken;
                apiGet('Shokohome/Catalog/Seasons/' + yearValue + '/' + encodeURIComponent(seasonValue)).then(function (detail) {
                    if (detailToken !== state.viewToken || !detailSlot.isConnected) {
                        return;
                    }
                    renderSeasonDetail(detailSlot, detail);
                }, function (err) {
                    if (detailToken !== state.viewToken || !detailSlot.isConnected) {
                        return;
                    }
                    detailSlot.replaceChildren(noticeBox('unavailable',
                        statusOf(err) === 503 ? 'Seasonal data needs Shoko. It is not configured or cannot be reached right now.' : 'This season could not be loaded right now.',
                        retryButton(function () { load(current.year, current.season); })));
                });
            }

            var controls = h('div', { class: 'shokohome-view-controls' },
                h('label', { class: 'shokohome-field' }, h('span', { text: 'Year' }), yearSelect),
                h('label', { class: 'shokohome-field' }, h('span', { text: 'Season' }), seasonSelect));
            container.appendChild(viewHeader('Seasonal Anime', 'Browse anime by season. Data comes from Shoko; entries not in your library open a short info card.', goHome));
            container.appendChild(controls);
            container.appendChild(chipSlot);
            container.appendChild(detailSlot);

            yearSelect.addEventListener('change', function () {
                var targetYear = Number(yearSelect.value);
                var targetSeason = seasonSelect.value;
                var found = null;
                if (state.seasons && state.seasons.length) {
                    var sameYear = state.seasons.filter(function (s) { return s.Year === targetYear; });
                    found = sameYear.filter(function (s) { return s.Season === targetSeason; })[0] || sameYear[0] || null;
                }
                load(targetYear, found ? found.Season : targetSeason);
            });
            seasonSelect.addEventListener('change', function () { load(Number(yearSelect.value), seasonSelect.value); });

            apiGet('Shokohome/Catalog/Seasons').then(function (data) {
                if (token !== state.viewToken || !container.isConnected) {
                    return;
                }
                state.seasons = data.Seasons || [];
                var years = [];
                state.seasons.forEach(function (s) {
                    if (years.indexOf(s.Year) === -1) {
                        years.push(s.Year);
                    }
                });
                years.sort(function (a, b) { return b - a; });
                var currentParts = String(data.CurrentSeason || '').split(' ');
                var defaultYear = Number(currentParts[1]) || years[0] || new Date().getFullYear();
                var defaultSeason = currentParts[0] || 'Winter';
                if (years.indexOf(defaultYear) === -1) {
                    years.unshift(defaultYear);
                }
                years.forEach(function (y) { yearSelect.appendChild(h('option', { value: String(y), text: String(y) })); });

                chipSlot.replaceChildren();
                state.seasons.slice().sort(function (a, b) {
                    return (b.Year * 4 + SEASONS.indexOf(b.Season)) - (a.Year * 4 + SEASONS.indexOf(a.Season));
                }).forEach(function (s) {
                    var chip = h('button', {
                        type: 'button',
                        class: 'shokohome-chip',
                        'aria-pressed': 'false',
                        title: s.Season + ' ' + s.Year + ' \u00b7 ' + s.Count + ' anime' + (s.IsCurrent ? ' \u00b7 current' : ''),
                        dataset: { year: s.Year, season: s.Season }
                    }, h('span', { text: s.Season + ' ' + s.Year }), h('span', { class: 'shokohome-chip-count', text: String(s.Count) }));
                    chip.addEventListener('click', function () { load(s.Year, s.Season); });
                    chipSlot.appendChild(chip);
                });
                load(Number(year) || defaultYear, season || defaultSeason);
            }, function (err) {
                if (token !== state.viewToken || !container.isConnected) {
                    return;
                }
                yearSelect.appendChild(h('option', { value: String(new Date().getFullYear()), text: String(new Date().getFullYear()) }));
                chipSlot.replaceChildren(noticeBox('unavailable',
                    statusOf(err) === 503 ? 'Seasonal data needs Shoko. It is not configured or cannot be reached right now.' : 'Seasons could not be loaded right now.',
                    retryButton(function () { openSeasons(year, season); })));
            });
        });
    }

    function renderSeasonDetail(slot, detail) {
        slot.replaceChildren();
        var items = (detail && detail.Items) || [];
        if (!items.length) {
            slot.appendChild(h('div', { class: 'shokohome-empty', text: 'No anime are listed for this season.' }));
            return;
        }
        var grid = makeItemsContainer('shokohome-season-grid');
        items.forEach(function (item) {
            grid.appendChild(createSeasonItem(item));
        });
        slot.appendChild(h('div', { class: 'shokohome-season-summary', text: detail.Season + ' ' + detail.Year + ' \u00b7 ' + items.length + ' anime' + (detail.IsCurrent ? ' \u00b7 airing now' : '') }));
        slot.appendChild(grid);
    }

    function createSeasonItem(item) {
        var cardLike = {
            Title: item.Title,
            Subtitle: (item.Studios && item.Studios.length ? item.Studios[0] : item.Type) || null,
            ItemId: item.ItemId || null,
            ImageTag: item.ImageTag || null,
            ImageUrl: item.PosterUrl || null,
            InLibrary: !!item.InLibrary,
            Badge: item.Type || null,
            Note: null,
            Overview: item.Overview || null,
            Tags: item.Tags || [],
            TotalEpisodes: item.EpisodeCount,
            EpisodeNumber: item.NextEpisodeNumber != null ? item.NextEpisodeNumber : null,
            AirDate: item.NextAirDate || null,
            AirDateOnly: item.NextAirDateOnly || null,
            IsDateOnly: !!item.IsDateOnly
        };
        var el = h('article', {
            class: 'shokohome-card shokohome-card--season' + (item.InLibrary ? '' : ' is-external'),
            role: 'button',
            tabindex: '0',
            'aria-label': item.Title
        });
        var imgUrl = item.PosterUrl ? apiUrl(item.PosterUrl) : (item.ImageTag && item.ItemId ? jellyfinImage(item.ItemId, 'Primary', item.ImageTag, 420) : null);
        var media = h('div', { class: 'shokohome-card-media' + (imgUrl ? '' : ' no-image') });
        if (imgUrl) {
            media.appendChild(createImage(imgUrl, ''));
        } else {
            media.appendChild(h('div', { class: 'shokohome-fallback', text: initials(item.Title) }));
        }
        media.appendChild(h('div', { class: 'shokohome-card-shade' }));
        if (item.Type) {
            media.appendChild(h('span', { class: 'shokohome-badge', text: item.Type }));
        }
        if (item.InLibrary) {
            media.appendChild(h('span', { class: 'shokohome-badge shokohome-badge--library', text: 'In library' }));
        }
        el.appendChild(media);

        var body = h('div', { class: 'shokohome-card-body' });
        body.appendChild(h('div', { class: 'shokohome-card-title', text: item.Title || '' }));
        var meta = [];
        if (item.Studios && item.Studios.length) {
            meta.push(item.Studios[0]);
        }
        if (item.EpisodeCount != null) {
            meta.push(item.EpisodeCount + ' ep');
        }
        if (item.AiringStatus === 'Finished') {
            meta.push('Finished');
        } else if (item.AiringStatus === 'Upcoming') {
            meta.push('Upcoming');
        }
        if (meta.length) {
            body.appendChild(h('div', { class: 'shokohome-card-meta', text: meta.join(' \u00b7 ') }));
        }
        var air = airRow(cardLike);
        if (air) {
            body.appendChild(air);
        }
        if (item.Tags && item.Tags.length) {
            body.appendChild(h('div', { class: 'shokohome-card-tags' }, item.Tags.slice(0, 4).map(function (t) { return h('span', { class: 'shokohome-tag', text: t }); })));
        }
        el.appendChild(body);

        function activate() {
            if (item.ItemId) {
                openDetails(item.ItemId);
            } else {
                openExternalDetails(cardLike);
            }
        }
        el.addEventListener('click', activate);
        el.addEventListener('keydown', function (e) {
            if (e.key === 'Enter' || e.key === ' ') {
                e.preventDefault();
                activate();
            }
        });
        return el;
    }

    // ------------------------------------------------------------------ schedule view

    function pad2(n) {
        return (n < 10 ? '0' : '') + n;
    }

    function offsetIso(date) {
        var off = -date.getTimezoneOffset();
        var sign = off >= 0 ? '+' : '-';
        var abs = Math.abs(off);
        return date.getFullYear() + '-' + pad2(date.getMonth() + 1) + '-' + pad2(date.getDate())
            + 'T' + pad2(date.getHours()) + ':' + pad2(date.getMinutes()) + ':' + pad2(date.getSeconds())
            + sign + pad2(Math.floor(abs / 60)) + ':' + pad2(abs % 60);
    }

    function startOfDay(date) {
        return new Date(date.getFullYear(), date.getMonth(), date.getDate());
    }

    function addDays(date, days) {
        return new Date(date.getFullYear(), date.getMonth(), date.getDate() + days);
    }

    function dateKeyLocal(date) {
        return date.getFullYear() + '-' + pad2(date.getMonth() + 1) + '-' + pad2(date.getDate());
    }

    function mondayOf(date) {
        var d = startOfDay(date);
        var day = (d.getDay() + 6) % 7;
        return addDays(d, -day);
    }

    function openSchedule(mode) {
        state.view = { name: 'schedule' };
        openView(function (container, token) {
            var view = { mode: mode || 'week', anchor: startOfDay(new Date()) };
            var controlsSlot = h('div', { class: 'shokohome-schedule-controls' });
            var bodySlot = h('div', { class: 'shokohome-schedule-body' });
            var loadGeneration = 0;
            container.appendChild(viewHeader('Anime Schedule', 'Upcoming episodes airing now and in the near future. Times are shown in your local time zone.', goHome));
            container.appendChild(controlsSlot);
            container.appendChild(bodySlot);

            function renderControls() {
                controlsSlot.replaceChildren();
                var modes = [
                    { id: 'day', label: 'Day' },
                    { id: 'week', label: 'Week' },
                    { id: 'upcoming', label: 'Upcoming' }
                ];
                var tabs = h('div', { class: 'shokohome-segmented', role: 'tablist', 'aria-label': 'Schedule view' });
                modes.forEach(function (m) {
                    tabs.appendChild(h('button', {
                        type: 'button',
                        role: 'tab',
                        class: 'shokohome-segment' + (view.mode === m.id ? ' is-active' : ''),
                        'aria-selected': view.mode === m.id ? 'true' : 'false',
                        text: m.label,
                        onclick: function () { view.mode = m.id; renderControls(); loadData(); }
                    }));
                });
                controlsSlot.appendChild(tabs);

                if (view.mode !== 'upcoming') {
                    var step = view.mode === 'week' ? 7 : 1;
                    var nav = h('div', { class: 'shokohome-schedule-nav' },
                        h('button', { type: 'button', class: 'shokohome-icon-btn', 'aria-label': view.mode === 'week' ? 'Previous week' : 'Previous day', onclick: function () { view.anchor = addDays(view.anchor, -step); renderControls(); loadData(); } }, icon('left')),
                        h('button', { type: 'button', class: 'shokohome-btn shokohome-btn--quiet', text: 'Today', onclick: function () { view.anchor = startOfDay(new Date()); renderControls(); loadData(); } }),
                        h('button', { type: 'button', class: 'shokohome-icon-btn', 'aria-label': view.mode === 'week' ? 'Next week' : 'Next day', onclick: function () { view.anchor = addDays(view.anchor, step); renderControls(); loadData(); } }, icon('right')));
                    controlsSlot.appendChild(nav);
                }
                controlsSlot.appendChild(h('button', { type: 'button', class: 'shokohome-link', text: 'Browse seasons instead', onclick: function () { openSeasons(); } }));
            }

            function loadData() {
                bodySlot.replaceChildren(skeletonRow('landscape'));
                var from;
                var to;
                if (view.mode === 'day') {
                    from = view.anchor;
                    to = addDays(view.anchor, 1);
                } else if (view.mode === 'week') {
                    from = mondayOf(view.anchor);
                    to = addDays(from, 7);
                } else {
                    from = startOfDay(new Date());
                    to = addDays(from, 14);
                }
                var generation = ++loadGeneration;

                apiGet('Shokohome/Catalog/Schedule?from=' + encodeURIComponent(offsetIso(from)) + '&to=' + encodeURIComponent(offsetIso(to))).then(function (data) {
                    if (token !== state.viewToken || generation !== loadGeneration || !bodySlot.isConnected) {
                        return;
                    }
                    renderSchedule(bodySlot, data, view, from);
                }, function (err) {
                    if (token !== state.viewToken || generation !== loadGeneration || !bodySlot.isConnected) {
                        return;
                    }
                    bodySlot.replaceChildren(noticeBox('unavailable',
                        statusOf(err) === 503 ? 'The airing schedule needs Shoko. It is not configured or cannot be reached right now.' : 'The schedule could not be loaded right now.',
                        retryButton(loadData)));
                });
            }

            renderControls();
            loadData();
        });
    }

    function scheduleEntryRow(entry) {
        var timeText = entry.AiredAt ? fmtTime.format(new Date(entry.AiredAt)) : 'Date only';
        var imgUrl = entry.ItemId && entry.ImageTag ? jellyfinImage(entry.ItemId, 'Primary', entry.ImageTag, 200) : (entry.PosterUrl ? apiUrl(entry.PosterUrl) : null);
        var thumb = h('div', { class: 'shokohome-schedule-thumb' + (imgUrl ? '' : ' no-image') });
        if (imgUrl) {
            thumb.appendChild(createImage(imgUrl, ''));
        } else {
            thumb.appendChild(h('div', { class: 'shokohome-fallback', text: initials(entry.SeriesTitle) }));
        }
        var info = h('div', { class: 'shokohome-schedule-info' });
        var titleLine = h('div', { class: 'shokohome-schedule-title' }, h('span', { text: entry.SeriesTitle || 'Unknown anime' }));
        if (entry.EpisodeNumber != null) {
            titleLine.appendChild(h('span', { class: 'shokohome-schedule-ep', text: 'Ep ' + entry.EpisodeNumber }));
        }
        info.appendChild(titleLine);
        var subBits = [];
        if (entry.EpisodeTitle) {
            subBits.push(entry.EpisodeTitle);
        }
        if (entry.Channel) {
            subBits.push(entry.Channel);
        }
        if (entry.Source) {
            subBits.push(entry.Source);
        }
        if (subBits.length) {
            info.appendChild(h('div', { class: 'shokohome-schedule-sub', text: subBits.join(' \u00b7 ') }));
        }
        var badges = h('div', { class: 'shokohome-schedule-badges' });
        if (entry.InLibrary) {
            badges.appendChild(h('span', { class: 'shokohome-tag shokohome-tag--library', text: 'In library' }));
        }
        if (entry.IsDelayed) {
            badges.appendChild(h('span', { class: 'shokohome-tag', text: 'Delayed' }));
        }
        if (entry.IsEstimated) {
            badges.appendChild(h('span', { class: 'shokohome-tag', text: 'Estimated time' }));
        }
        if (entry.IsDateOnly) {
            badges.appendChild(h('span', { class: 'shokohome-tag', text: 'Date only \u00b7 time unknown' }));
        }
        if (entry.AiredAt) {
            var at = new Date(entry.AiredAt).getTime();
            badges.appendChild(h('span', { class: 'shokohome-tag shokohome-tag--countdown', 'data-countdown': String(at), text: countdownText(at, Date.now()) }));
        }
        if (badges.childNodes.length) {
            info.appendChild(badges);
        }
        var row = h('div', { class: 'shokohome-schedule-row' + (entry.InLibrary ? '' : ' is-external') }, h('div', { class: 'shokohome-schedule-time', text: timeText }), thumb, info);
        row.tabIndex = 0;
        row.setAttribute('role', 'button');
        row.setAttribute('aria-label', (entry.SeriesTitle || 'Anime') + (entry.EpisodeNumber != null ? ', episode ' + entry.EpisodeNumber : ''));

        function activate() {
            if (entry.ItemId) {
                openDetails(entry.ItemId);
            } else {
                openExternalDetails({
                    Title: entry.SeriesTitle,
                    Subtitle: entry.EpisodeNumber != null ? 'Episode ' + entry.EpisodeNumber : null,
                    Overview: entry.Overview,
                    Tags: entry.Tags,
                    ImageUrl: entry.PosterUrl,
                    Note: entry.IsDateOnly ? 'This is an AniDB air date. No broadcast or streaming time is known for it.' : null
                });
            }
        }
        row.addEventListener('click', activate);
        row.addEventListener('keydown', function (e) {
            if (e.key === 'Enter' || e.key === ' ') {
                e.preventDefault();
                activate();
            }
        });
        return row;
    }

    function renderSchedule(slot, data, view, from) {
        slot.replaceChildren();
        var items = (data && data.Items) || [];
        var groups = {};
        items.forEach(function (entry) {
            var date = entry.AiredAt ? startOfDay(new Date(entry.AiredAt)) : (entry.AirDateOnly ? dateOnlyToLocal(entry.AirDateOnly) : null);
            if (!date) {
                return;
            }
            var key = dateKeyLocal(date);
            if (!groups[key]) {
                groups[key] = { date: date, items: [] };
            }
            groups[key].items.push(entry);
        });

        var daysToShow = [];
        if (view.mode === 'week') {
            for (var i = 0; i < 7; i++) {
                daysToShow.push(addDays(from, i));
            }
        } else if (view.mode === 'day') {
            daysToShow.push(from);
        } else {
            Object.keys(groups).forEach(function (key) { daysToShow.push(groups[key].date); });
            daysToShow.sort(function (a, b) { return a - b; });
        }

        var todayKey = dateKeyLocal(new Date());
        daysToShow.forEach(function (day) {
            var key = dateKeyLocal(day);
            var group = groups[key];
            var entries = group ? group.items.slice() : [];
            entries.sort(function (a, b) {
                var am = a.AiredAt ? new Date(a.AiredAt).getTime() : Number.MAX_SAFE_INTEGER;
                var bm = b.AiredAt ? new Date(b.AiredAt).getTime() : Number.MAX_SAFE_INTEGER;
                if (am !== bm) {
                    return am - bm;
                }
                return String(a.SeriesTitle || '').localeCompare(String(b.SeriesTitle || ''));
            });
            var dayEl = h('section', { class: 'shokohome-day' + (key === todayKey ? ' is-today' : '') });
            dayEl.appendChild(h('h3', { class: 'shokohome-day-title', text: fmtDay.format(day) + (key === todayKey ? ' \u00b7 Today' : '') }));
            if (!entries.length) {
                dayEl.appendChild(h('div', { class: 'shokohome-empty shokohome-empty--small', text: 'No airings on this day.' }));
            } else {
                entries.forEach(function (entry) { dayEl.appendChild(scheduleEntryRow(entry)); });
            }
            slot.appendChild(dayEl);
        });
        if (!daysToShow.length) {
            slot.appendChild(h('div', { class: 'shokohome-empty', text: 'No airings are listed for this period.' }));
        }
    }

    // ------------------------------------------------------------------ mount / unmount

    function teardown() {
        stopHeroTimer();
        state.loadToken++;
        state.viewToken++;
    }

    function unmount(restoreSections) {
        teardown();
        var root = document.getElementById(ROOT_ID);
        if (root) {
            root.remove();
        }
        if (restoreSections && state.sectionsEl && state.sectionsEl.isConnected) {
            state.sectionsEl.style.display = '';
        }
        state.root = null;
        state.sectionsEl = null;
        state.home = null;
    }

    function mount(sectionsEl) {
        var existing = document.getElementById(ROOT_ID);
        if (existing) {
            existing.remove();
        }
        teardown();
        sectionsEl.style.display = 'none';
        var root = h('div', { id: ROOT_ID, class: 'shokohome-root' });
        sectionsEl.insertAdjacentElement('afterend', root);
        state.root = root;
        state.sectionsEl = sectionsEl;
        loadHome();
    }

    var scanScheduled = false;

    function scheduleScan() {
        if (scanScheduled) {
            return;
        }
        scanScheduled = true;
        // A short timeout instead of requestAnimationFrame: it also runs while the tab is in the
        // background and coalesces the burst of mutations Jellyfin produces while rendering.
        window.setTimeout(function () {
            scanScheduled = false;
            scan();
        }, 16);
    }

    function scan() {
        if (!apiClient()) {
            return;
        }
        var sectionsEl = document.querySelector('#homeTab > .sections');
        if (!sectionsEl) {
            var stale = document.getElementById(ROOT_ID);
            if (stale && !stale.isConnected) {
                unmount(false);
            }
            return;
        }
        var root = document.getElementById(ROOT_ID);
        if (root && root.isConnected && sectionsEl.nextElementSibling === root) {
            return;
        }
        mount(sectionsEl);
    }

    function start() {
        if (!document.body) {
            return;
        }
        var observer = new MutationObserver(scheduleScan);
        observer.observe(document.body, { childList: true, subtree: true });
        window.addEventListener('hashchange', scheduleScan);
        window.addEventListener('popstate', scheduleScan);
        window.setInterval(tickCountdowns, 30000);
        scan();
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', start);
    } else {
        start();
    }
})();
