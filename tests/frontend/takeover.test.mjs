// Behaviour tests for the injected shokohome frontend (src/.../Frontend/shokohome.js).
// Runs the real script inside jsdom against a simulated Jellyfin web page and a fake
// ApiClient. No build step and no browser download are required (only the jsdom devDependency).
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { JSDOM } from 'jsdom';

const here = path.dirname(fileURLToPath(import.meta.url));
const scriptCode = fs.readFileSync(path.resolve(here, '../../src/Jellyfin.Plugin.Shokohome/Frontend/shokohome.js'), 'utf8');

const BASE = 'http://jellyfin.local';
let passed = 0;
const failures = [];

function check(condition, name, detail = '') {
    if (condition) {
        passed++;
        console.log('  ok   ' + name);
    } else {
        failures.push(name + (detail ? ' :: ' + detail : ''));
        console.log('  FAIL ' + name + (detail ? ' :: ' + detail : ''));
    }
}

const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

async function waitFor(fn, message, timeout = 3000) {
    const start = Date.now();
    let last;
    while (Date.now() - start < timeout) {
        try {
            const value = fn();
            if (value) {
                return value;
            }
        } catch (err) {
            last = err;
        }
        await sleep(15);
    }
    throw new Error('Timed out waiting for: ' + message + (last ? ' (' + last.message + ')' : ''));
}

function pad2(value) {
    return value < 10 ? '0' + value : String(value);
}

// ------------------------------------------------------------------ fake Jellyfin web client

function createHarness(fixtures) {
    const dom = new JSDOM(
        '<!doctype html><html><body><div id="reactRoot"><div id="indexPage" class="page homePage"><div class="tabContent" id="homeTab"><div class="sections"></div></div></div></div></body></html>',
        { url: BASE + '/web/index.html#/home', runScripts: 'dangerously', pretendToBeVisual: true }
    );
    const window = dom.window;
    const calls = [];
    const showItemCalls = [];

    window.ApiClient = {
        accessToken: () => 'test-token',
        serverId: () => 'test-server',
        getUrl(path, params) {
            let url = BASE + '/' + String(path).replace(/^\/+/, '');
            if (params && Object.keys(params).length) {
                const usp = new URLSearchParams();
                for (const [k, v] of Object.entries(params)) {
                    usp.set(k, String(v));
                }
                url += '?' + usp.toString();
            }
            return url;
        },
        getJSON(url) {
            const withoutBase = url.replace(BASE + '/', '');
            const pathname = withoutBase.split('?')[0];
            calls.push(withoutBase);
            const handler = fixtures[pathname];
            if (!handler) {
                return Promise.reject(Object.assign(new Error('HTTP 404'), { status: 404 }));
            }
            try {
                const value = typeof handler === 'function' ? handler(url) : handler;
                return Promise.resolve(JSON.parse(JSON.stringify(value)));
            } catch (err) {
                return Promise.reject(err);
            }
        }
    };
    window.Emby = { Page: { showItem: (id) => { showItemCalls.push(id); } } };

    const errors = [];
    window.addEventListener('error', (e) => errors.push(String(e.message || e.error)));
    window.eval(scriptCode);

    return {
        dom,
        window,
        document: window.document,
        calls,
        showItemCalls,
        errors,
        sections: () => window.document.querySelector('#homeTab > .sections'),
        root: () => window.document.getElementById('shokohome-root'),
        close: () => dom.window.close()
    };
}

function click(window, element) {
    element.dispatchEvent(new window.MouseEvent('click', { bubbles: true, cancelable: true }));
}

// ------------------------------------------------------------------ fixtures

const hero = {
    ItemId: 'hero-1', Title: 'Featured Show', Overview: 'A featured synopsis.', ImageTag: 'tag-h', BackdropTag: 'bd-h',
    Subtitle: 'Action', ProductionYear: 2025, CommunityRating: 8.4, DetailsItemId: 'hero-1',
    PlayItemId: 'ep-1', PlayAction: 'resume', PlayLabel: 'Resume', PlaybackPositionTicks: 120
};

