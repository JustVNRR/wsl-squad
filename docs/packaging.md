# Packaging and Releases

WSL Squad ships as a self-contained `win-x64` bundle packaged with
[Velopack](https://velopack.io/). Both the GUI (`wsl-squad.gui.exe`) and the
CLI (`wsl-squad.cli.exe` via `wsl-squad.cmd`) share the same installation
directory and update together.

## Installation and Auto-Updates

- **Installer (`WslSquad-win-Setup.exe`)**: installs per-user into
  `%LOCALAPPDATA%\WslSquad\current\` with no administrator elevation or separate
  .NET runtime required.
- **User `PATH`**: on install and update, Velopack hooks register
  `%LOCALAPPDATA%\WslSquad\current` in the user `PATH` so `wsl-squad` is
  available in new terminals, and remove it on uninstall.
- **User data**: packs, recipes, themes, languages, and configuration stay in
  `%LOCALAPPDATA%\wsl-squad` and are preserved across updates and uninstalls.
- **Background updates**: when installed via the setup executable, the GUI
  checks GitHub Releases in the background and downloads delta `.nupkg` updates.
  When an update is ready, an **Update** button appears in the main window
  header to restart and apply it.
- **Portable (`WslSquad-win-Portable.zip`)**: extracts and runs anywhere without
  installation or automatic updates.

### Upgrading from Inno Setup (`v0.1.0`)

Earlier releases used Inno Setup (`wsl-squad-setup.exe`). Uninstall the old
entry once (**Settings → Apps → WSL Squad → Uninstall**), then run
`WslSquad-win-Setup.exe`. Your data in `%LOCALAPPDATA%\wsl-squad` is kept.

## Building and Packaging Locally

Prerequisites:

- **.NET 10 SDK** (see `global.json`).
- **Velopack CLI (`vpk`)**: restored automatically from `dotnet-tools.json`.

Publish the self-contained binaries only:

```powershell
.\scripts\publish-win-x64.ps1 -Version 0.2.0
```

Output is written to `artifacts\publish\win-x64\`.

Build the full Velopack installer, portable archive, and release metadata:

```powershell
.\scripts\pack-velopack-win-x64.ps1 -Version 0.2.0
```

Output is written to `artifacts\releases\win-x64\`:

- `WslSquad-win-Setup.exe`
- `WslSquad-win-Portable.zip`
- `WslSquad-<version>-full.nupkg`
- `releases.win.json` / `assets.win.json` / `RELEASES`

To generate binary delta packages (`.nupkg`) against the latest GitHub Release:

```powershell
.\scripts\pack-velopack-win-x64.ps1 `
  -Version 0.2.0 `
  -RepoUrl https://github.com/JustVNRR/wsl-squad
```

## GitHub Releases and Signing

The [release workflow](../.github/workflows/release.yml) runs on `windows-latest`:

- **Automatic trigger**: pushing a SemVer tag matching `v*.*.*`:

  ```powershell
  git tag v0.2.0
  git push origin v0.2.0
  ```

- **Manual trigger**: **Actions → release → Run workflow** (`workflow_dispatch`)
  with the target version (for example `0.2.0`).

The workflow runs the full test suite in `Release`, downloads the previous
release to compute delta packages, packs the artifacts, and publishes them to
GitHub Releases via `dotnet vpk upload github`.

### Optional Code Signing

If both repository secrets are configured, `vpk pack` signs the binaries and
installer automatically via `--signParams`:

- `SIGNING_CERTIFICATE` — base64-encoded `.pfx` certificate
- `SIGNING_PASSWORD` — certificate password
