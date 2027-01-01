// Regression tests for the plugin configuration page loading contract.
//
// jellyfin-web (v12) loads plugin pages through src/components/viewContainer.js:
//   normalizeNewView(viewHtml, isPluginpage) returns the raw string unless the HTML contains
//   'data-role="page"'; otherwise it returns parseHtml(...) === wrapper.querySelector('div[data-role="page"]').
// loadView() then calls view.classList.add('mainAnimatedPage'); when elem is undefined this throws
// "Cannot read properties of undefined (reading 'classList')" and the settings page stays blank.
//
// These tests run the real embedded config.html through that exact logic in jsdom, then execute
// its inline script the way jQuery does after insertion (script appended with the view).
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { JSDOM } from 'jsdom';

const here = path.dirname(fileURLToPath(import.meta.url));
const configHtml = fs.readFileSync(path.resolve(here, '../../src/Jellyfin.Plugin.Shokohome/Configuration/config.html'), 'utf8');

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
    while (Date.now() - start < timeout) {
        try {
            const value = fn();
            if (value) {
                return value;
            }
        } catch (err) { /* keep waiting */ }
        await sleep(15);
    }
    throw new Error('Timed out waiting for: ' + message);
}

// ---- jellyfin-web v12 src/components/viewContainer.js (verbatim logic) ----
function parseHtml(html, hasScript, document) {
    if (hasScript) {
        html = html
            .replaceAll('\x3c!--<script', '<script')
            .replaceAll('</script>--\x3e', '</script>');
    }
    const wrapper = document.createElement('div');
    wrapper.innerHTML = html;
    return wrapper.querySelector('div[data-role="page"]');
}

function normalizeNewView(viewHtml, isPluginpage, document) {
    if (viewHtml.indexOf('data-role="page"') === -1) {
        return viewHtml;
    }
    let hasScript = viewHtml.indexOf('<script') !== -1;
    const elem = parseHtml(viewHtml, hasScript, document);
    if (hasScript) {
        hasScript = elem.querySelector('script') != null;
    }
    let hasjQuery = false;
    let hasjQuerySelect = false;
    let hasjQueryChecked = false;
    if (isPluginpage) {
        hasjQuery = viewHtml.indexOf('jQuery') !== -1 || viewHtml.indexOf('$(') !== -1 || viewHtml.indexOf('$.') !== -1;
        hasjQueryChecked = viewHtml.indexOf('.checked(') !== -1;
        hasjQuerySelect = viewHtml.indexOf('.selectmenu(') !== -1;
    }
    return { elem, hasScript, hasjQuerySelect, hasjQueryChecked, hasjQuery };
}
// ---- end jellyfin-web logic ----

function adminState() {
    return {
        Config: {
            HomepageEnabled: true, HeroEnabled: true, HeroRotate: false, HeroSource: 'auto', HeroLimit: 3, IncludedLibraries: [],
            Sections: [
                { Id: 'continue-watching', Enabled: true, Title: '', Limit: 12, DisplayMode: 'landscape', Options: [{ Key: 'hideCompleted', Value: 'true' }, { Key: 'animeOnly', Value: 'true' }] },
                { Id: 'next-up', Enabled: false, Title: 'Up Next', Limit: 8, DisplayMode: 'landscape', Options: [] }
            ],
            Shoko: { Enabled: true, BaseUrl: 'http://shoko:8111', HasApiKey: true, ClearApiKey: false, TimeoutSeconds: 10, AiringHorizonDays: 14 },
            Cache: { SeasonalTtlMinutes: 360, AiringTtlMinutes: 15, RelationsTtlMinutes: 720, StaleMinutes: 720, BackgroundRefresh: true },
            Anime: { UseProviderIds: true, UseGenreTags: true, GenreTags: ['Anime'], UsePathPatterns: false, PathPatterns: [] }
        },
        Definitions: [
            {
                Id: 'continue-watching', DefaultTitle: 'Continue Watching', Description: 'Anime in progress.', DefaultDisplayMode: 'landscape', DefaultLimit: 12, EnabledByDefault: true, Available: true, UnavailableReason: null,
                Options: [
                    { Key: 'hideCompleted', Label: 'Hide completed items', Description: '', Type: 'flag', DefaultValue: 'true', Choices: [], Min: null, Max: null },
                    { Key: 'animeOnly', Label: 'Anime only', Description: '', Type: 'flag', DefaultValue: 'true', Choices: [], Min: null, Max: null }
                ]
            },
            { Id: 'next-up', DefaultTitle: 'Next Up', Description: 'Next episodes.', DefaultDisplayMode: 'landscape', DefaultLimit: 12, EnabledByDefault: true, Available: false, UnavailableReason: null, Options: [] }
        ],
        Libraries: [{ Id: 'lib-1', Name: 'Anime', CollectionType: null }],
        Shoko: { Configured: true, Available: false, LastError: 'Unable to reach Shoko Server.', LastSuccessAt: null, LastFailureAt: null, ConsecutiveFailures: 1 },
        Cache: { Entries: 2, Hits: 4, StaleHits: 0, Misses: 2, Failures: 0, Keys: [] }
    };
}