const continueCard = {
    Key: 'a', ItemId: 'ep-1', Title: 'Show A', Subtitle: 'S1 E2', EpisodeTitle: 'Second Episode', ImageTag: 't1',
    SeriesItemId: 's1', SeriesImageTag: 'st1', IsPlayable: true, PlaybackAction: 'resume',
    PlaybackPositionTicks: 50, RunTimeTicks: 100, PlayedPercentage: 50, ItemType: 'Episode', MediaType: 'Video', InLibrary: true
};

function standardHome() {
    return {
        HomepageEnabled: true, HeroEnabled: true, CurrentSeason: 'Winter 2027', ShokoConfigured: false, ShokoAvailable: false,
        Heroes: [hero],
        Sections: [
            { Id: 'continue-watching', Title: 'Continue Watching', DisplayMode: 'landscape', Limit: 12 },
            { Id: 'currently-airing', Title: 'Currently Airing', DisplayMode: 'landscape', Limit: 16 },
            { Id: 'recently-added-anime', Title: 'Recently Added Anime', DisplayMode: 'poster', Limit: 16 }
        ]
    };
}

function standardFixtures(homeOverride) {
    return {
        'Shokohome/Home': homeOverride || standardHome(),
        'Shokohome/Home/Sections/continue-watching': {
            SectionId: 'continue-watching', Title: 'Continue Watching', DisplayMode: 'landscape', State: 'ok', Items: [continueCard]
        },
        'Shokohome/Home/Sections/currently-airing': {
            SectionId: 'currently-airing', Title: 'Currently Airing', DisplayMode: 'landscape', State: 'unavailable',
            Message: 'Shoko integration is not configured. Add the Shoko server URL and API key in the shokohome settings to enable airing data.',
            ViewMore: 'seasons:2026:Spring'
        },
        'Shokohome/Home/Sections/recently-added-anime': {
            SectionId: 'recently-added-anime', Title: 'Recently Added Anime', Subtitle: 'Winter 2027', DisplayMode: 'poster', State: 'ok', ViewMore: 'seasons',
            Items: [{ Key: 'b', ItemId: 'm-1', Title: 'Anime Movie', Subtitle: '2025', ImageTag: 't2', IsPlayable: true, PlaybackAction: 'play', ItemType: 'Movie', MediaType: 'Video', InLibrary: true }]
        }
    };
}

// ------------------------------------------------------------------ tests

