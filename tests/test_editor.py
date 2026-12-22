"""Dashboard regression test. Uses Chromium and in-memory sample data, no server."""
import os
from pathlib import Path
from playwright.sync_api import sync_playwright, expect

root = Path(__file__).resolve().parents[1]
with sync_playwright() as playwright:
    browser = playwright.chromium.launch(executable_path=os.getenv('CHROMIUM_PATH') or None)
    page = browser.new_page(viewport={'width': 390, 'height': 844}, timezone_id='America/Los_Angeles')
    page.set_default_timeout(4000)
    page.evaluate("""() => {
        const movies = ['a','b'].map((id, i) => ({Id:id,Name:'Amber Harbor',ProductionYear:2021+i*3}));
        window.records = {};
        window.config = {Scope:'SelectedMovies', Enabled:true, Heading:'Watch?', Message:'Play {title}?',
            YesLabel:'Play', NoLabel:'Cancel', YesResponse:'', NoResponse:''};
        window.ApiClient = {
            getPluginConfiguration: async () => config,
            updatePluginConfiguration: async (_, next) => { window.config = next; },
            getCurrentUserId: () => 'admin', accessToken: () => 'sample', getUrl: route => route,
            getItems: async () => ({Items:movies})
        };
        window.fetch = async (route, options) => {
            if (route.endsWith('/Enabled')) {
                config.Enabled = JSON.parse(options.body).enabled;
                return { ok: true, json: async () => ({enabled:config.Enabled}) };
            }
            if (route.endsWith('/Default')) {
                for (const [key,value] of Object.entries(JSON.parse(options.body)))
                    config[key[0].toUpperCase()+key.slice(1)] = value;
                return { ok:true, json:async()=>({saved:true}) };
            }
            const id = route.split('/')[3];
            if (!id) return {ok:true,json:async()=>Object.values(records)};
            const m = movies.find(i=>i.Id === id);
            const row = records[id] || {id,title:m.Name,year:m.ProductionYear,selected:false,
                enabled:true,revision:'new',useDefault:true,expiresAt:0,expired:false};
            if (options.method === 'PUT') {
                const change = JSON.parse(options.body);
                if (change.revision !== row.revision) return {status:409,ok:false};
                records[id] = {...row,...change,selected:true,revision:'saved',prompt:change,
                    expired:!!change.expiresAt && change.expiresAt<=Date.now()/1000};
            }
            return {ok:true,json:async()=>records[id] || row};
        };
    }""")
    page.set_content((root/'Configuration/configPage.html').read_text())
    loc = page.locator
    def edit(key):
        loc('#psp-results').select_option(key)
        loc('#psp-add').click()
        panel = loc('#psp-film-' + key)
        expect(panel).to_be_visible()
        return panel

    def save(panel):
        panel.locator('[type=submit]').click()
        expect(panel.locator('[data-act=status]')).to_contain_text('Saved for')

    loc('#psp-defaults-tab').click()
    expect(loc('#psp-DefaultEnabled')).to_be_checked()
    loc('#psp-Message').fill('Draft')
    loc('#psp-Enabled').uncheck()
    page.wait_for_function('!config.Enabled')
    assert page.evaluate('config.Message') == 'Play {title}?'
    loc('#psp-Enabled').check()
    page.wait_for_function('config.Enabled')
    loc('#psp-clear').click()
    expect(loc('#psp-defaultFields')).to_be_hidden()
    loc('#psp-form [type=submit]').click()
    page.wait_for_function('config.DefaultEnabled === false && config.Message === ""')
    loc('#psp-movies-tab').click()
    a = edit('a')
    expect(a.locator('textarea')).to_have_value('')
    expect(a.locator('[name=shared]')).to_be_disabled()
    a.locator('[data-act=credits]').click()
    a.locator('[name=expiry]').fill('2035-12-01T14:30')
    loc('#psp-movies-tab').click()
    assert page.evaluate('Object.keys(records).length') == 0
    b = edit('b')
    b.locator('textarea').fill('A separate spoiler warning')
    save(b)
    loc('#psp-film-a-tab').click()
    expect(a.locator('textarea')).to_have_value('Don’t forget there’s a scene after the credits!')
    save(a)
    assert page.evaluate('new Date(records.a.expiresAt*1000).toISOString()') == '2035-12-01T22:30:00.000Z'
    assert page.evaluate('records.b.message') == 'A separate spoiler warning'
    a.locator('[data-days="0"]').click()
    save(a)
    page.wait_for_function('records.a.expiresAt === 0')
    assert page.evaluate('config.Message') == ''
    loc('#psp-defaults-tab').click()
    loc('#psp-DefaultEnabled').check()
    assert not loc('#psp-Message').evaluate('input => input.checkValidity()')
    loc('#psp-Message').fill('Default for episodes only')
    loc('#psp-Scope').select_option('Episodes')
    loc('#psp-form [type=submit]').click()
    page.wait_for_function('config.DefaultEnabled && config.Scope === "Episodes"')
    assert page.evaluate('records.b.message') == 'A separate spoiler warning'
    loc('#psp-DefaultEnabled').uncheck()
    loc('#psp-form [type=submit]').click()
    page.wait_for_function('!config.DefaultEnabled')
    assert page.evaluate('config.Message') == 'Default for episodes only'
    assert len(page.context.pages) == 1
    browser.close()
    print('PASS master, optional default, episode scope, separate movie tabs, drafts, independent save, local time conversion, no expiration')
