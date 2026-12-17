# CodexRing Windows 预览版

使用已登录的 Codex 桌面版，或将独立的 `codex.exe` 加入 PATH。也可将环境变量 `CODEXRING_CODEX_EXE` 设为可信的 Codex 可执行文件绝对路径。程序通过本地 App Server 查询额度，不读取登录文件。

双击 `build/windows/CodexRing.exe`。外环和中心数字优先显示本周额度，内环显示 5 小时额度。只有一个周期时显示单环。每 5 分钟刷新一次，悬停查看重置时间，拖动调整位置。右键切换剩余和已用、刷新或退出。单击托盘图标隐藏或恢复圆环。位置和显示模式保存在 `HKCU\Software\CodexRing`。

当前提供中文和英文，跟随窗口、覆盖原生控件、费用面板和自动更新仍未实现。

## Build and test

Run from the repository root on Windows with the .NET 10 SDK. The scripts also recognize a local SDK in `build/dotnet`.

```powershell
./windows/test.ps1
./windows/build.ps1
```

Run `./windows/test.ps1 -Live` only to check a signed-in Codex installation. This prints window lengths, not quota values. The default tests use synthetic data. The self-contained x64 build goes to `build/windows`.

Launch the executable, hover for reset times, drag to move, or right-click to refresh, change the metric or quit. Click the tray icon to toggle visibility. This preview does not include window following, the sidebar overlay, API costs or automatic updates.