async function testMountAndHome() {
    console.log('mount, hero, sections and native action attributes');
    const h = createHarness(standardFixtures());
    const root = await waitFor(() => h.root(), 'root mounted');
    const sectionsEl = h.sections();

    check(sectionsEl.style.display === 'none', 'the stock home sections container is hidden');
    check(root.previousElementSibling === sectionsEl, 'the shokohome root is mounted directly after the stock sections');
    check(root.parentElement === h.document.getElementById('homeTab'), 'the root lives inside the home tab');

    const heroTitle = await waitFor(() => root.querySelector('.shokohome-hero-title'), 'hero title');
    check(heroTitle.textContent === 'Featured Show', 'hero title is rendered');
    const heroPlay = root.querySelector('.shokohome-hero-btn--primary');
    check(!!heroPlay && heroPlay.classList.contains('itemAction'), 'hero play button uses the native itemAction contract');
    check(heroPlay.getAttribute('data-action') === 'resume' && heroPlay.getAttribute('data-id') === 'ep-1', 'hero play button carries action and item id');
    check(heroPlay.getAttribute('data-positionticks') === '120', 'hero play button carries the resume position');
    check(heroPlay.getAttribute('data-serverid') === 'test-server' && heroPlay.getAttribute('data-mediatype') === 'Video', 'hero play button carries server id and media type');
    check(heroPlay.closest('.itemsContainer') !== null, 'hero play button is wrapped in an itemsContainer for native click routing');
    check(heroPlay.classList.contains('shokohome-hero-btn') && heroPlay.classList.contains('shokohome-hero-btn--primary'), 'hero play button carries the hero button classes');
    check(!heroPlay.classList.contains('shokohome-play'), 'hero play button does not use the round card-overlay class (it clipped the label)');
    check(heroPlay.textContent.trim() === 'Resume', 'hero play button shows its label text', heroPlay.textContent);

    const continueSection = root.querySelector('[data-section-id="continue-watching"]');
    const card = await waitFor(() => continueSection.querySelector('.shokohome-card'), 'continue watching card');
    check(card.querySelector('.shokohome-card-title').textContent === 'Show A', 'card title is the series name for an episode');
    const meta = card.querySelector('.shokohome-card-meta').textContent;
    check(meta.includes('S1 E2') && meta.includes('Second Episode'), 'episode card shows season/episode and episode title', meta);
    check(card.querySelector('.shokohome-progress-fill').style.width === '50%', 'watch progress bar reflects played percentage');
    const playBtn = card.querySelector('.shokohome-card-play');
    check(!!playBtn && playBtn.getAttribute('data-action') === 'resume' && playBtn.getAttribute('data-id') === 'ep-1', 'card play button uses resume action with position data');
    check(card.closest('.itemsContainer') !== null, 'card row is an itemsContainer');
    check(h.showItemCalls.length === 0, 'no navigation happened yet');

    click(h.window, card.querySelector('.shokohome-card-title'));
    check(h.showItemCalls.includes('ep-1'), 'clicking a library card opens the native details page');

    const unavailable = root.querySelector('[data-section-id="currently-airing"]');
    const notice = await waitFor(() => unavailable.querySelector('.shokohome-notice--unavailable'), 'unavailable notice');
    check(notice.textContent.includes('Shoko integration is not configured'), 'unavailable section explains why it is unavailable');
    check(unavailable.querySelectorAll('.shokohome-card').length === 0, 'unavailable section renders no cards');

    const anime = root.querySelector('[data-section-id="recently-added-anime"]');
    await waitFor(() => anime.querySelector('.shokohome-card'), 'recently added anime card');
    check(anime.querySelector('.shokohome-section-sub').textContent === 'Winter 2027', 'section subtitle is shown');
    check(anime.querySelector('.shokohome-card').classList.contains('shokohome-card--poster'), 'poster display mode is applied');
    const more = anime.querySelector('.shokohome-section-more .shokohome-link');
    check(!!more && more.textContent === 'Browse seasons', 'view-more action is rendered for seasonal navigation');

    h.showItemCalls.length = 0;
    click(h.window, root.querySelector('.shokohome-hero-btn--ghost'));
    check(h.showItemCalls.includes('hero-1'), 'hero "More information" opens the native details page');

    check(h.calls.includes('Shokohome/Home'), 'home layout endpoint was requested');
    check(h.calls.includes('Shokohome/Home/Sections/continue-watching')
        && h.calls.includes('Shokohome/Home/Sections/currently-airing')
        && h.calls.includes('Shokohome/Home/Sections/recently-added-anime'), 'every enabled section was requested');
    check(h.errors.length === 0, 'no uncaught script errors', h.errors.join('; '));
    h.close();
}

async function testErrorRetryEmptyAndGone() {
    console.log('error, retry, empty and 404 sections');
    let attempts = 0;
    const fixtures = {
        'Shokohome/Home': {
            HomepageEnabled: true, HeroEnabled: false, Sections: [
                { Id: 'flaky', Title: 'Flaky Section', DisplayMode: 'landscape', Limit: 5 },
                { Id: 'empty-one', Title: 'Empty Section', DisplayMode: 'landscape', Limit: 5 },
                { Id: 'gone', Title: 'Gone Section', DisplayMode: 'landscape', Limit: 5 }
            ]
        },
        'Shokohome/Home/Sections/flaky': () => {
            attempts++;
            if (attempts === 1) {
                throw Object.assign(new Error('HTTP 500'), { status: 500 });
            }
            return { SectionId: 'flaky', Title: 'Flaky Section', DisplayMode: 'landscape', State: 'ok', Items: [{ Key: 'x', ItemId: 'i-9', Title: 'Recovered', InLibrary: true }] };
        },
        'Shokohome/Home/Sections/empty-one': { SectionId: 'empty-one', Title: 'Empty Section', DisplayMode: 'landscape', State: 'empty', Items: [] }
        // 'gone' intentionally missing -> 404
    };
    const h = createHarness(fixtures);
    const root = await waitFor(() => h.root(), 'root mounted');

    const flaky = root.querySelector('[data-section-id="flaky"]');
    const notice = await waitFor(() => flaky.querySelector('.shokohome-notice--error'), 'error notice');
    check(notice.textContent.includes('could not be loaded'), 'failed section shows an error state');
    check(root.querySelector('.shokohome-hero') === null, 'hero is omitted when the server sends no heroes');

    const retry = notice.querySelector('.shokohome-btn');
    click(h.window, retry);
    await waitFor(() => flaky.querySelector('.shokohome-card-title'), 'retried section content');
    check(flaky.querySelector('.shokohome-card-title').textContent === 'Recovered', 'retry reloads the section');
    check(attempts === 2, 'retry triggered exactly one extra request', String(attempts));

    const empty = root.querySelector('[data-section-id="empty-one"]');
    await waitFor(() => empty.querySelector('.shokohome-empty'), 'empty state');
    check(empty.querySelector('.shokohome-empty').textContent.includes('Nothing to show'), 'empty section shows an empty state');

    await waitFor(() => !root.querySelector('[data-section-id="gone"]'), '404 section removed');
    check(root.querySelector('[data-section-id="gone"]') === null, 'a section returning 404 is removed from the page');
    check(h.errors.length === 0, 'no uncaught script errors', h.errors.join('; '));
    h.close();
}

