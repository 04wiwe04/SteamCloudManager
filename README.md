# Steam Cloud Manager

Browse and delete Steam Cloud saves and Steam Input controller layouts without installing the games.

**Windows x64** · **English and Russian** · **Portable**

[**Download Steam Cloud Manager**](https://github.com/04wiwe04/SteamCloudManager/releases/latest/download/SteamCloudManager.exe) · [Release notes](https://github.com/04wiwe04/SteamCloudManager/releases/latest) · [Build from source](#build-from-source)

> [!IMPORTANT]
> Only sign in if you trust this third-party app. Review the code and dependencies first. Building from source alone does not guarantee safety. Remembering your sign-in stores a token in Windows Credential Manager.

> [!WARNING]
> Deletion can be permanent and sync to other devices. Back up your saves and check the account and paths before confirming. Deleting all Steam Input layouts (AppID 241100) can affect multiple games.

![Steam Cloud Manager with sample data](docs/cloud.png)

## Build from source

Run `dotnet publish -c Release -o release` with the .NET 10 SDK on Windows x64. The output is `release\SteamCloudManager.exe`.

Steam Cloud Manager is independent and is not affiliated with Valve.
