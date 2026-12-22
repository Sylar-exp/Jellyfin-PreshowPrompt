# Publishing Pre-Show Prompt

The workflow targets [Sylar-exp/Jellyfin-PreshowPrompt](https://github.com/Sylar-exp/Jellyfin-PreshowPrompt). Keep the project at the repository root. The plugin has its own GUID and catalog. Adult Content Guard is independent.

## First release

1. Start from an up-to-date clone of `main`. Apply the supplied patch with `git apply --index`, or copy the complete GitHub-ready source into the clone, including the hidden `.github` folder, and stage it. Use only one method.
2. Review the staged files. Include the root `manifest.json` initialized to `[]` for the first release. This avoids advertising an unavailable download. Keep this file and its live contents for future releases.
3. Ensure GitHub Actions can run. The release job requests **Contents: write** for the release and manifest commit. The account pushing the workflow must be able to update workflow files.
4. Run the following commands from the repository root after staging the changes.

```sh
git diff --cached --stat
git commit -m "Prepare Pre-Show Prompt 1.3.0.0 and Jellyfin catalog"
git push origin main
git tag -a v1.3.0.0 -m "Pre-Show Prompt 1.3.0.0"
git push origin v1.3.0.0
```

5. Open **Actions → Build and publish Jellyfin plugin**. The tag must point to a commit on `main`. The build validates versions, compiles the DLL, runs Chromium and packaging tests and creates a flat plugin ZIP. The publish job uploads the versioned asset, downloads it for byte comparison and updates only this plugin's catalog entry. It uses the built-in GitHub token.
6. Check the run summary, [release ZIP](https://github.com/Sylar-exp/Jellyfin-PreshowPrompt/releases/download/v1.3.0.0/PreShowPrompt-1.3.0.0.zip) and [raw manifest](https://raw.githubusercontent.com/Sylar-exp/Jellyfin-PreshowPrompt/main/manifest.json). The JSON should list version `1.3.0.0`, target ABI `12.4.0.0` and a matching ZIP checksum. Allow for GitHub's raw content cache. Add the raw URL to Jellyfin.

## Updates and retries

- Update `Version`, `AssemblyVersion` and `FileVersion` in the project, the three-part version in `Web/prompt.js`, the `## A.B.C.D` heading and notes in `RELEASE_NOTES.md`, and the README. Keep the GUID stable.
- Commit to main and push a new `vA.B.C.D` tag. Publish one tag at a time. The repository URL stays the same.
- Retry a failed run through Actions, or use **Run workflow** on main with the original, existing tag. An existing release asset is reused. The workflow refuses a conflicting checksum, URL or ABI, and uses the current file SHA to avoid overwriting a simultaneous manifest edit. Resolve branch rules or permissions before retrying. Publish changed binaries under a new version.
- If using the automatic workflow, keep any locally built catalog files out of the repository. Every catalog checksum belongs to one exact ZIP, including its timestamps.

## Local packaging

With Python 3.12 and .NET 10, run these commands from the root. The output goes to `dist/`.

```sh
dotnet build Jellyfin.Plugin.PreShowPrompt.csproj -c Release
python tools/package.py --owner Sylar-exp --output dist
python tools/package.py --existing-zip dist/PreShowPrompt-1.3.0.0.zip --source-url https://github.com/Sylar-exp/Jellyfin-PreshowPrompt/releases/download/v1.3.0.0/PreShowPrompt-1.3.0.0.zip --owner Sylar-exp --manifest-history manifest.json --output dist
```

For entirely manual publication, use a single release process. Upload this exact ZIP to the versioned release, verify the download and commit its matching generated manifest to the root. Do not race the tag workflow. The flat ZIP contains `Jellyfin.Plugin.PreShowPrompt.dll` and `meta.json`. GitHub's source archives cannot be installed by Jellyfin.