async function testRemountOnRouteChanges() {
    console.log('remount after Jellyfin re-renders the home page');
    const h = createHarness(standardFixtures());
    await waitFor(() => h.root(), 'initial root');
    const doc = h.document;

    // Simulate leaving the home route: the home tab is removed.
    const homeTab = doc.getElementById('homeTab');
    homeTab.remove();
    await waitFor(() => doc.getElementById('shokohome-root') === null, 'root removed with the home page');
    check(doc.getElementById('shokohome-root') === null, 'root is cleaned up when the home tab disappears');

    // Simulate returning to the home route with a freshly rendered home tab.
    const newTab = doc.createElement('div');
    newTab.className = 'tabContent pageTabContent';
    newTab.id = 'homeTab';
    const freshSections = doc.createElement('div');
    freshSections.className = 'sections';
    newTab.appendChild(freshSections);
    doc.getElementById('indexPage').appendChild(newTab);

    const root = await waitFor(() => doc.getElementById('shokohome-root'), 'root re-mounted on return');
    check(root.previousElementSibling === freshSections, 'new root is mounted after the fresh sections element');
    check(freshSections.style.display === 'none', 'fresh stock sections are hidden');
    await waitFor(() => root.querySelector('.shokohome-hero-title'), 'content reloaded');
    check(doc.querySelectorAll('#shokohome-root').length === 1, 'only one root exists after remount');
    check(h.errors.length === 0, 'no uncaught script errors', h.errors.join('; '));
    h.close();
}

