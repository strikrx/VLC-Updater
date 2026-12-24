# Dependencies

Checked December 23, 2026. Change a version, then change its row here.

| Dependency | Version | Where it is set | Who tells you about updates |
|---|---|---|---|
| Microsoft.WindowsAppSDK (includes WinUI 3) | `2.7.2` | `Directory.Packages.props` | Dependabot |
| Microsoft.Windows.SDK.BuildTools | `10.0.28000.3231` | `Directory.Packages.props` | Dependabot |
| .NET SDK (workflow takes `11.x`) | `11.0.101` | `.github/workflows/build.yml` | Dependency watch |
| Inno Setup (7.2.0-preview-1; newest stable is 7.1.1) | `is-7_2_0_0` | `INNO_VERSION`, `INNO_TAG` in `build.yml` | Dependency watch |
| actions/checkout, setup-dotnet, cache, upload-artifact | `@main` (unpinned) | workflows | Nothing to update |
| Pillow, NumPy (only for `tools/make_icons.py`) | unpinned | local `pip install` | Nothing to update |
| Windows target SDK / minimum | `10.0.26100.0` | `VlcUpdater.csproj` | Manual, see below |

**October 12, 2027:** support for builds below 26300 (26H2) ends. The app and setup enforce this by date. After it,
also raise `TargetFramework`, the two minimum versions in the csproj and `MinVersion` in `installer.iss` to 26300.
