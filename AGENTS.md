# Leigod_Auto_Pause

## Overview

- 雷神加速器自动暂停启动器：定位安装目录，必要时修补 `resources/app.asar`，再启动雷神。
- 栈：.NET 8 WinExe + xUnit。SDK 以 `global.json` 为准。
- 用户要求：每次修改代码后自动发布 GitHub Release，并把链接发给用户。

## Map

改这些区域前先读对应文件：

| Area | Read first |
| --- | --- |
| 启动 / 补丁流程 | `src/Leigod_Auto_Pause/Program.cs` |
| 安装定位与落位 | `src/Leigod_Auto_Pause/Installer/` |
| asar 解包 / 打包 | `src/Leigod_Auto_Pause/asarsharp/` |
| 插件脚本 | `main.js` |
| 原理 | `docs/core-principle.md` |
| 构建与发布 | `dev.md` |
| CI/CD | `.github/workflows/ci.yml` |

## Commands

- Restore: `dotnet restore src/Leigod_Auto_Pause.sln -v minimal`
- Build: `dotnet build src/Leigod_Auto_Pause.sln -c Release --no-restore -v minimal`
- Test: `dotnet test tests/Leigod_Auto_Pause.Tests/Leigod_Auto_Pause.Tests.csproj -c Release -v minimal`
- Format: `dotnet format src/Leigod_Auto_Pause.sln --no-restore`
- Single-file publish: `dotnet publish src/Leigod_Auto_Pause/Leigod_Auto_Pause.csproj -c Release /p:PublishProfile=ReleaseSingleFile -o artifacts/publish/single-file`

## Release

每次改完代码后必须走完发布，再把链接发给用户：

1. 本地 test / publish 通过。
2. 提交并 push 到 `origin/main`。
3. 等待 GitHub Actions 成功。`main` 推送会自动递增 patch 版本、打 `v*` tag，并创建 Release。
4. 把 Release 链接发给用户，格式：`https://github.com/q2333gh/Leigod_Auto_Pause/releases/tag/<tag>`
5. 同时给出直接下载：`https://github.com/q2333gh/Leigod_Auto_Pause/releases/download/<tag>/Leigod_Auto_Pause.exe`
6. CI/CD 完成后立刻做本地验证，不要只给链接：
   - 用本地 shell，不要用 pc-mcp-shell。
   - 下载刚发布的 exe 到本地，覆盖雷神安装目录中的 `Leigod_Auto_Pause.exe`。
   - 启动：在安装目录执行 `.\Leigod_Auto_Pause.exe --installed-launch --no-wait`。若当前 shell 不是管理员，用提升权限启动。
   - 实时查看日志，确认是否还要继续修：
     - `%APPDATA%\LeigodPatcher\launcher.log`
     - 安装目录下的 `Leigod_Auto_Pause.log`
   - 日志出现 `Patch failed`、`still in use`、`Verification failed`、`Fatal error` 时，继续修代码并重新走发布和本地验证。
   - 直到日志出现 `Overwrite verification succeeded` 或 `No update needed`。

手动补发时：

```powershell
gh release list -R q2333gh/Leigod_Auto_Pause
gh run list -R q2333gh/Leigod_Auto_Pause --limit 5
```

测试未通过时不要发版，也不要给用户一个失败构建的下载链接。

## Boundaries

- 不要提交 `bin/`、`obj/`、`artifacts/`、`path/`、`probe/`、`scratch/`。
- 安装验证必须用 single-file publish 产物，不要用 `bin/Release/net8.0`。
- 文本文件使用 UTF-8 + CRLF，细则见 `.editorconfig`。
- 不要改生成产物或本地临时目录。

## Deeper context

- 核心原理：`docs/core-principle.md`
- 格式化与发布命令：`dev.md`