async function testSeasonalViewAndModal() {
    console.log('seasonal view, library/external distinction and the info modal');
    const fixtures = standardFixtures({
        HomepageEnabled: true, HeroEnabled: false, Sections: [
            { Id: 'recently-added-anime', Title: 'Recently Added Anime', DisplayMode: 'poster', Limit: 16 }
        ]
    });
    fixtures['Shokohome/Catalog/Seasons'] = {
        CurrentSeason: 'Spring 2026', CalendarSeason: 'Spring 2026',
        Seasons: [
            { Year: 2026, Season: 'Spring', Count: 2, IsCurrent: true, PosterUrl: null },
            { Year: 2026, Season: 'Winter', Count: 1, IsCurrent: false, PosterUrl: null }
        ]
    };
    fixtures['Shokohome/Catalog/Seasons/2026/Winter'] = {
        Year: 2026, Season: 'Winter', IsCurrent: false,
        Items: [{ AniDbId: 3, Title: 'Winter Show', Type: 'TV', Studios: ['Studio W'], Tags: ['Drama'], EpisodeCount: 12, AiringStatus: 'Finished', InLibrary: false, ItemId: null, ImageTag: null, PosterUrl: 'Shokohome/Images/shoko/winter', NextEpisodeNumber: null, NextAirDate: null, NextAirDateOnly: '2026-01-10', IsDateOnly: true }]
    };
    fixtures['Shokohome/Catalog/Seasons/2026/Spring'] = {
        Year: 2026, Season: 'Spring', IsCurrent: true,
        Items: [
            {
                AniDbId: 1, Title: 'Library Anime', Type: 'TV', Overview: 'In library synopsis.', Studios: ['Studio X'], Tags: ['Action', 'Fantasy'],
                EpisodeCount: 12, AiringStatus: 'Upcoming', InLibrary: true, ItemId: 'lib-1', ImageTag: 'tag-l', PosterUrl: null,
                NextEpisodeNumber: 5, NextAirDate: new Date(Date.now() + 2 * 3600 * 1000).toISOString(), NextAirDateOnly: null, IsDateOnly: false
            },
            {
                AniDbId: 2, Title: 'External Movie', Type: 'Movie', Overview: null, Studios: [], Tags: ['Fantasy'],
                EpisodeCount: 1, AiringStatus: 'Finished', InLibrary: false, ItemId: null, ImageTag: null, PosterUrl: 'Shokohome/Images/shoko/abc',
                NextEpisodeNumber: null, NextAirDate: null, NextAirDateOnly: '2026-04-20', IsDateOnly: true
            }
        ]
    };

    const h = createHarness(fixtures);
    const root = await waitFor(() => h.root(), 'root mounted');
    const browse = await waitFor(() => root.querySelector('.shokohome-section-more .shokohome-link'), 'browse seasons link');
    click(h.window, browse);

    const yearSelect = await waitFor(() => root.querySelector('select[aria-label="Year"]'), 'year selector');
    const seasonSelect = root.querySelector('select[aria-label="Season"]');
    await waitFor(() => yearSelect.options.length >= 1, 'year options');
    check(root.querySelectorAll('.shokohome-chip, .shokohome-season-chips').length === 0, 'no season chip list is rendered (seasons are chosen with the year and season selectors)');
    check(yearSelect.value === '2026' && seasonSelect.value === 'Spring', 'year and season selectors show the current season', yearSelect.value + '/' + seasonSelect.value);
    const cards = await waitFor(() => {
        const list = root.querySelectorAll('.shokohome-card--season');
        return list.length === 2 ? list : null;
    }, 'season cards');
    check(Array.from(seasonSelect.options).map((o) => o.value).join(',') === 'Winter,Spring,Summer,Fall', 'season selector offers Winter, Spring, Summer and Fall');
    // Switching the season with the selector loads that season's chart.
    seasonSelect.value = 'Winter';
    seasonSelect.dispatchEvent(new h.window.Event('change', { bubbles: true }));
    await waitFor(() => root.querySelectorAll('.shokohome-card--season').length === 1 && root.querySelector('.shokohome-card--season').textContent.includes('Winter Show'), 'winter season loaded through the selector');
    check(root.querySelector('.shokohome-season-summary').textContent.includes('Winter 2026'), 'season summary updates after changing the selector');
    check(h.calls.some((c) => c.startsWith('Shokohome/Catalog/Seasons/2026/Winter')), 'changing the season selector requests the new season');
    // Switch back to Spring for the rest of the checks.
    seasonSelect.value = 'Spring';
    seasonSelect.dispatchEvent(new h.window.Event('change', { bubbles: true }));
    await waitFor(() => root.querySelectorAll('.shokohome-card--season').length === 2, 'spring season restored');
    check(cards[0].classList.contains('is-external') === false && cards[0].querySelector('.shokohome-badge--library') !== null, 'library anime is marked as in library');
    check(cards[1].classList.contains('is-external') && cards[1].querySelector('.shokohome-badge--library') === null, 'external anime is marked as not in library');
    check(cards[0].querySelector('.shokohome-air-ep').textContent === 'Ep 5', 'next episode number is shown for a season entry');
    check(cards[0].querySelector('.shokohome-air-countdown') !== null, 'reliable broadcast time gets a countdown');
    check(cards[1].querySelector('.shokohome-air-countdown') === null && cards[1].querySelector('.shokohome-air-date') !== null, 'date-only entry shows a date without a countdown');
    check(cards[0].querySelector('.shokohome-card-tags').textContent.includes('Action'), 'season card shows tags');
    check(h.calls.some((c) => c.startsWith('Shokohome/Catalog/Seasons/2026/Spring')), 'season detail endpoint was requested');

    h.showItemCalls.length = 0;
    click(h.window, cards[0]);
    check(h.showItemCalls.includes('lib-1'), 'clicking an in-library season card opens native details');

    click(h.window, cards[1]);
    const modal = await waitFor(() => root.querySelector('.shokohome-modal'), 'external info modal');
    check(modal.querySelector('.shokohome-modal-title').textContent === 'External Movie', 'external entry opens an info modal');
    check(modal.querySelector('.shokohome-modal-overview').textContent.includes('No synopsis'), 'missing synopsis has a graceful fallback');
    check(modal.querySelector('.shokohome-modal-hint').textContent.includes('Not in your library yet'), 'modal explains the entry is not in the library');
    h.document.dispatchEvent(new h.window.KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await waitFor(() => !root.querySelector('.shokohome-modal'), 'modal closed with Escape');
    check(root.querySelector('.shokohome-modal') === null, 'Escape closes the modal');

    click(h.window, root.querySelector('.shokohome-back'));
    await waitFor(() => root.querySelector('.shokohome-hero-slot') && root.querySelector('[data-section-id="recently-added-anime"]'), 'back to home');
    check(root.querySelector('.shokohome-view') === null, 'back button returns to the homepage');
    check(h.errors.length === 0, 'no uncaught script errors', h.errors.join('; '));
    h.close();
}

async function testScheduleView() {
    console.log('schedule view: day/week/upcoming, date-only vs timed, library badges');
    const fixtures = standardFixtures({
        HomepageEnabled: true, HeroEnabled: false, Sections: [
            { Id: 'next-episodes', Title: 'Next Episodes', DisplayMode: 'landscape', Limit: 12 }
        ]
    });
    fixtures['Shokohome/Home/Sections/next-episodes'] = {
        SectionId: 'next-episodes', Title: 'Next Episodes', DisplayMode: 'landscape', State: 'ok', ViewMore: 'schedule',
        Items: [{ Key: 'n', ItemId: 'series-1', Title: 'Example Anime', ImageTag: 't', InLibrary: true, EpisodeNumber: 5 }]
    };
    fixtures['Shokohome/Catalog/Schedule'] = (url) => {
        const usp = new URL(url).searchParams;
        const from = new Date(usp.get('from'));
        const d1 = new Date(from.getFullYear(), from.getMonth(), from.getDate() + 1, 15, 30, 0);
        const d2 = new Date(from.getFullYear(), from.getMonth(), from.getDate() + 2, 12, 0, 0);
        return {
            From: usp.get('from'),
            To: usp.get('to'),
            Items: [
                {
                    AiringId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa', SeriesTitle: 'Example Anime', EpisodeNumber: 5, EpisodeTitle: 'Timed Episode',
                    IsDateOnly: false, AirDateOnly: null, AiredAt: d1.toISOString(), EndsAt: null, IsDelayed: true, IsEstimated: false,
                    Source: 'Provider A', Channel: 'Channel X', InLibrary: true, ItemId: 'series-1', ImageTag: 't', PosterUrl: null, Overview: 'Synopsis', Tags: ['Action']
                },
                {
                    AiringId: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb', SeriesTitle: 'External Movie', EpisodeNumber: null, EpisodeTitle: null,
                    IsDateOnly: true, AirDateOnly: d2.getFullYear() + '-' + pad2(d2.getMonth() + 1) + '-' + pad2(d2.getDate()),
                    AiredAt: null, EndsAt: null, IsDelayed: false, IsEstimated: false, Source: null, Channel: null,
                    InLibrary: false, ItemId: null, ImageTag: null, PosterUrl: 'Shokohome/Images/shoko/abc', Overview: 'External synopsis', Tags: []
                }
            ]
        };
    };

    const h = createHarness(fixtures);
    const root = await waitFor(() => h.root(), 'root mounted');
    const open = await waitFor(() => root.querySelector('.shokohome-section-more .shokohome-link'), 'open schedule link');
    click(h.window, open);

    const days = await waitFor(() => {
        const list = root.querySelectorAll('.shokohome-day');
        return list.length === 7 ? list : null;
    }, 'week view with seven days');
    check(days.length === 7, 'week view renders seven days');
    check(root.querySelector('.shokohome-schedule-toolbar .shokohome-schedule-tabs .shokohome-segmented') !== null, 'schedule controls use the toolbar layout (tabs group)');
    check(root.querySelector('.shokohome-schedule-toolbar .shokohome-schedule-actions .shokohome-schedule-nav') !== null, 'schedule controls group the day/week navigation in the actions area');
    check(root.querySelector('.shokohome-schedule-toolbar .shokohome-schedule-actions .shokohome-schedule-seasons') !== null, 'season browser link is part of the actions area');
    const rows = root.querySelectorAll('.shokohome-schedule-row');
    check(rows.length === 2, 'both airings are rendered', String(rows.length));
    const first = rows[0];
    check(first.querySelector('.shokohome-schedule-title').textContent.includes('Example Anime') && first.textContent.includes('Ep 5'), 'timed airing shows series and episode number');
    check(first.textContent.includes('In library') && first.textContent.includes('Delayed') && first.textContent.includes('Provider A'), 'timed airing shows library, delay and source badges');
    check(first.querySelector('.shokohome-schedule-time').textContent !== 'Date only' && first.querySelector('[data-countdown]') !== null, 'timed airing shows a local time and countdown');
    const second = rows[1];
    check(second.querySelector('.shokohome-schedule-time').textContent === 'Date only', 'date-only airing is labelled "Date only"');
    check(second.textContent.includes('Date only') && second.querySelector('[data-countdown]') === null, 'date-only airing never gets a countdown');
    check(second.classList.contains('is-external'), 'external airing is styled as external');

    const scheduleCallsBefore = h.calls.filter((c) => c.startsWith('Shokohome/Catalog/Schedule')).length;
    const upcomingTab = Array.from(root.querySelectorAll('.shokohome-segment')).find((b) => b.textContent === 'Upcoming');
    click(h.window, upcomingTab);
    await waitFor(() => h.calls.filter((c) => c.startsWith('Shokohome/Catalog/Schedule')).length > scheduleCallsBefore, 'upcoming tab reload');
    await waitFor(() => root.querySelectorAll('.shokohome-schedule-row').length === 2, 'upcoming rows');
    check(root.querySelectorAll('.shokohome-day').length >= 1, 'upcoming view groups airings by day');
    const lastCall = h.calls.filter((c) => c.startsWith('Shokohome/Catalog/Schedule')).pop();
    check(lastCall.includes('from=') && lastCall.includes('to='), 'schedule window is sent with timezone-offset timestamps');
    const decodedWindow = decodeURIComponent(lastCall);
    check(/from=\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}[+-]\d{2}:\d{2}/.test(decodedWindow), 'from has an explicit offset', decodedWindow.slice(0, 80));

    const dayTab = Array.from(root.querySelectorAll('.shokohome-segment')).find((b) => b.textContent === 'Day');
    click(h.window, dayTab);
    await waitFor(() => root.querySelectorAll('.shokohome-day').length === 1, 'day view with one day');
    check(root.querySelectorAll('.shokohome-day').length === 1, 'day view renders a single day');

    const extRow = Array.from(root.querySelectorAll('.shokohome-schedule-row')).find((r) => r.textContent.includes('External Movie'));
    if (extRow) {
        click(h.window, extRow);
        const modal = await waitFor(() => root.querySelector('.shokohome-modal'), 'external schedule info modal');
        check(modal.querySelector('.shokohome-modal-title').textContent === 'External Movie', 'clicking an external airing opens the info modal');
    } else {
        // The current day may not contain the dynamic fixture entries; switch back to week to find it.
        const weekTab = Array.from(root.querySelectorAll('.shokohome-segment')).find((b) => b.textContent === 'Week');
        click(h.window, weekTab);
        const row = await waitFor(() => Array.from(root.querySelectorAll('.shokohome-schedule-row')).find((r) => r.textContent.includes('External Movie')), 'external row in week view');
        click(h.window, row);
        const modal = await waitFor(() => root.querySelector('.shokohome-modal'), 'external schedule info modal');
        check(modal.querySelector('.shokohome-modal-title').textContent === 'External Movie', 'clicking an external airing opens the info modal');
    }

    check(h.errors.length === 0, 'no uncaught script errors', h.errors.join('; '));
    h.close();
}

