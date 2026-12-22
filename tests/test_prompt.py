"""Exercise the actual embedded client with a simulated Jellyfin API and Chromium."""
import os
from pathlib import Path
from playwright.sync_api import sync_playwright, expect

script = Path(__file__).resolve().parents[1] / 'Web/prompt.js'
with sync_playwright() as playwright:
    browser = playwright.chromium.launch(executable_path=os.getenv('CHROMIUM_PATH') or None)
    page = browser.new_page(viewport={'width': 360, 'height': 700})
    page.set_default_timeout(3000)
    page.set_content('<button id="launch">Play</button>')
    page.add_script_tag(path=script)
    page.evaluate("""async () => {
        const Plugin = await PreShowPromptWebPlugin();
        window.account = 'sample';
        const client = {getUrl: p=>p, accessToken: ()=>'test', getCurrentUserId: ()=>account};
        const plugin = new Plugin({ ServerConnections: {currentApiClient: ()=>client} });
        window.settings = {Enabled:true, Scope:'MoviesAndEpisodes', Heading:'Watch {series}?',
            Message:'{episode} {title}', YesLabel:'Start', NoLabel:'Later', NoResponse:'Skipped {title}'};
        window.fetch = async path => ({ ok: !window.fail, status: 503, json: async () =>
            path.includes('/Settings?itemId=') ? settings : {SeriesName:'Northbound',IndexNumber:3,ParentIndexNumber:1} });
        const item = {Id:'1', MediaType:'Video', Name:'<b>Pilot</b>', Type:'Episode'};
        window.play = (overrides={}) => plugin.intercept({item:{...item,...overrides}}).then(()=>true,()=>false);
        window.start = () => { window.result = play(); };
    }""")
    run = page.evaluate
    dialog = page.locator('#psp-dialog')
    run('start()')
    expect(dialog).to_be_visible()
    expect(page.locator('#psp-heading')).to_have_text('Watch Northbound?')
    expect(page.locator('#psp-message')).to_have_text('S01E03 <b>Pilot</b>')
    assert not page.locator('#psp-message b').count()
    assert not run('play()')  # A second Play cannot slip through.
    page.get_by_text('Later', exact=True).click()
    assert not run('result')
    expect(page.locator('#psp-note')).to_have_text('Skipped <b>Pilot</b>')
    run('start()')
    page.get_by_text('Start', exact=True).click()
    assert run('result')
    run('start()')
    expect(dialog).to_be_visible()
    page.keyboard.press('Escape')
    assert not run('result')
    run('start()')
    expect(dialog).to_be_visible()
    run("account = 'someone-else'")
    page.get_by_text('Start', exact=True).click()
    assert not run('result')
    assert run("play({MediaType:'Audio'})")
    assert run("settings.Scope='SelectedMovies'; settings.IsSelected=false; play({Type:'Movie'})")
    assert run("settings.IsSelected=true; play()")
    run("window.matched = play({Type:'Movie'}) ; void 0")
    expect(dialog).to_be_visible()
    page.get_by_text('Later', exact=True).click()
    assert not run('matched')
    assert run("settings.Scope='Movies'; play()")
    run("window.backup = settings; window.settings = {Enabled:false}")
    assert run("play({Type:'Movie'})")
    run("window.settings=backup")
    assert run("settings.Enabled=false; play({Type:'Movie'})")
    assert run("settings.Enabled=true; window.fail=true; play({Type:'Movie'})")
    expect(dialog).to_have_count(0)
    browser.close()
    print('PASS prompt, metadata, literal text, overlap, both choices, dismissal, account change, scope and unavailable API')
