# Pre-Show Prompt 1.3.0.0

A Jellyfin Server and Web 12.4.0 plugin for custom playback prompts. Each movie can have its own heading, message, button labels, optional follow-up messages and expiration. Movies are identified by Jellyfin item ID, so two adaptations with the same title can have different messages.

## Install through the Jellyfin catalog

Add **Pre-Show Prompt** in **Dashboard → Plugins → Repositories** using this URL after the first GitHub release.

```text
https://raw.githubusercontent.com/Sylar-exp/Jellyfin-PreshowPrompt/main/manifest.json
```

Open the catalog and install **Pre-Show Prompt**. Restart Jellyfin, hard-refresh the browser and fully reopen the official iOS app. In the Web console, `window.PreShowPrompt?.version` should return `1.3.0`. The release targets Jellyfin 12.4.0.0.

### Manual install or switch from an earlier manual installation

Stop Jellyfin and move any older Pre-Show Prompt plugin folder outside the plugins directory. Preserve `plugins/configurations/Jellyfin.Plugin.PreShowPrompt.xml` and leave Adult Content Guard in place. To switch to the catalog, start Jellyfin and follow the instructions above.

For a manual installation, download `PreShowPrompt-1.3.0.0.zip` from [GitHub Releases](https://github.com/Sylar-exp/Jellyfin-PreshowPrompt/releases). Extract its two files directly inside `plugins/Pre-Show Prompt_1.3.0.0/`. Keep one copy of the DLL installed. Restart the server and refresh the clients.

**Upgrading from 1.2 or earlier** keeps existing wording, scope, list membership and schedules. A nonempty legacy message starts as an enabled default. The scope now controls only that default. If the previous scope was **Episodes only**, active custom movie prompts will appear too.

The Web script is embedded in the DLL. Server-side middleware leaves Jellyfin Web files unchanged. The normal plugin configuration directory must be writable. In **Dashboard → Pre-Show Prompt**, **Enable playback prompts** is the master switch. It saves independently of drafts.

## Use only individual movie prompts

A new installation starts with playback prompts enabled and no default. On an existing installation, open **Defaults**, uncheck **Show a default prompt** and click **Save settings**. This preserves the shared text for later. **Clear default** followed by **Save settings** erases the shared text and turns the default off. Neither action changes individual movie prompts.

A movie that only uses the default plays without a prompt while the default is off. To give it an independent message, choose **Movies → Edit**, uncheck **Use the default wording and buttons** if checked, enter the movie's text and click **Save movie**.

## Use a shared message as well

In **Defaults**, check **Show a default prompt**, select the scope, enter the message and click **Save settings**. Only the message is required when using the default. Blank heading and button fields use the suggested labels shown in the editor. The two follow-up notifications are optional.

| Default scope | Where the shared message appears |
| --- | --- |
| Selected movies only | Listed movies using the default |
| Movies and episodes | Movies and episodes |
| Movies only | Movies |
| Episodes only | Episodes |
| All videos | Any video supported by the Web playback hook |

A custom prompt takes priority over every scope, including **Episodes only**. One playback request gets at most one dialog from this plugin. Paused or expired entries stay silent even when a broader default would otherwise apply. Turning off **Enable playback prompts** suppresses both kinds of prompts.

The DLL includes the Web client. It leaves Jellyfin's Web files on disk unchanged. The plugin configuration directory needs normal write access.

## Add a post-credits reminder

1. In **Movies**, search by title, pick the movie and its year from the dropdown, then press **Add & edit**. The first 50 matches are shown. Narrow the search for additional titles.
2. A tab named for that movie opens inside the dashboard. Click **Use post-credits reminder** or enter your own text. The preset changes the draft heading and question only. The button labels and optional notifications can also be customized.
3. Set **Stop showing this prompt at** or leave it blank. Use **Preview** to check the result with the movie's real metadata. Preview does not save, start playback, or run custom playback actions.
4. Press **Save movie**. Use **Back to movies** to edit another title. Each open tab retains its draft as you switch tabs on the same page. Save before leaving or reloading the dashboard.

To edit a listed title, choose **Edit** next to it. Choose **Close tab** to dismiss the editor. This keeps saved settings. **Remove** deletes the movie's settings and list membership after confirmation. The server rejects a stale save if another editor changed the same movie. Copy any edits you want to keep, then close and reopen its tab.

## Defaults, scope and expiration

- A movie saved with custom text keeps its own complete copy, including any blank follow-up messages. Changes on the **Defaults** tab leave these fields alone.
- Select **Use the default wording and buttons** to follow the current saved defaults while keeping the movie's individual schedule. The three-dot action **⋯ → Add to Pre-Show Prompt** saves membership immediately. A newly listed movie uses the default only if the default is on and its scope includes that movie. Otherwise it stays silent until you set a custom prompt.
- Uncheck **Enable for this movie** and save to pause one movie. An expired or paused entry suppresses the prompt even in an all-movies scope. Its text stays saved. Removing the entry instead lets the normal scope apply again.
- The date picker uses the administrator's local timezone. The server stores an absolute UTC timestamp and evaluates it at each playback request. The 7- and 30-day shortcuts use the current local time to the minute. Expiration affects new playback attempts. A dialog already open stays on screen. To resume, enable the movie, choose **No expiration** or a future date, and save.
- All viewers on supported clients share these settings. If Jellyfin assigns a different ID after reimporting a movie, add the new item and remove the unavailable entry.
- Use `{title}` and `{year}` in movie text. The global template also accepts `{series}` and `{episode}`. Unknown years and episode codes render as empty strings. All fields display as plain text.

## Example prompts

| Movie | Heading | Prompt text | Play / Cancel |
| --- | --- | --- | --- |
| A superhero movie | After the credits | Don’t forget there’s a scene after the credits! | Play movie / Go back |
| A new sequel | Spoiler warning | Have you watched the previous film? The opening of {title} reveals its ending. | I’m ready / Go back |

## Change the template in Visual Studio

Open `PreShowPrompt.sln` in Visual Studio with the .NET 10 SDK installed. The project and solution are at the repository root.

| File and location | What to edit |
| --- | --- |
| `Configuration/PluginConfiguration.cs`, the Enabled and DefaultEnabled properties | Fresh-install defaults. Saved dashboard settings override them. |
| `Web/prompt.js`, line 9, `onYes` | Code to run on the affirmative button. Return true to play. |
| `Web/prompt.js`, line 14, `onNo` | Code to run on the negative button. Return false to cancel. |
| `Web/prompt.js`, line 20, `shouldPrompt` | Which videos trigger the question. |
| `Web/prompt.js`, `format` and `ask` | Placeholder expansion, styling and modal behavior. |
| `Web/prompt.js`, `installMovieMenu` | Movie card and detail page menu actions. |
| `Plugin.cs` and `PromptController.cs` | Store selected movie IDs, check access, and expose the current movie’s match to playback. |
| `Configuration/configPage.html` | Dashboard fields, movie picker and preview. Update its help text if you change the actions. |

For example, this replacement for `onNo` tells the viewer which item was skipped.

```js
async function onNo(item, settings, deps) {
    notify(format('Skipped {title}.', item));
    return false;
}
```

The two hooks receive the media item, settings and Jellyfin Web dependencies. Either can await custom work. Only a literal `true` continues playback. Do not call Play again from a hook because that starts another confirmation. Escape, clicking the backdrop and navigation dismiss the prompt without running either button hook. Preview displays the configured notifications and skips custom hook code.

To restrict the existing scope to a specific series, add this to the top of `shouldPrompt` and replace the sample name.

```js
if (item.SeriesName !== 'Northbound') return false;
```

Jellyfin can supply partial metadata. For a rule that always needs a series name, also request `{series}` in the prompt or extend `needsDetails` inside `withMetadata` to fetch missing fields.

### Build and test

Select **Release → Build Solution**, or run the following from the solution directory.

```sh
dotnet build PreShowPrompt.sln -c Release
```

Copy `bin/Release/net10.0/Jellyfin.Plugin.PreShowPrompt.dll` into the plugin folder while the server is stopped. Restart and refresh clients. C# and embedded Web edits require a rebuild. Dashboard text changes take effect without one.

The optional browser regression test uses Python and Playwright. It runs locally with a simulated API. Set CHROMIUM_PATH to use your own Chromium executable.

```sh
python -m pip install playwright
python -m playwright install chromium
python tests/test_prompt.py
python tests/test_editor.py
```

## Publish a release

The [release guide](RELEASING.md) explains the four-part Git tag, workflow checks, catalog publication and retries. The first successful release populates the root manifest.

## Compatibility and behavior

- Designed for Web served by this Jellyfin instance and clients loading that Web app. Native players, casting, separately hosted Web clients and playback paths that skip Web interception can bypass it. This is an advisory prompt. Missing credentials or an unavailable settings API allow playback.
- The plugin has its own GUID, configuration, endpoints and Web registration. It can run without Adult Content Guard. If both apply, Adult Content Guard 1.6.1.0 runs first. Its approval does not skip this prompt. Change the `priority` value in the JS constructor to adjust ordering.
- Verified locally on Jellyfin Server/Web 12.4.0 with a custom base URL and read-only Web files. Tested in desktop and mobile-sized Chromium with Adult Content Guard installed. Verified independent custom prompts, an episode-only shared message, an all-video default, a blank default, master switch behavior, configuration persistence and rejection of non-admin changes. No physical iOS device was used.
- To fork a second copy that coexists with this template, give it a new assembly/namespace, GUID, display name, API route, page name, Web factory and DOM IDs. Keep references in C#, HTML and JS aligned.

The bootstrap middleware adapts the Adult Content Guard 1.6.1.0 integration. Distributed under GPL-3.0, see LICENSE. Jellyfin is a trademark of its respective owners. This is an independent plugin.