async function testShokoUnavailableCatalog() {
    console.log('catalog views degrade gracefully when Shoko is unavailable (503)');
    const fixtures = standardFixtures({
        HomepageEnabled: true, HeroEnabled: false, Sections: [
            { Id: 'recently-added-anime', Title: 'Recently Added Anime', DisplayMode: 'poster', Limit: 16 }
        ]
    });
    fixtures['Shokohome/Catalog/Seasons'] = () => {
        throw Object.assign(new Error('HTTP 503'), { status: 503 });
    };
    fixtures['Shokohome/Catalog/Schedule'] = () => {
        throw Object.assign(new Error('HTTP 503'), { status: 503 });
    };

    const h = createHarness(fixtures);
    const root = await waitFor(() => h.root(), 'root mounted');
    click(h.window, await waitFor(() => root.querySelector('.shokohome-section-more .shokohome-link'), 'browse seasons link'));
    const notice = await waitFor(() => root.querySelector('.shokohome-notice--unavailable'), 'seasons unavailable notice');
    check(notice.textContent.includes('needs Shoko'), 'seasonal view explains that Shoko is needed');

    click(h.window, root.querySelector('.shokohome-back'));
    await waitFor(() => root.querySelector('[data-section-id="recently-added-anime"] .shokohome-card'), 'back to home');
    check(h.errors.length === 0, 'no uncaught script errors while returning home', h.errors.join('; '));
    h.close();

    // Open the schedule directly through a fixture section with ViewMore = schedule.

    const fixtures2 = standardFixtures({
        HomepageEnabled: true, HeroEnabled: false, Sections: [
            { Id: 'next-episodes', Title: 'Next Episodes', DisplayMode: 'landscape', Limit: 12 }
        ]
    });
    fixtures2['Shokohome/Home/Sections/next-episodes'] = { SectionId: 'next-episodes', Title: 'Next Episodes', DisplayMode: 'landscape', State: 'ok', ViewMore: 'schedule', Items: [{ Key: 'n', ItemId: 'x', Title: 'X', InLibrary: true }] };
    fixtures2['Shokohome/Catalog/Schedule'] = () => { throw Object.assign(new Error('HTTP 503'), { status: 503 }); };
    const h2 = createHarness(fixtures2);
    const root2 = await waitFor(() => h2.root(), 'root mounted');
    click(h2.window, await waitFor(() => root2.querySelector('.shokohome-section-more .shokohome-link'), 'open schedule link'));
    const notice2 = await waitFor(() => root2.querySelector('.shokohome-notice--unavailable'), 'schedule unavailable notice');
    check(notice2.textContent.includes('needs Shoko'), 'schedule view explains that Shoko is needed');
    check(notice2.querySelector('.shokohome-btn') !== null, 'unavailable schedule offers a retry action');
    check(h2.errors.length === 0, 'no uncaught script errors', h2.errors.join('; '));
    h2.close();
}

