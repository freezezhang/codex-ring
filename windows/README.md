# CodexRing for Windows x64

## 安装

Windows 更新签名密钥已更换。使用 0.9.3 或更早版本的用户请先退出 CodexRing，手动安装 0.9.4 一次。旧版应用内更新会拒绝新签名，手动升级后即可继续使用自动更新。

- **安装版**。双击 `CodexRing-X.Y.Z-Windows-x64-Setup.exe`，选择是否创建桌面快捷方式和登录时启动，点击「安装」。程序安装到 `%ProgramFiles%\CodexRing\CodexRing.exe`。安装和卸载需要管理员权限，快捷方式供本机所有用户使用，登录启动和个人设置按用户保存。安装完成后可从开始菜单打开。已注册在 Program Files (x86) 中的旧版会自动迁移至新目录。从旧的用户安装版迁移时，先退出并卸载旧版，再安装新版。
- **便携版**。没有 `-Setup` 后缀的 `.exe` 可直接运行，也是自动更新下载的程序文件。GitHub 的 v0.9.0 发布页仅提供便携版。
- **卸载**。在「设置 → 应用 → 已安装的应用」中找到 CodexRing 并卸载。设置会保留，重新安装时可继续使用。

本地构建后也可以运行 `build/windows/CodexRing.exe`。双击正在运行的应用可重新打开设置。首次启动可加 `--settings` 直接打开设置。需要已登录的 Codex 桌面版或 PATH 中的独立 `codex.exe`，也可以用 `CODEXRING_CODEX_EXE` 指定可信程序的绝对路径。

## 查看额度

- **任务栏通知区域**使用一个图标显示额度。只选一个周期时显示单环，同时选中本周和 5 小时时显示同心双环，外圈为本周、内圈为 5 小时。中心数字与悬浮圆环同步，支持自动选择。已用时顺时针绘制，剩余时逆时针绘制。左键或右键均可打开完整用量面板，查看各周期的百分比和重置时间，再点任一键即可收起。
- **托盘可见性**由「显示」里的两个开关控制。关闭数字时只显示应用图标。Windows 可能把图标折叠到时钟旁的「∧」里，可把图标从隐藏区拖到常显区。图标的位置和顺序由系统管理。
- **圆环**外圈为本周，内圈为 5 小时。仅有周额度时显示单环。已勾选但暂时失效的周期显示为「—」。拖动可移动，点击打开紧凑订阅卡片，右键打开菜单。从圆环打开的紧凑面板始终显示自然重置倒计时。托盘完整面板在剩余时间不少于 24 小时时显示北京时间，不足 24 小时自动切换为时、分、秒倒计时，文字颜色保持不变。重置卡保留原有的变色和到期规则。圆环的无障碍朗读也使用自然重置倒计时。
- **设置**分为通用、显示、圆环、订阅、API、提醒、关于。设置保存在当前用户的 `HKCU\Software\CodexRing`。语言资源与 macOS 共用。时间预测采用周期内平均使用速度，只作估算。额度和账号信息独立刷新，超过五分钟的额度不再显示。
- **跟随与覆盖**默认关闭。覆盖模式使用 Windows UI Automation 在 Codex 侧栏底部查找带有可识别标签的用量按钮。找不到符合条件的按钮时回退到普通跟随。该功能处于实验阶段。
- **提醒**默认关闭。通知取决于 Windows 通知设置。恢复彩带可独立开启。连续点击「关于」的程序图标五次打开独立调试窗口。模拟用量只在本次运行生效，关闭调试开关后立即查询真实额度。窗口诊断只包含位置、显示和跟随状态等信息。
- **API**默认关闭。开启后填写可查询组织费用的 Admin API Key，按需填写项目 ID 和预算，点击保存。Key 使用当前 Windows 账户的 DPAPI 加密后保存在本机，可单独删除。在同一次运行中切页或关闭设置会保留输入草稿。保存或删除成功后清空密钥输入框，退出应用会丢弃未保存的编辑。费用来自 OpenAI Costs API，按订阅开始日的次日零点起算，包含当日已上报的费用。预算用于计算进度，实际余额请查看 OpenAI 账单。
- **更新**默认关闭。在「关于」先开启「自动检查更新」，再开启「自动安装更新」。应用每小时检查 GitHub 最新正式版中的 Windows x64 包。安装在系统程序目录下时，普通用户安装更新需要通过 Windows 管理员确认。GitHub API 限流时会改查同一项目的正式发布页及对应文件。只有版本更新、签名有效且程序自检通过才会替换，保留 `.previous` 备份。下次启动生效，也可点「立即重启」。只开启检查时可以点「安装更新」手动确认。

