## v0.9.1

- Windows x64 新增安装向导，默认安装到 `C:\Program Files (x86)\CodexRing`，支持开始菜单入口、可选桌面快捷方式、登录时启动和系统卸载。
- 系统目录下安装更新时会请求管理员确认。更新仍会验证签名并运行自检，失败时回滚。便携版继续支持原有的更新方式。

### Windows x64

- **推荐安装版**　[CodexRing-0.9.1-Windows-x64-Setup.exe](https://github.com/freezezhang/codex-ring/releases/download/v0.9.1/CodexRing-0.9.1-Windows-x64-Setup.exe)　双击安装，完成后从开始菜单打开。
- **便携版**　[CodexRing-0.9.1-Windows-x64.exe](https://github.com/freezezhang/codex-ring/releases/download/v0.9.1/CodexRing-0.9.1-Windows-x64.exe)　放在可写目录中直接运行。

安装前请先退出正在运行的 CodexRing。如果使用旧的 AppData 安装版，请先卸载旧版，个人设置会保留。便携版自动更新后仍为便携版。

`SHA256SUMS` 包含 Windows 文件校验值。应用内更新使用 `.exe.sig` 验签。Windows 安装包和便携版未使用 Authenticode 签名。

### macOS
