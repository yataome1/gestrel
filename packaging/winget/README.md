# winget

After the 1.0 release, submit to `microsoft/winget-pkgs` (plan §8.1, step 7):

```bash
wingetcreate new https://github.com/yataome1/gestrel/releases/download/v1.0.0/Gestrel-1.0.0-win-x64-setup.exe https://github.com/yataome1/gestrel/releases/download/v1.0.0/Gestrel-1.0.0-win-arm64-setup.exe
```

The templates in this folder show the intended values. Keep `PackageIdentifier: Gestrel.Gestrel`, and declare the .NET Desktop Runtime dependency (ADR 0003). Later releases update automatically from `release.yml` with `wingetcreate update`.
