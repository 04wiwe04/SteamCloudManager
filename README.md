# Steam Cloud Manager

Browse the files in your Steam Cloud account and delete selected saves or all cloud files for the games you choose. You can also delete Steam Input controller layouts stored in Steam Cloud. Games do not need to be installed.

[**Download SteamCloudManager.exe**](https://github.com/04wiwe04/SteamCloudManager/releases/latest/download/SteamCloudManager.exe) · [Release notes](https://github.com/04wiwe04/SteamCloudManager/releases/latest) · [Build from source](#build-from-source)

**Windows x64** · **English and Russian** · **Portable**

> [!IMPORTANT]
> **Before you sign in**  
> If you do not trust the author or are uncomfortable signing in to your Steam account through a third-party app, do not use this utility. If you prefer to build your own copy, review the source code and dependencies first. Only proceed if you are satisfied that they are safe. Building from source alone does not guarantee safety.

![Steam Cloud Manager in English with sample games and cloud files](docs/cloud.png)

## How to use it

1. Launch the executable. Use the flags in the header to switch between English and Russian.
2. Select **Sign in to Steam** and confirm the request in the Steam mobile app using Steam Guard.
3. Search by game name or AppID, then filter the file list by name or path. Hold Ctrl or Shift to select multiple items.
4. Review the account, games and exact file paths in the confirmation window. Cancel if anything looks wrong.

> [!WARNING]
> Cloud deletion can be permanent. Steam may synchronize these changes to your devices later. Keep a separate backup of saves you want to preserve.

## Steam Input controller layouts

Search for AppID `241100` (**Steam Input Configs**) to find controller layouts saved in Steam Cloud. Select the individual files you want to delete and check their paths before confirming. Deleting the entire section can remove layouts for multiple games.

Only files that Steam lists for your account are available here. This does not reset every controller setting or directly edit local files. Steam may sync changes to other devices.

## What the app accesses

- The app reads your game list from Steam Remote Storage and retrieves file metadata from Steam Cloud. It does not scan installed games or directly change local saves.
- Games with no active cloud files are hidden. Games whose contents could not be verified stay visible.
- Before deleting files, the app checks the selection against Steam again. It requests a fresh list afterward to verify the result.
- **Remember my sign-in on this PC** stores a Steam sign-in token in Windows Credential Manager. Leave it unchecked if you do not want to save your sign-in. **Sign out** removes the saved entry.
- The portable launcher extracts its own files to a temporary directory and attempts to remove it on exit.

## Build from source

Install the .NET 10 SDK on Windows x64. Review the project, dependency lock file and build script, then run the following command in PowerShell from the repository root.

```powershell
.\build-portable.ps1
```

The executable is written to `release\SteamCloudManager.exe`.

### Offline checks

Run the following command with a dedicated output folder. The checks use synthetic data and a separate temporary Windows Credential Manager entry. They write a log and interface previews without connecting to Steam.

```powershell
.\release\SteamCloudManager.exe --self-test "$PWD\check-results"
```

[Third-party notices](THIRD-PARTY-NOTICES.txt)

Steam Cloud Manager is an independent utility and is not affiliated with Valve.