async function testConfigPageLoadsInDashboard() {
    console.log('config page satisfies the jellyfin-web viewContainer loader contract and works in the dashboard');
    const dom = new JSDOM('<!doctype html><html><body><div class="mainAnimatedPages" id="mainAnimatedPages"></div></body></html>', {
        url: 'http://jellyfin.local/web/index.html#/configurationpage?name=shokohome',
        runScripts: 'dangerously',
        pretendToBeVisual: true
    });
    const window = dom.window;
    const document = window.document;

    const requests = [];
    let state = adminState();
    window.ApiClient = {
        getUrl: (p) => 'http://jellyfin.local/' + p,
        ajax(options) {
            requests.push({ type: options.type, url: options.url, data: options.data });
            const pathname = options.url.replace('http://jellyfin.local/', '');
            if (pathname === 'Shokohome/Admin/Config' && options.type === 'GET') {
                return Promise.resolve(JSON.parse(JSON.stringify(state)));
            }
            if (pathname === 'Shokohome/Admin/Config' && options.type === 'PUT') {
                const submitted = JSON.parse(options.data);
                state.Config = submitted;
                return Promise.resolve(JSON.parse(JSON.stringify(state)));
            }
            if (pathname === 'Shokohome/Admin/Shoko/Test') {
                return Promise.resolve({ Ok: true, Message: 'Connected to Shoko Server.' });
            }
            return Promise.reject(new Error('unexpected request ' + options.method + ' ' + pathname));
        }
    };

    // What the dashboard's VirtualDom does with the fetched page HTML:
    const viewInfo = normalizeNewView(configHtml, true, document);
    check(typeof viewInfo === 'object' && viewInfo !== null && viewInfo.elem != null,
        'normalizeNewView returns a div[data-role="page"] element (not undefined / raw string)',
        'got ' + (viewInfo && viewInfo.elem ? 'element' : typeof viewInfo));
    if (!viewInfo || !viewInfo.elem) {
        dom.window.close();
        return;
    }
    check(viewInfo.elem.getAttribute('data-role') === 'page', 'the loader element has data-role="page"');
    check(viewInfo.hasScript === true, 'the loader detects the inline script inside the page element');
    check(viewInfo.hasjQuery === false, 'the page does not trip jellyfin-web\'s jQuery sniffing (no $( or $. or jQuery)');
    check(configHtml.includes('class="page type-interior pluginConfigurationPage'), 'the page uses the pluginConfigurationPage classes');

    // loadView(): view.classList.add('mainAnimatedPage') must not throw now.
    let classListError = null;
    try {
        viewInfo.elem.classList.add('mainAnimatedPage');
    } catch (err) {
        classListError = err;
    }
    check(classListError === null, 'adding the mainAnimatedPage class does not throw (the original classList bug)');

    document.getElementById('mainAnimatedPages').appendChild(viewInfo.elem);

    // jQuery executes inline scripts found inside the inserted view element.
    const scripts = Array.from(viewInfo.elem.querySelectorAll('script'));
    for (const s of scripts) {
        window.eval(s.textContent);
    }

    const admin = document.getElementById('shokohome-admin');
    check(!!admin && admin.closest('div[data-role="page"]') !== null, 'the admin root lives inside the loader element');

    await waitFor(() => !document.getElementById('shok-page').hidden, 'config page to become visible');
    check(document.getElementById('shok-page').hidden === false, 'settings page becomes visible after loading the configuration');
    check(document.getElementById('shok-loading').hidden === true, 'loading placeholder is hidden');
    check(requests.length === 1 && requests[0].url.endsWith('Shokohome/Admin/Config'), 'configuration is fetched from the admin endpoint');

    const rows = admin.querySelectorAll('details.shok-section');
    check(rows.length === 2, 'both configured sections are rendered', String(rows.length));
    check(rows[0].getAttribute('data-id') === 'continue-watching' && rows[0].querySelector('.shok-sec-title').textContent === 'Continue Watching', 'section title is rendered');
    check(rows[1].querySelector('.shok-pill').textContent === 'Ready' || rows[1].querySelector('.shok-pill').textContent === 'Needs Shoko', 'availability pill is rendered');
    check(admin.querySelector('#shok-libraries').textContent.includes('Anime'), 'library selector is populated');
    check(admin.querySelector('#shok-version').textContent.includes('Shoko'), 'Shoko status line is rendered', admin.querySelector('#shok-version').textContent);
    check(admin.querySelector('#shok-cache-stats').textContent.includes('2 cached entries'), 'cache stats are rendered');
    check(admin.querySelector('#homepageEnabled').checked === true, 'homepage toggle reflects the configuration');
    check(admin.querySelector('#heroSource').value === 'auto', 'hero source selector reflects the configuration');
    check(String(admin.querySelector('#heroLimit').value) === '3', 'hero pool size reflects the configuration');
    check(Array.from(admin.querySelector('#heroSource').options).map((o) => o.value).join(',') === 'auto,latest-aired,top-rated,recently-added,random', 'hero source offers every supported source');
    check(admin.querySelector('#shokoApiKey').value === '', 'API key field is empty and write-only');
    check(admin.querySelector('#shokoApiKey').placeholder.includes('stored'), 'stored key is indicated via placeholder');

    // Toggle the disabled section on via its row checkbox, give Shoko a new key and save.
    const nextUpRow = rows[1];
    const toggle = nextUpRow.querySelector('.shok-sec-actions input[type="checkbox"]');
    toggle.checked = true;
    toggle.dispatchEvent(new window.Event('change', { bubbles: true }));
    admin.querySelector('#shokoApiKey').value = 'new-shoko-key';
    admin.querySelector('#shokoBaseUrl').value = 'http://shoko.local:8111';
    admin.querySelector('#heroSource').value = 'top-rated';
    admin.querySelector('#heroLimit').value = '5';

    admin.querySelector('#shok-save').dispatchEvent(new window.MouseEvent('click', { bubbles: true }));
    await waitFor(() => requests.some((r) => r.type === 'PUT'), 'save request');
    const put = requests.find((r) => r.type === 'PUT');
    const body = JSON.parse(put.data);
    check(put.url.endsWith('Shokohome/Admin/Config'), 'save calls the admin configuration endpoint with PUT');
    check(body.Sections[1].Id === 'next-up' && body.Sections[1].Enabled === true, 'toggling a section is included in the saved payload');
    check(body.Shoko.BaseUrl === 'http://shoko.local:8111' && body.Shoko.ApiKey === 'new-shoko-key', 'edited Shoko settings are included in the saved payload');
    check(body.HomepageEnabled === true && body.HeroEnabled === true, 'global toggles are included in the saved payload');
    check(body.HeroSource === 'top-rated' && body.HeroLimit === 5, 'hero source and pool size are included in the saved payload');

    await waitFor(() => admin.querySelector('#shok-message').hidden === false, 'save confirmation message');
    check(admin.querySelector('#shok-message').textContent.includes('Settings saved'), 'a confirmation message is shown after saving');

    // Shoko connection test button.
    admin.querySelector('#shok-test').dispatchEvent(new window.MouseEvent('click', { bubbles: true }));
    await waitFor(() => admin.querySelector('#shok-test-result').textContent.includes('Connected'), 'connection test result');
    check(admin.querySelector('#shok-test-result').textContent.includes('Connected to Shoko Server'), 'connection test result is displayed');

    // Move a section down using the arrow buttons (reorder without drag and drop).
    const upButtons = admin.querySelectorAll('.shok-sec-actions .shok-iconbtn');
    upButtons[1].dispatchEvent(new window.MouseEvent('click', { bubbles: true }));
    await waitFor(() => admin.querySelectorAll('details.shok-section')[0].getAttribute('data-id') === 'next-up', 'reorder via arrow button');
    check(admin.querySelectorAll('details.shok-section')[0].getAttribute('data-id') === 'next-up', 'arrow buttons reorder sections');

    dom.window.close();
}

