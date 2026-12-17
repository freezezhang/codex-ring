# CodexRing for Windows x64

在 Windows 上运行 `build/windows/CodexRing.exe`。双击正在运行的应用可重新打开设置。首次启动可加 `--settings` 直接打开设置。需要已登录的 Codex 桌面版或 PATH 中的独立 `codex.exe`，也可以用 `CODEXRING_CODEX_EXE` 指定可信程序的绝对路径。

## 查看额度

- **系统托盘**显示中心数字，Windows 可能将图标收在任务栏的隐藏图标区。左键打开完整面板，右键打开菜单。
- **额度条**默认靠近主屏幕任务栏上方，可拖动。可在「显示」单独关闭。它是独立悬浮窗，不会修改 Windows 任务栏。
- **圆环**外圈为本周，内圈为 5 小时。仅一个可用周期时自动显示单环。拖动可移动，点击打开订阅面板，右键打开设置。绝对重置时间按北京时间显示。
- **设置**分为通用、显示、圆环、订阅、API、提醒、关于。设置保存在当前用户的 `HKCU\Software\CodexRing`。语言资源与 macOS 共用。时间预测采用周期内平均使用速度，只作估算。
- **跟随与覆盖**默认关闭。覆盖模式使用 Windows UI Automation 在 Codex 侧栏底部查找带有可识别标签的用量按钮。找不到符合条件的按钮时回退到普通跟随。该功能处于实验阶段。
- **提醒**默认关闭。通知取决于 Windows 通知设置。恢复彩带可独立开启。连续点击「关于」的程序图标五次打开调试页，模拟数据不会保存。
- **API**默认关闭。开启后填写可查询组织费用的 Admin API Key，按需填写项目 ID 和预算，点击保存。Key 使用当前 Windows 账户的 DPAPI 加密后保存在本机，可单独删除。费用统计查询 OpenAI Costs API，预算不代表账户余额。
- **更新**默认关闭。手动检查会查询 GitHub 的最新 Release。普通预览版未内置签名公钥，只提供检查和手动下载。自动安装仅在构建时配置了更新公钥的版本中提供。

## Build and test

Run these commands at the repository root with the .NET 10 SDK on Windows. A repository-local SDK under `build/dotnet` also works.

```powershell
./windows/test.ps1
./windows/build.ps1
./build/windows/CodexRing.exe --settings
```

The x64 publish includes .NET. Close the running app before rebuilding in place or pass `-OutputDirectory` to the build script. Use `./windows/test.ps1 -Live` to check a signed-in local Codex installation. This reports the presence of account metadata and the supported window lengths. The default tests use synthetic data.

Run the app with `--smoke` to exercise both panels, all settings pages, and reopening settings with synthetic data. Set `CODEXRING_PREVIEW` to an existing output directory for PNGs. The UI smoke test needs a Windows desktop. To use the regular app, left-click the tray icon or floating strip for details, right-click for settings, or launch the app again.

## Signed updates

Set the MSBuild property `WindowsUpdatePublicKey` to the absolute path of a public ECDSA PEM file when building a distribution that supports automatic installation. Use only a public key. Never put a private key in the project or the build. Without this property, installation is disabled.

Use a GitHub release tagged `vX.Y.Z` with assets `CodexRing-X.Y.Z-Windows-x64.exe` and the matching `.exe.sig`. Sign the ASCII filename, LF, uppercase SHA-256 hexadecimal digest of the executable, LF, using ECDSA with SHA-256 and a binary IEEE P1363 signature. The app checks hourly when enabled, verifies the filename and content before replacement, and keeps the preceding executable with a `.previous` suffix. Relaunch to use the replacement. The preview CI does not sign or publish releases.