async function testDisabledHomepage() {
    console.log('server reporting homepage disabled unmounts and restores stock sections');
    const h = createHarness(standardFixtures({ HomepageEnabled: false, HeroEnabled: false, Sections: [], Heroes: [] }));
    await waitFor(() => h.calls.includes('Shokohome/Home'), 'home endpoint called');
    await waitFor(() => h.root() === null && h.sections().style.display === '', 'root removed and stock sections restored');
    check(h.root() === null, 'injected root is removed when the server says the homepage is disabled');
    check(h.sections().style.display === '', 'the stock home sections are visible again');
    check(h.errors.length === 0, 'no uncaught script errors', h.errors.join('; '));
    h.close();
}

const tests = [
    testMountAndHome,
    testErrorRetryEmptyAndGone,
    testRemountOnRouteChanges,
    testSeasonalViewAndModal,
    testScheduleView,
    testShokoUnavailableCatalog,
    testDisabledHomepage
];

for (const test of tests) {
    try {
        await test();
    } catch (err) {
        failures.push(test.name + ' threw: ' + (err && err.stack ? err.stack.split('\n').slice(0, 3).join(' | ') : err));
        console.log('  FAIL ' + test.name + ' threw: ' + err);
    }
}

console.log();
if (failures.length) {
    console.log('FAILED: ' + failures.length + ' check(s) failed, ' + passed + ' passed');
    failures.forEach((f) => console.log(' - ' + f));
    process.exit(1);
}
console.log('PASSED: all ' + passed + ' frontend checks succeeded');