async function testNoScriptErrorsInConfigPage() {
    console.log('config page initializes with no uncaught errors');
    const dom = new JSDOM('<!doctype html><html><body></body></html>', { url: 'http://jellyfin.local/web/index.html#/configurationpage?name=shokohome', runScripts: 'dangerously' });
    const window = dom.window;
    const errors = [];
    window.addEventListener('error', (e) => errors.push(String(e.message || e.error)));
    window.ApiClient = {
        getUrl: (p) => 'http://jellyfin.local/' + p,
        ajax() { return new Promise(() => { /* never resolves: page stays in loading state */ }); }
    };
    const viewInfo = normalizeNewView(configHtml, true, window.document);
    window.document.body.appendChild(viewInfo.elem);
    for (const s of Array.from(viewInfo.elem.querySelectorAll('script'))) {
        try {
            window.eval(s.textContent);
        } catch (err) {
            errors.push(err.message);
        }
    }
    await sleep(150);
    check(errors.length === 0, 'no uncaught errors while loading', errors.join('; '));
    check(window.document.getElementById('shok-loading') !== null, 'loading placeholder is present while the request is pending');
    dom.window.close();
}

for (const test of [testConfigPageLoadsInDashboard, testNoScriptErrorsInConfigPage]) {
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
console.log('PASSED: all ' + passed + ' config page checks succeeded');
