## v0.9.2

- Windows x64 默认安装到 `C:\Program Files\CodexRing`。运行新版安装包可迁移原先安装在 `C:\Program Files (x86)\CodexRing` 的程序，保留个人设置、当前用户的启动选项和桌面快捷方式选择。
- 改进卸载时的文件清理。程序刚退出、文件仍被占用时，卸载器会自动重试。

### Windows x64

- **推荐安装版**　[CodexRing-0.9.2-Windows-x64-Setup.exe](https://github.com/freezezhang/codex-ring/releases/download/v0.9.2/CodexRing-0.9.2-Windows-x64-Setup.exe)　双击安装，完成后从开始菜单打开。
- **便携版**　[CodexRing-0.9.2-Windows-x64.exe](https://github.com/freezezhang/codex-ring/releases/download/v0.9.2/CodexRing-0.9.2-Windows-x64.exe)　放在可写目录中直接运行。

应用内自动更新会保留原安装路径。如需迁移目录，请先退出 CodexRing，再运行安装版。如果使用旧的 AppData 安装版，请先卸载旧版，个人设置会保留。便携版自动更新后仍为便携版。

`SHA256SUMS` 包含 Windows 文件校验值。应用内更新使用 `.exe.sig` 验签。Windows 安装包和便携版未使用 Authenticode 签名。

### macOS
