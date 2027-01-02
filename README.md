# Steam Cloud Manager

Find and delete Steam Cloud saves and Steam Input controller layouts without installing the games.

**Windows x64** · **English and Russian** · **Portable**

[**Download Steam Cloud Manager**](https://github.com/04wiwe04/SteamCloudManager/releases/latest/download/SteamCloudManager.exe) · [Release notes](https://github.com/04wiwe04/SteamCloudManager/releases/latest) · [Build from source](#build-from-source)

Sign in with Steam Guard only if you trust this third-party app. Remembering your sign-in stores a token in Windows Credential Manager.

> [!WARNING]
> Deletions can be permanent and sync across devices. Back up saves and verify the account and paths first. Clearing Steam Input layouts can affect multiple games.

![Steam Cloud Manager showing sample games and save files](docs/cloud.png)

## Build from source

With the .NET 10 SDK on Windows x64, run `dotnet publish -c Release -o release`. The output is `release\SteamCloudManager.exe`.

Steam Cloud Manager is independent and is not affiliated with Valve.