「通用」和「提醒」可以直接打开 [Windows 启动应用和通知设置](https://learn.microsoft.com/en-us/windows/apps/develop/launch/launch-settings)。系统接收提示来自 [Windows 通知状态接口](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/ne-shellapi-query_user_notification_state)，应用最终能否收到通知还需结合系统设置判断。

## 实机复验

- 在「关于」连点应用图标 5 次，打开「启用调试」即可在托盘预览双环，即使账号只有周额度也能预览。两个滑块同时更新悬浮圆环和托盘图标。调试期间可切换显示周期，关闭「启用调试」后恢复真实数据和原有显示偏好。
- 调试窗的「聚焦圆环」可用来验证 Enter 打开卡片、Shift+F10 打开菜单、Esc 关闭。窗口诊断显示控件扫描、缓存命中、异常次数和最近一次探测耗时。
- 覆盖失败时，可在「圆环」的覆盖状态下点击「重新查找额度控件」。调试窗口的「窗口信息」可重置位置和发送测试通知。系统禁用动画时，彩带预览不可用。
- [逐项验收与 Mac 对照步骤](../docs/windows-parity.md#复验清单)

## Build and test

Run these commands at the repository root with the .NET 10 SDK on Windows. A repository-local SDK under `build/dotnet` also works.

```powershell
./windows/test.ps1
./windows/build.ps1
./build/windows/CodexRing.exe --settings
```

The x64 publish includes .NET. Close the running app before rebuilding in place or pass `-OutputDirectory` to the build script. Use `./windows/test.ps1 -Live` to check a signed-in local Codex installation. This reports the presence of account metadata and the supported window lengths. The default tests use synthetic data.

Use `./windows/test.ps1 -Smoke` on a Windows desktop to exercise the WPF controls. Add `-NativeChecks` to create temporary local test windows, minimize and close them, invoke a fixture button, and check animation cleanup when animations are enabled. This does not click the user's Codex app. The optional `-Live` check is separate.

Run the app with `--smoke` to exercise both panels, all settings pages, and reopening settings with synthetic data. Set `CODEXRING_PREVIEW` to an existing output directory for PNGs. The UI smoke test needs a Windows desktop. To use the regular app, left-click or right-click the notification area icon to toggle the full usage panel. Right-click the floating ring for its menu.

## Local packaging and upgrade checks

- `./windows/package.ps1` creates an unsigned preview in a new directory under `build/packages`. The `dist` folder contains the versioned executable, both license files and `SHA256SUMS`.
- `./windows/package.ps1 -Rehearsal` also generates a detached signature using a disposable test key. Never distribute rehearsal builds. The key exists only in the packaging process.
- `./windows/test-upgrade.ps1` builds two isolated test applications, checks rejection of a bad signature and a mismatched version, simulates a failure after replacement, then checks restart and synthetic preferences after a successful upgrade. It requires PowerShell 7 and a Windows desktop. No release is uploaded.
- For a signed distribution, pass an existing ECDSA signing object to `./windows/package.ps1 -Signer $signer`. Only its public key is passed to the build. Keep the private key outside the repository. Publish the matching executable, signature, checksums and license notices together.
- Add `-Installer` to include a setup wizard targeting `%ProgramFiles%\CodexRing`. Install NSIS 3 with `winget install --id NSIS.NSIS -e` or pass `-Compiler <path-to-makensis.exe>`. The scripts also detect a portable compiler under `build/installer-tools/nsis-3.13`.
- Run `./windows/test-installer.ps1 -PackageDirectory <dist>` on Windows to check the install, repair, startup registration, shortcuts and uninstall using isolated paths and registry keys.

## 本机签名与更新发布

从 0.9.4 开始，Windows 的更新私钥保存在发布 Mac 的登录钥匙串中，仓库只保存[验证公钥](update-signing.pub)。保留原电脑和钥匙串。原 Windows CNG 密钥仅用于旧版本。丢失或更换密钥会要求用户再次手动安装。

1. 在发布 Mac 上运行 `zsh windows/build-macos.sh`，再执行 `zsh windows/sign-macos.sh <dist目录>`。签名工具由 `swiftc windows/update-signer.swift -o "$HOME/Library/Application Support/CodexRingRelease/windows-signer"` 编译，首次编译前先创建目标目录。日常发布使用已安装的工具。只有明确轮换密钥时才用 `initialize`，签名命令不会自动创建密钥。
2. 核对输出目录 `dist` 中的安装包 `CodexRing-X.Y.Z-Windows-x64-Setup.exe`、便携版 `CodexRing-X.Y.Z-Windows-x64.exe`、同名 `.exe.sig`、`SHA256SUMS` 和两份许可证文件。安装包的校验值包含在 `SHA256SUMS` 中。便携版的签名内容是文件名、换行、文件的 SHA-256 大写十六进制摘要、换行，采用 ASCII、LF 和 ECDSA P-256 / SHA-256，签名格式为二进制 IEEE P1363。
3. 推送标签前，先以已合入 main 的提交创建 `vX.Y.Z` 草稿并上传这六个文件。在 .github/RELEASE_NOTES.md 中保留独立的 `### Windows x64` 标题，发布流程会校验这些文件和签名，再发布两个平台的附件。正式发布后附件锁定。Windows 打包命令和测试工作流均不上传文件，macOS 发布工作流也不持有 Windows 私钥。只有 Mac 包、签名缺失或同版本时，Windows 不会自动安装。

`./windows/test-upgrade.ps1` 使用临时密钥和本地模拟的 GitHub 响应，验证自动检查、下载、签名、内置公钥和版本检查、失败回滚及重启。开发构建可通过 `WindowsUpdatePublicKey` 指定独立的公钥 PEM 路径。禁止把私钥传给构建过程。

## 在 macOS 上构建 Windows x64 预览包

在仓库根目录运行 `zsh windows/build-macos.sh`。脚本优先使用 `build/dotnet-mac/dotnet` 和 `build/nsis-mac/bin/makensis`，也可使用 PATH 里的 .NET 10 SDK 和 NSIS 3。首次编译需要联网还原 Windows 运行库。

每次构建会在 `build/packages/mac-win-<版本>.<随机标识>/dist` 生成便携版、安装包、许可证和 SHA256SUMS。脚本保留仓库中的更新公钥，不生成签名或上传文件。安装、启动和升级测试仍需 Windows 环境。正式发布沿用上面的 Windows 签名流程。
