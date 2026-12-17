# Packaging CatX for Windows

CatX uses a self-contained .NET 8 publish and an Inno Setup installer. The resulting installer works on 64-bit Windows 11, installs for the current user without requiring administrator privileges, creates an uninstall entry, and can create Start Menu and desktop shortcuts.

## Prerequisites

- Windows 11
- .NET 8 SDK
- [Inno Setup 6](https://jrsoftware.org/isdl.php)

## Build the installer

From the repository root:

```powershell
.\installer\Build-Installer.ps1
```

The script verifies the realistic frame manifest and all expected files, runs the Release tests, publishes a self-contained single-file `win-x64` build to `publish\CatX`, verifies the PDF user guide, compiles `installer\CatX.iss`, and creates the end-user ZIP package. Finish the Blender render before packaging; see [Animated cats](ANIMATED_CATS.md). Only rendered frames are embedded; users do not need Blender or the source model.

The finished outputs are:

- `dist\CatX-Setup-1.5.0.exe` - standalone installer.
- `dist\CatX-Windows11-1.5.0.zip` - distribution package containing a root-level `Setup.exe`, the current 1.5.0 PDF guide, current Markdown user guide, animation addendum, README, and license.

An end user extracts the ZIP and runs `Setup.exe`.

For a nonstandard Inno Setup location:

```powershell
.\installer\Build-Installer.ps1 -InnoCompiler "D:\Tools\Inno Setup 6\ISCC.exe"
```

## Code signing

Use Windows SDK SignTool and Azure Artifact Signing client tools. Set CATX_SIGNING_CONFIG to the absolute path of private signing metadata outside the checkout and sign in with Azure CLI before building. The script signs the app, Setup and uninstaller with timestamps. Publish the signed outputs with the portable ZIP and SHA256SUMS.txt using GitHub Releases. CI artifacts are for testing only.

## Release checklist

- Run `dotnet test .\CatX.sln --configuration Release`.
- Extract the distribution ZIP and run `Setup.exe` on a clean Windows 11 test account.
- Confirm the publisher, icon, version, install location, shortcuts, bundled guide, and uninstall entry.
- Confirm every original cat can be selected.
- Enable the guard and test every recovery shortcut.
- Confirm the cat faces its travel direction and remains fully visible while moving.
- Sign and timestamp both executables before publishing.
- Scan the final installer and publish its SHA-256 checksum with the release.
