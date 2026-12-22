/* Pre-Show Prompt for Jellyfin Web 12.4. No external dependencies. */
(function (root) {
    'use strict';
    if (root.PreShowPromptWebPlugin) return;

    // ===== CUSTOMIZE PLAYBACK HERE =====
    // Return true to continue the original request, false to cancel it.
    // Both hooks may await additional work. Never call play() here (it recurses).
    async function onYes(item, settings, deps) {
        notify(format(settings.YesResponse, item));
        return true;
    }

    async function onNo(item, settings, deps) {
        notify(format(settings.NoResponse, item));
        return false;
    }

    // Add your own condition here for a custom trigger.
    function shouldPrompt(item, settings) {
        if (!settings.Enabled) return false;
        switch (settings.Scope) {
            case 'SelectedMovies': return item.Type === 'Movie' && settings.IsSelected === true;
            case 'Episodes': return item.Type === 'Episode';
            case 'Movies': return item.Type === 'Movie';
            case 'AllVideos': return true;
            default: return item.Type === 'Movie' || item.Type === 'Episode';
        }
    }
    // ===== END CUSTOM PLAYBACK LOGIC =====

    function format(text, item) {
        const number = n => String(n).padStart(2, '0');
        const values = {
            title: item.Name || 'this video',
            series: item.SeriesName || item.Name || 'this video',
            episode: item.Type === 'Episode' && item.IndexNumber != null
                ? (item.ParentIndexNumber != null ? 'S' + number(item.ParentIndexNumber) : '') + 'E' + number(item.IndexNumber) : '',
            year: item.ProductionYear || ''
        };
        return String(text || '').replace(/\{(title|series|episode|year)\}/g, (_, key) => values[key]);
    }

    function notify(text) {
        if (!text) return;
        document.getElementById('psp-note')?.remove();
        const note = document.createElement('div');
        note.id = 'psp-note';
        note.setAttribute('role', 'status');
        note.style.cssText = 'position:fixed;bottom:12%;left:50%;transform:translateX(-50%);max-width:80vw;padding:12px 18px;border-radius:10px;background:#1c3041;color:white;z-index:2147483647;overflow-wrap:anywhere;pointer-events:none;box-shadow:0 3px 14px #0005';
        note.textContent = text;
        document.body.append(note);
        setTimeout(() => note.remove(), 3000);
    }

    function ask(item, settings) {
        if (document.getElementById('psp-dialog')) throw new Error('Prompt already open');
        const dialog = document.createElement('dialog');
        dialog.id = 'psp-dialog';
        dialog.setAttribute('aria-labelledby', 'psp-heading');
        dialog.setAttribute('aria-describedby', 'psp-message');
        // Only static markup here. All administrator and media text uses textContent.
        dialog.innerHTML = `
            <style>
            #psp-dialog {box-sizing:border-box;width:min(440px,92vw);max-height:85vh;overflow:auto;padding:clamp(18px,5vw,28px);background:#152331;color:#f4f8fc;border:1px solid #ffffff24;border-radius:16px;box-shadow:0 22px 70px #0007;text-align:start;overflow-wrap:anywhere;font:inherit}
            #psp-dialog::backdrop {background:rgba(3,8,15,.72)}
            #psp-dialog h2 {margin:0 0 10px;color:inherit;font-size:1.32em;line-height:1.25;font-weight:600}
            #psp-dialog p {white-space:pre-wrap;color:#d5e0ea;margin:0 0 24px;line-height:1.5}
            #psp-dialog footer {display:flex;flex-wrap:wrap;justify-content:flex-end;gap:12px}
            #psp-dialog button {cursor:pointer;background:#2c4051;color:#fff;border:none;border-radius:9px;font:inherit;font-weight:600;min-height:46px;padding:10px 17px;max-width:100%;white-space:normal;overflow-wrap:anywhere}
            #psp-dialog button[data-answer=yes] {background:#52ceef;color:#062635}
            #psp-dialog button:hover {filter:brightness(1.12)}
            #psp-dialog button:focus-visible {outline:2px solid #fff;outline-offset:3px}
            @media(max-width:480px){#psp-dialog button{flex:1 1 120px}}
            </style>
            <h2 id="psp-heading"></h2><p id="psp-message"></p>
            <footer><button type="button" data-answer="no" autofocus></button>
            <button type="button" data-answer="yes"></button></footer>`;
        const set = (selector, value) => {
            const el = dialog.querySelector(selector);
            el.textContent = format(value, item);
            return el;
        };
        set('h2', settings.Heading);
        set('p', settings.Message);
        const no = set('[data-answer=no]', settings.NoLabel);
        const yes = set('[data-answer=yes]', settings.YesLabel);
        return new Promise((resolve, reject) => {
            const originalFocus = document.activeElement;
            let done = false;
            function finish(answer) {
                if (done) return;
                done = true;
                root.removeEventListener('hashchange', dismiss);
                root.removeEventListener('pagehide', dismiss);
                if (dialog.open) dialog.close();
                dialog.remove();
                if (originalFocus?.isConnected) originalFocus.focus?.({ preventScroll: true });
                resolve(answer);
            }
            const dismiss = () => finish('dismiss');
            no.onclick = () => finish('no');
            yes.onclick = () => finish('yes');
            dialog.oncancel = event => { event.preventDefault(); dismiss(); };
            dialog.onclose = dismiss;
            dialog.onkeydown = event => {
                event.stopPropagation();
                if (event.key === 'Escape') { event.preventDefault(); dismiss(); }
                if (event.key === 'ArrowLeft') no.focus();
                if (event.key === 'ArrowRight') yes.focus();
            };
            dialog.onclick = event => {
                if (event.target !== dialog) return;
                const b = dialog.getBoundingClientRect();
                if (event.clientX < b.left || event.clientX > b.right ||
                    event.clientY < b.top || event.clientY > b.bottom) dismiss();
            };
            document.body.append(dialog);
            try {
                dialog.showModal();
                root.addEventListener('hashchange', dismiss);
                root.addEventListener('pagehide', dismiss);
            } catch (error) {
                dialog.remove();
                reject(error);
            }
        });
    }

    async function getJson(client, token, route, body) {
        const controller = new AbortController();
        const timeout = setTimeout(() => controller.abort(), 5000);
        try {
            const response = await fetch(client.getUrl(route), {
                ...(body ? { method: 'PUT', body: JSON.stringify(body) } : {}),
                headers: { ...(body ? { 'Content-Type': 'application/json' } : {}), Authorization: 'MediaBrowser Token="' + encodeURIComponent(token) + '"' },
                cache: 'no-store', signal: controller.signal
            });
            if (!response.ok) throw new Error('HTTP ' + response.status);
            return await response.json();
        } finally {
            clearTimeout(timeout);
        }
    }

    async function loadSettings(client, token, itemId) {
        const data = await getJson(client, token, 'PreShowPrompt/Settings?itemId=' + encodeURIComponent(itemId));
        // Accept Jellyfin's PascalCase and camelCase serializers.
        const settings = {};
        for (const key of ['Enabled','Scope','IsSelected','Heading','Message','YesLabel','NoLabel','YesResponse','NoResponse'])
            settings[key] = data[key] ?? data[key[0].toLowerCase() + key.slice(1)];
        // A disabled result deliberately contains no text or metadata.
        if (settings.Enabled === false) return settings;
        if (typeof settings.Enabled !== 'boolean' || ['Heading','Message','YesLabel','NoLabel']
            .some(key => typeof settings[key] !== 'string' || !settings[key].trim()))
            throw new Error('Missing prompt settings');
        return settings;
    }

    // Jellyfin's queue sometimes supplies a minimal item with only a title and ID.
    async function withMetadata(item, settings, client, token, user) {
        const text = Object.values(settings).join(' ');
        const needsDetails = !item.Type || !item.Name ||
            (text.includes('{year}') && item.ProductionYear == null) ||
            (item.Type === 'Episode' && (
                (text.includes('{series}') && !item.SeriesName) ||
                (text.includes('{episode}') && (item.IndexNumber == null || item.ParentIndexNumber == null))));
        if (!needsDetails || !user) return item;
        try {
            const route = 'Users/' + encodeURIComponent(user) + '/Items/' + encodeURIComponent(item.Id);
            const details = await getJson(client, token, route);
            return { ...item, ...details };
        } catch {
            return item; // Missing metadata should not suppress a usable prompt.
        }
    }

    // Hook only Jellyfin's movie overflow sheet, on both a card and a detail page.
    function installMovieMenu(deps) {
        let pending = null;
        const normalize = id => String(id || '').replace(/-/g, '').toLowerCase();
        const current = () => deps.ServerConnections.currentApiClient();
        const active = ctx => current() === ctx.client && ctx.client.accessToken() === ctx.token &&
            ctx.client.getCurrentUserId() === ctx.user && root.location.hash === ctx.hash;
        const sheets = () => Array.from(document.querySelectorAll('.actionSheet'));
        const observer = new MutationObserver(render);
        function reset() {
            if (pending) clearTimeout(pending.timeout);
            pending = null;
            observer.disconnect();
        }
        function render() {
            const ctx = pending;
            if (!ctx?.state || !active(ctx)) return;
            const sheet = sheets().find(el => !ctx.existing.has(el) && el.classList.contains('opened') &&
                el.querySelector('[data-id="addtocollection"],[data-id="edit"],[data-id="addtoplaylist"],[data-id="editimages"]'));
            const list = sheet?.querySelector('.actionSheetScroller');
            if (!list || list.querySelector('[data-psp-movie]')) return;
            reset();
            const add = !ctx.state.selected;
            const button = document.createElement('button');
            button.type = 'button';
            button.className = 'listItem listItem-button actionSheetMenuItem';
            button.dataset.pspMovie = ctx.id;
            const icon = document.createElement('span');
            icon.className = 'material-icons listItemIcon ' + (add ? 'playlist_add' : 'playlist_remove');
            icon.setAttribute('aria-hidden', 'true');
            const text = document.createElement('span');
            text.className = 'listItemBody actionSheetItemText';
            text.textContent = add ? 'Add to Pre-Show Prompt' : 'Remove from Pre-Show Prompt';
            button.append(icon, text);
            button.addEventListener('click', async () => {
                if (!active(ctx)) return;
                if (!add && ctx.state.prompt && !root.confirm('Remove “' + ctx.state.title +
                    '” and its saved prompt and expiration?')) return;
                try {
                    const result = await getJson(ctx.client, ctx.token, ctx.route, { selected: add, revision: ctx.state.revision });
                    if (active(ctx) && result.selected === add) {
                        notify((add ? 'Added to Pre-Show Prompt • ' : 'Removed from Pre-Show Prompt • ') +
                            (result.title || ctx.state.title) + (result.year ? ' (' + result.year + ')' : ''));
                    }
                } catch {
                    if (active(ctx)) notify('Could not update Pre-Show Prompt. Check the list in the dashboard.');
                }
            }, { once: true });
            const anchor = list.querySelector('[data-id="addtocollection"],[data-id="addtoplaylist"]');
            if (anchor) anchor.after(button);
            else list.append(button);
        }
        document.addEventListener('click', event => {
            reset();
            if (!(event.target instanceof Element)) return;
            const detail = event.target.closest('#itemDetailPage .btnMoreCommands');
            const card = event.target.closest('[data-action="menu"]')?.closest('[data-type="Movie"][data-id]');
            if (!detail && !card) return;
            const query = new URLSearchParams(root.location.hash.split('?')[1] || root.location.search);
            const id = normalize(detail ? query.get('id') : card.dataset.id);
            const server = detail ? query.get('serverId') : card.dataset.serverid;
            const client = current();
            if (!client || !/^[a-f0-9]{32}$/.test(id) ||
                (server && normalize(server) !== normalize(client.serverInfo?.()?.Id))) return;
            const token = client.accessToken();
            const user = client.getCurrentUserId();
            if (!token || !user) return;
            const ctx = { id, client, user, token, hash: root.location.hash, existing: new Set(sheets()),
                route: 'PreShowPrompt/Admin/Movies/' + id, timeout: setTimeout(reset, 8000) };
            pending = ctx;
            // Server authorization and type checks are authoritative, even on a detail page.
            Promise.resolve().then(async () => {
                if (client.getCurrentUser && !(await client.getCurrentUser())?.Policy?.IsAdministrator) {
                    if (pending === ctx) reset();
                    return;
                }
                if (pending !== ctx || !active(ctx)) return;
                const state = await getJson(client, token, ctx.route);
                if (pending !== ctx || state.id !== id || !active(ctx)) return;
                ctx.state = state;
                observer.observe(document.documentElement, { childList: true, subtree: true,
                    attributes: true, attributeFilter: ['class'] });
                render();
            }).catch(() => { if (pending === ctx) reset(); });
        }, true);
        root.addEventListener('hashchange', reset);
    }

    root.PreShowPromptWebPlugin = async () => class PreShowPromptWebPlugin {
        constructor(deps) {
            this.id = '49dcc85c-da58-4aba-abdd-4349b7896074-web';
            this.name = 'Pre-Show Prompt';
            this.type = 'preplayintercept';
            this.priority = -90;
            this.deps = deps;
            this.pending = false;
            if (!root.PreShowPrompt?.registered) installMovieMenu(deps);
            root.PreShowPrompt = {
                registered: true,
                version: '1.3.0',
                preview: async (settings, item) => {
                    const answer = await ask(item, settings);
                    if (answer === 'yes') notify(format(settings.YesResponse, item));
                    if (answer === 'no') notify(format(settings.NoResponse, item));
                    return answer; // Never run custom actions during preview.
                }
            };
        }

        async intercept(options) {
            let item = options?.item;
            if (!item?.Id || (options.mediaType || item.MediaType) !== 'Video') return;
            if (this.pending) throw new Error('A playback confirmation is already pending');
            const connections = this.deps.ServerConnections;
            const client = item.ServerId ? connections.getApiClient(item.ServerId) : connections.currentApiClient();
            const token = client?.accessToken();
            if (!token) return;
            const user = client.getCurrentUserId?.();
            const active = connections.currentApiClient();
            const initialUrl = root.location.href;
            const checkSession = () => {
                if (client.accessToken() !== token || client.getCurrentUserId?.() !== user ||
                    connections.currentApiClient() !== active || root.location.href !== initialUrl)
                    throw new Error('Playback context changed');
            };
            this.pending = true;
            try {
                let settings;
                try {
                    settings = await loadSettings(client, token, item.Id);
                } catch (error) {
                    checkSession();
                    // Advisory prompt. A server error should not disable the library.
                    console.warn('[Pre-Show Prompt] Settings unavailable. Allowing playback.', error);
                    return;
                }
                checkSession();
                if (!settings.Enabled || (settings.Scope === 'SelectedMovies' && !settings.IsSelected)) return;
                item = await withMetadata(item, settings, client, token, user);
                checkSession();
                if (!shouldPrompt(item, settings)) return;
                this.deps.loading?.hide?.();
                const answer = await ask(item, settings);
                checkSession();
                const play = answer === 'yes' ? await onYes(item, settings, this.deps)
                    : answer === 'no' ? await onNo(item, settings, this.deps) : false;
                checkSession();
                // Jellyfin continues on a resolved promise, even if its value is false.
                if (play !== true) throw new Error('Pre-Show Prompt declined');
            } finally {
                this.pending = false;
            }
        }
    };
})(window);
