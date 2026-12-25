# Releasing Phonexis

Phonexis finds its own updates on GitHub Releases (`Phonexis.Core/Updates`). Every copy from 3.0.2 on reads
`releases/latest` at startup, so what you publish there is what people are offered.

## Checklist

1. Bump the version in **all four places** (a test fails if they differ):
   `src/Phonexis/Phonexis.csproj` (`Version`, `FileVersion`), `src/Phonexis.Core/Phonexis.Core.csproj`,
   `AppInfo.Version` in `src/Phonexis/App.xaml.cs`, `#define AppVersion` in `build/installer/Phonexis.iss`.
2. Move the `Unreleased` notes in `CHANGELOG.md` under the new version.
3. `dotnet test tests/Phonexis.Tests` (and `PHONEXIS_LIVE_TESTS=1` for the real YouTube and GitHub checks).
4. `build\build_installer.bat` → `dist\Phonexis-Setup-<ver>.exe` and `dist\Phonexis.exe`.
   The setup is about 64 MB; a much smaller one is a broken build.
5. Tag `v<ver>` and publish a **non-prerelease** GitHub release with both files attached.
   Prereleases are ignored by the update check, so use one to test a build without offering it.

## Asset names

The update check picks the file for each machine from its name. Keep to these patterns:

| System | File | Picked for |
|---|---|---|
| Windows | `Phonexis-Setup-<ver>.exe` | installed copies (an `unins000.exe` sits next to the app) |
| Windows | `Phonexis.exe` | portable copies |
| macOS (future) | `Phonexis-<ver>-osx-arm64.dmg`, `Phonexis-<ver>-osx-x64.dmg` | Apple silicon / Intel Macs |
| Linux (future) | `Phonexis-<ver>-linux-x64.AppImage`, `Phonexis-<ver>-linux-arm64.AppImage` (or `.deb` / `.rpm`) | x64 / arm64 |

Rules the picker follows:
- **Operating system:** taken from the name (`win`, `.exe`, `.msi` / `osx`, `macos`, `.dmg`, `.pkg` / `linux`, `.AppImage`, `.deb`, `.rpm`).
- **CPU:** `x64` / `amd64` / `x86_64`, or `arm64` / `aarch64`. A file that names no CPU counts as x64, as today's Windows builds do.
- **Installer or portable:** `setup`, `install`, `.msi`, `.pkg`, `.dmg`, `.deb` and `.rpm` are installers; anything else is portable.
- **No match:** when nothing fits a machine, the banner opens the release page instead of a file.

## Next step: installing updates by itself

Today Phonexis tells people about an update and downloads the right file; installing is still up to them.
Velopack (backlog item ux5.10) can download and apply updates in place on Windows, macOS and Linux.
When it lands, keep `Phonexis.Core/Updates` as the "is there something newer" check and the asset names above.
