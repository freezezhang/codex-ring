# Windows 对齐 macOS 功能清单

2026-12-26 · CodexRing 0.8.8 · macOS 基准 [1b20f59](https://github.com/freezezhang/codex-ring/commit/1b20f593f3cb6ba352ccdb04513f46dc47c150ef) · Windows 基准 `feature/windows-support` / `b83c1aa`

**已通过 61/72 项。P0 为 13/13，P1 为 42/49，P2 为 6/10。** 第三轮按 7 项 P1、4 项 P2 的顺序补齐实现和本机测试。勾选表示通过本地用例。另有 11 项需要在指定系统环境复验，详见[复验清单](#复验清单)。下文描述的原始差异均针对 `b83c1aa`，新的 Windows 进度与实测限制见[验证记录](#验证记录)。

首次核对的 GitHub main 与本地 main 相同。目录迁移前后的 Swift 源码和三组测试目录内容一致。以 Mac 源码、测试及[中文使用说明](../README.zh-CN.md)为基准，对齐相同输入下用户看到的数值、动作和结果。Windows 特有的系统集成单列验收。

## 2026-12-27 再核对

- 以 Mac 的七个设置页为基准，标题和完成按钮固定，显示项与中心数字使用分段选择。提醒、预测时间、重置卡天数和预览按开关展开。关于页保留项目链接、更新检查和安装选项。重置位置和测试通知移至调试窗口的「窗口信息」。
- Windows 使用本机启动应用、系统通知、托盘、凭据加密和 UI Automation。Mac 的辅助功能授权、跳转和版本重授权提示不适用。覆盖成功后隐藏重新查找按钮。
- 普通跟随模式调整圆环与宿主的窗口层级。隔离窗口覆盖主窗移动、深层下拉控件、缓存和左右键，不能替代真实多屏及跨桌面复验。自动中心数字的悬停提示显示实际选中周期。
- Windows 构建固定更新公钥，发布签名留在本机。自动更新遵循检查与安装两个开关，验证版本、签名、公钥和程序自检，替换后下次启动生效。见[打包和升级演练](../windows/README.md#本机签名与更新发布)。本地模拟发布不等同于在线发布。
- 上方勾选数按原验收条件保留，未完成的实机项目仍列在[复验清单](#复验清单)。

## 执行顺序

| 顺序 | 范围 | 验收重点 |
|---|---|---|
| 第一批 | Q01–Q04、F01–F03、T01 | 不换池、不串周期、不用失效快照、不在周期刚开始时误报耗尽 |
| 第二批 | F06、B01–B03、N01 | 子进程只继承必要信息，费用不跨账期、不漏页，恢复提醒不误发 |
| 第三批 | U01–U09、S01–S04、W01–W08 | 优先解决每天直接操作的状态栏、圆环、面板、设置、贴边、跟随和覆盖 |
| 后续 | 其余 P1，再处理 P2 | 补齐提示、调试、更新、性能和多环境回归 |

每批同步补 R04 的相应回归测试。**13 项 P0、49 项 P1、10 项 P2** 仅为建议，分别对应数据或隐私风险、核心功能和交互、体验完善与交付。编号固定，讨论和提交可直接引用。

**证据怎么读**　复现 10 项，使用基准版 Windows 实现和模拟值观察到差异。源码 44 项，已找到逻辑不同，仍需场景验证。平台 9 项，需要决定 Windows 实现方式或实机验收。回归 9 项，用于保护已有功能。**72 项不等于 72 个已确认缺陷。**

## 四个最容易误判的场景

| 模拟输入 | Windows 修改前实测 | Mac 期望 |
|---|---|---|
| Q03 双环固定 5 小时，5 小时刚到期，周余 62% | 中心变成 62%，只剩一圈 | 中心显示 —，周环保留 62% |
| Q01 手选池 A，响应只有 codex 池 | 读到其他池的两行额度 | 选中池无数据，等待恢复 |
| F01 快照已过 301 秒，周窗口尚未到期 | 仍显示“额度已更新”和 62% | 标为已过期，隐藏旧百分比 |
| T01 5 小时刚过 2 分钟，已用 10% | 预测 18 分钟后耗尽 | 未过 3% 预热期，不预测 |

## 首次启动的差异

| 设置 | macOS | Windows 修改前 |
|---|---|---|
| 刷新间隔 | 1 分钟 | 5 分钟 |
| 圆环尺寸 | 64 | 76 |
| 周期选择 | 默认仅本周 | 默认两项均勾选，有 5 小时才出现双环 |
| 双环中心 | 本周 | 较低项 |
| 贴边自动隐藏 | 开 | 关 |
| 每周工作日 | 7 天，显示日刻度 | 自动，按 7 天计算但不显示日刻度 |
| API 月度统计起始日 | 7 日 | 1 日 |
| 常驻入口 | 圆环、菜单栏图标及所选周期读数 | 圆环、托盘中心数字及额外的独立浮条 |

**Windows 显示方案已确认**　仅在系统任务栏通知区域显示常驻额度，已删除独立额度条及其菜单、位置和设置。桌面圆环保留独立开关。用户同时隐藏圆环和托盘时，再次启动可进入设置。Windows 决定图标的排列与折叠。密钥仍使用当前用户的 DPAPI。

## 验收索引

| 模块 | P0 | P1 | P2 | 合计 |
|---|---:|---:|---:|---:|
| [额度池与周期](#q01) | 4 | 3 | 0 | 7 |
| [刷新与数据有效性](#f01) | 4 | 3 | 0 | 7 |
| [状态栏、圆环和面板](#u01) | 0 | 9 | 1 | 10 |
| [通用、显示与偏好](#s01) | 0 | 4 | 2 | 6 |
| [订阅节奏、时间与重置卡](#t01) | 1 | 6 | 0 | 7 |
| [贴边、跟随与原生控件覆盖](#w01) | 0 | 8 | 2 | 10 |
| [账号、API 费用与密钥](#b01) | 3 | 6 | 1 | 10 |
| [通知与彩带](#n01) | 1 | 5 | 1 | 7 |
| [调试、更新与交付](#d01) | 0 | 5 | 3 | 8 |
| **总计** | **13** | **49** | **10** | **72** |

勾选前用相同输入验证期望结果，补上测试或实机记录和提交号。只出现开关、编译通过或截图相似均不算完成。下文每组的测试链接对应 Mac 的行为样例，不表示 Windows 已经通过这些测试。

<a id="q01"></a>

## 额度池与周期

- [x] **Q01 · P0 · 复现　手选额度池消失**　指定不存在的池时，Windows 仍返回 codex 池的两行。仅“自动选择”可回退。切换 A → A 缺失 → A 恢复，期间不能显示 B 的百分比、重置时间或触发 B 的通知。
- [x] **Q02 · P0 · 复现　未知用量不等于不支持**　5 小时窗口有时长，usedPercent 为 null，Windows 把整行丢掉。保留窗口和到期时间，显示“未提供”或“—”，不画进度、不预测、不告警。修正现有测试中要求丢行的断言。
- [x] **Q03 · P0 · 复现　固定中心不串周期**　双环固定 5 小时，本周余 62%，5 小时刚过期。Windows 改显 62% 并缩成单环。保留双环结构，中心为“—”，周环正常，5 小时显示等待重置。单选 5 小时同测。
- [x] **Q04 · P0 · 源码　分开记录账号能力与本次可用值**　Windows 用当前有效行数决定开关。已确认双周期后模拟超时、加载、空响应，仍保留该池的周期能力和选择。仅在有效响应确认不支持时临时退回本周，不能覆盖已保存的偏好。
- [x] **Q05 · P1 · 源码　额度池列表和旧 ID**　Windows 总列出原始池名，不识别历史 /primary、/secondary 后缀。按 Mac 规则归一化，优先显示 limitName，单池不显示多余选择器。通用和订阅切换结果一致。
- [x] **Q06 · P1 · 回归　协议与边界值**　交换 primary 和 secondary、仅 legacy、空 map、null map、多个池、异常时长和越界值分别测试。按 300 / 10080 分钟识别，空 map 不读旧数据，null 才回退，数值限制在 0–100%。
- [x] **Q07 · P1 · 回归　自动中心的优先级**　先选耗尽项，再选可预测且更早耗尽项，最后选剩余更少项。未知不当作耗尽。切换已用／剩余不能换中心或交换内外环，精确到秒以下的预测也不应提前截断。

Mac 实现 · [Quota](../macos/Sources/QuotaCore/Quota.swift) / [Capabilities](../macos/Sources/QuotaCore/Capabilities.swift) / [Preferences](../macos/Sources/QuotaCore/Preferences.swift)

Windows 实现 · [Quota](../windows/app/Quota.cs) / [RingWindow](../windows/app/RingWindow.cs) / [Settings](../windows/app/Settings.cs)

行为测试 · [QuotaCoreTests](../macos/Tests/QuotaCoreTests/QuotaCoreTests.swift) / [PeriodAndCardsTests](../macos/Tests/QuotaCoreTests/PeriodAndCardsTests.swift) / [CenterPeriodTests](../macos/Tests/QuotaCoreTests/CenterPeriodTests.swift) / [AutomaticQuotaSelectionTests](../macos/Tests/QuotaCoreTests/AutomaticQuotaSelectionTests.swift)

<a id="f01"></a>

## 刷新与数据有效性

- [x] **F01 · P0 · 复现　过期快照立即失效**　Windows 对 301 秒前的快照仍报告“额度已更新”并显示 62%。超过 300 秒或时间超前超过 60 秒时，各入口同步撤掉旧值、颜色、节奏和卡片，保留最后成功时间。测 300/301 秒、60/61 秒和睡眠恢复。
- [x] **F02 · P0 · 源码　按池和周期独立补查**　Windows 共用一个 triggered 和 retry，缺一行但另一行正常时会取消补查。5 小时到点立即查，返回旧周期、漏掉该行或空数据时在原截止时间后 15 秒补查一次。新周期已返回则取消。切池不继承旧闹钟。
- [x] **F03 · P0 · 源码　断网与重连**　Windows 没有网络状态监听。断网时停止额度与费用请求、取消在途工作并标离线，重连后立即刷新一次。迟到响应不得覆盖新状态。断网期间不显示旧值为当前值。
- [x] **F04 · P1 · 源码　失败与最后成功时间**　Windows 失败时清掉数据，面板用错误替换刷新时间。区分未安装、未登录、连接失败、超时、协议错误、无数据、等待重置。第一次失败不造时间，成功后再失败保留真实时间。
- [x] **F05 · P1 · 源码　账号与额度独立刷新**　Windows 顺序读取额度和账号，共用 18 秒。让账号读取挂起或返回错误，额度仍及时展示。额度失败也不应凭空改套餐。账户切换后不得沿用前一账户的身份或预算。
- [x] **F06 · P0 · 源码　限制子进程继承的信息**　Mac 只传必要环境并指定临时工作目录，Windows 默认继承父进程环境和目录。用假 CLI 和不含秘密的测试变量验收，只传系统及登录定位所需项，不转发无关令牌、项目目录或原始错误。
- [x] **F07 · P1 · 回归　发现程序与协议退出**　覆盖只装桌面版、仅原生 CLI、自定义路径、未安装、假响应和卡死进程。只发初始化与只读请求，绝不回答外部凭据请求。手动连点只发一次，退出、超时无遗留子进程。

Mac 实现 · [Quota](../macos/Sources/QuotaCore/Quota.swift) / [AppServerClient](../macos/Sources/QuotaCore/AppServerClient.swift) / [CodexExecutableLocator](../macos/Sources/QuotaCore/CodexExecutableLocator.swift) / [RingApplication](../macos/Sources/QuotaRing/RingApplication.swift)

Windows 实现 · [RingWindow](../windows/app/RingWindow.cs) / [AppServer](../windows/app/AppServer.cs) / [Details](../windows/app/Details.cs)

行为测试 · [QuotaResetRefreshTests](../macos/Tests/QuotaCoreTests/QuotaResetRefreshTests.swift) / [AppServerClientTests](../macos/Tests/QuotaCoreTests/AppServerClientTests.swift) / [CodexExecutableLocatorTests](../macos/Tests/QuotaCoreTests/CodexExecutableLocatorTests.swift) / [HoverAndDebugTests](../macos/Tests/QuotaCoreTests/HoverAndDebugTests.swift)

<a id="u01"></a>

## 状态栏、圆环和面板

- [ ] **U01 · P1 · 平台　双周期常驻读数**　Windows 通知区域只使用一个常驻图标，双选时外圈为本周、内圈为 5 小时，中心数字跟随悬浮圆环的选择。悬停同时显示两个周期的读数，调试滑块实时更新双环。已测图标生成、开关和无独立窗口，仍须在 Explorer 核对显示、折叠、悬停和点击。
- [x] **U02 · P1 · 源码　图标与数字开关独立**　关闭托盘数字后，Mac 保留应用图标且提示仅含应用名。Windows 仍显示动态进度和含额度的提示。验收图标开关、数字开关、桌面环组合，全部隐藏后重新启动能进设置，不擅自重开已隐藏入口。
- [x] **U03 · P1 · 源码　点击圆环只打开紧凑卡片**　Windows 两种面板都宽 378，紧凑版仍含标题和底部动作。参照 Mac 紧凑 260、完整 320 的层级。紧凑版去掉账号、订阅标题、费用和底栏，百分比靠右放大，重置时间独占下一行。完整面板保留全部操作。Windows 宽度按逻辑尺寸和文本长度适配。
- [x] **U04 · P1 · 源码　面板切换和位置**　Windows 已有面板时先关闭，不分来源。点击同一入口收起，换入口一次点击就切换内容。面板靠近来源、避开圆环和任务栏，外点或 Esc 关闭。靠四角、缩放、内容改变后都留在工作区。
- [x] **U05 · P1 · 复现　保留小数和准确读数**　已用 73.5% 时 Windows 显示剩余 27%，Mac 显示 26.5%。普通尺寸、面板和悬停保留一位必要小数，26/32 仅用整数。另测 0%、100% 和临界舍入值。
- [x] **U06 · P1 · 源码　圆环配色、环宽和标签**　Windows 复用一套颜色并缩放 76 点画布。对照两种主题的 RingPainter，逐一验收 26/32/56/64/76、单/双环和三位数。仅本周显示“剩余”或“已用”，仅 5 小时加“5h”前缀，双环跟随中心周期加“周”或“5h”前缀。26/32 仅显示数字。未知、加载、离线有各自标签。
- [x] **U07 · P1 · 回归　圆弧方向与颜色独立**　剩余从顶部逆时针、已用顺时针。颜色只按实际已用 70/80/90% 分档。测临界点前后、0 和 100，双环独立变色，切中心不能重绘成另一组进度。
- [ ] **U08 · P1 · 源码　悬停与辅助阅读**　Mac 短悬停按账号周期展示用量，详细无障碍文本包含中心、方向、状态、重置及卡片。Windows 共用纯文本提示。约 350 毫秒出现，移出、拖动、打开菜单时消失。朗读器能识别按钮、打开面板和菜单。
- [x] **U09 · P1 · 源码　右键菜单顺序与禁用状态**　对齐立即刷新、固定位置、隐藏圆环、设置、退出。忙碌或调试时禁用刷新，覆盖时锁定且不可改。打开菜单先关面板，菜单期间不贴边收起，Windows 专属操作另分组。
- [x] **U10 · P2 · 源码　减少每秒重建界面**　Windows 每秒清空并重建详情。改为仅更新倒计时和变动行。滚动至列表底部保持一分钟，焦点和滚动位置不跳，反复打开关闭后旧控件可释放。

Mac 实现 · [QuotaMenuPresentation](../macos/Sources/QuotaCore/QuotaMenuPresentation.swift) / [QuotaDetailsPresentation](../macos/Sources/QuotaCore/QuotaDetailsPresentation.swift) / [QuotaMenuBar](../macos/Sources/QuotaRing/QuotaMenuBar.swift) / [RingView](../macos/Sources/QuotaRing/RingView.swift) / [RingPainter](../macos/Sources/RingDrawing/RingPainter.swift)

Windows 实现 · [Display](../windows/app/Display.cs) / [Details](../windows/app/Details.cs) / [RingWindow](../windows/app/RingWindow.cs)

行为测试 · [QuotaMenuTests](../macos/Tests/QuotaCoreTests/QuotaMenuTests.swift) / [RingDrawingTests](../macos/Tests/RingDrawingTests/RingDrawingTests.swift) / [CenterPeriodTests](../macos/Tests/QuotaCoreTests/CenterPeriodTests.swift)

<a id="s01"></a>

## 通用、显示与偏好

- [x] **S01 · P1 · 复现　首次运行的默认值**　按上表统一首次运行值。升级时逐字段保留已保存的尺寸、周期、刷新频率和位置，不能一次性覆盖原有偏好。API 账期单独见 B01。
- [x] **S02 · P1 · 源码　周期控件反映真实选择**　Mac 禁止关掉唯一选中的周期，Windows 关闭最后一个会勾上另一个。单环时中心只读并说明跟随当前周期，双环时才可选中心。暂时缺少 5 小时能力不重写双环偏好。
- [ ] **S03 · P1 · 平台　开机启动的实际状态**　Windows 只检查 Run 值是否存在。分别测试注册、在系统中禁用、路径失效、注销失败和移动 exe，区分已注册、系统禁用和未知，提供 Windows 启动应用设置入口。
- [x] **S04 · P1 · 源码　损坏或老版本偏好可恢复**　当前反序列化失败会丢全部设置，越界枚举还可能让选择器越界。逐字段恢复安全默认，测试未知语言、坏主题、无效尺寸、负坐标和旧注册表格式，保证能重新打开设置。
- [x] **S05 · P2 · 源码　五种语言完整切换**　已有共用词表，但 Windows 另有硬编码，未知语言和中文地区回退路径不同。测跟随系统、中简、中繁、英、日、韩，切换时同步窗口标题、菜单、状态和时间单位。核对占位符、长文字和读屏标签。
- [ ] **S06 · P2 · 源码　主题与可访问性**　主窗口可换主题，弹出菜单和系统输入框仍依赖默认样式。明暗切换、系统高对比度、键盘 Tab 和读屏操作都要验证。遵守 AGENTS.md，必要状态行用常规字号，提示放在悬停或无障碍信息里。

Mac 实现 · [Preferences](../macos/Sources/QuotaCore/Preferences.swift) / [QuotaPanelPreferences](../macos/Sources/QuotaCore/QuotaPanelPreferences.swift) / [SettingsWindow](../macos/Sources/QuotaRing/SettingsWindow.swift) / [LaunchAtLogin](../macos/Sources/QuotaRing/LaunchAtLogin.swift) / [Localization](../macos/Sources/QuotaCore/Localization.swift)

Windows 实现 · [Preferences](../windows/app/Preferences.cs) / [Settings](../windows/app/Settings.cs) / [RingWindow](../windows/app/RingWindow.cs)

行为测试 · [PreferencesTests](../macos/Tests/QuotaCoreTests/PreferencesTests.swift) / [LocalizationTests](../macos/Tests/QuotaCoreTests/LocalizationTests.swift) / [PerformanceLifecycleTests](../macos/Tests/QuotaRingTests/PerformanceLifecycleTests.swift)

<a id="t01"></a>

## 订阅节奏、时间与重置卡

- [x] **T01 · P0 · 复现　预测预热期**　5 小时只过 2 分钟、已用 10%，Windows 已预测 18 分钟后耗尽。按 Mac 在有效周期进度不足 3% 时不显示节奏或预测，也不能用于自动中心和预测提醒。测 8 分 59 秒与 9 分整。
- [x] **T02 · P1 · 源码　节奏有效范围与文案**　用量 100%、过期、无重置、超长窗口不画节奏标记。有效窗口误差绝对值不超过 2 个百分点时隐藏标记。ETA 与重置时间相同显示“预计可用至重置”，不足 1 分钟不向上舍入。
- [x] **T03 · P1 · 回归　工作日、周末与时区**　对齐每周 4/5/6/7 天及自动模式。按当地周一开始，休息日进度不前进但 ETA 跨过休息日。测夏令时、周末、跨午夜。自动按 7 天计算但隐藏周刻度，5 小时刻度独立。
- [x] **T04 · P1 · 源码　刻度与用量镜像**　Windows 刻度固定白色，浅色可读性需调整。已用和剩余切换时填充与时间标记镜像，超额／余量含义不变。隐藏刻度不关闭预测，悬停提供估算依据。
- [x] **T05 · P1 · 源码　时间精度与格式**　Windows 使用 MM/dd、本地刷新时间和截断秒。Mac 绝对时间按北京时间 yyyy.MM.dd HH:mm，刷新 HH:mm:ss，倒计时按剩余秒向上取整。测非东八区、跨年、剩 0.3 秒、刚好到期及时间缺失。费用账期仍取本地零点。
- [x] **T06 · P1 · 复现　重置卡未知、零和缺明细**　未给总数但有 1 张可用、无到期时间的卡，Windows 推算成 1 且没有日期行。总数未知时保留未知，明确 0 时隐藏。缺日期、缺部分明细分别提示，过滤已用卡，不改变服务端明细顺序。
- [x] **T07 · P1 · 源码　卡片变色和倒计时边界**　按滚动 168/72/24 小时含边界逐一换黄、橙、红。Windows 在正好 24 小时时仍用日期，应显示 24 小时倒计时。到 0 显示过期。过期快照不展示有效卡片，两个面板结果一致。

Mac 实现 · [QuotaPace](../macos/Sources/QuotaCore/QuotaPace.swift) / [QuotaDateText](../macos/Sources/QuotaCore/QuotaDateText.swift) / [ResetCards](../macos/Sources/QuotaCore/ResetCards.swift) / [QuotaMenuPresentation](../macos/Sources/QuotaCore/QuotaMenuPresentation.swift)

Windows 实现 · [Quota](../windows/app/Quota.cs) / [Details](../windows/app/Details.cs) / [Display](../windows/app/Display.cs)

行为测试 · [QuotaPaceTests](../macos/Tests/QuotaCoreTests/QuotaPaceTests.swift) / [QuotaPanelSettingsTests](../macos/Tests/QuotaCoreTests/QuotaPanelSettingsTests.swift) / [DateAndCardPresentationTests](../macos/Tests/QuotaCoreTests/DateAndCardPresentationTests.swift) / [QuotaMenuTests](../macos/Tests/QuotaCoreTests/QuotaMenuTests.swift)

<a id="w01"></a>

## 贴边、跟随与原生控件覆盖

- [x] **W01 · P1 · 源码　贴边判定与可恢复区域**　Windows 在距边 10 以内按判断顺序选边并固定露 9。Mac 取 16 以内的最近边，小尺寸露 8、其他露 14，展开距边 4。用逻辑尺寸测试四边、角落和相邻显示器，不能把其余部分漏到副屏。
- [x] **W02 · P1 · 源码　展开与收起动画**　当前动画开关只控制详情淡入。对齐贴边离开约 0.85 秒后收起、约 0.16 秒过渡。移入、拖动、开菜单、设置或紧凑卡片时取消收起，关闭动画或系统减少动态效果时立即切换。
- [ ] **W03 · P1 · 平台　多屏与全屏**　Windows 依靠 Topmost，未实现 Mac 的全屏临时位置与退出恢复。测普通最大化、无边框全屏、负坐标、100%/150% 混合缩放、拔屏。回到原显示器时自由位置不漂移、不抢焦点。
- [x] **W04 · P1 · 源码　选择正确的 Codex 窗口**　兼容 `Codex.exe` 和已注册 `OpenAI.Codex` 包中 `app/ChatGPT.exe`，排除其他安装的同名程序。优先当前桌面有焦点的可见主窗，其次最前可见主窗。已在本机确认新版主进程进入候选集，隔离窗口验证最小化、关闭、重建和跟随位移。
- [x] **W05 · P1 · 源码　跟随位置与自由位置隔离**　Windows 按整窗百分比定位。按窗口与屏幕可见交集定位，避开标题栏和边距。先拖自由环，再跟随、拖动、缩放、移出半屏、退出跟随，两个位置分别恢复且可见。
- [ ] **W06 · P1 · 平台　窗口不在场的三种状态**　Windows 过滤最小化和被隐藏窗口后会把它们当作无窗口。区分切到其他虚拟桌面、最小化、真正关闭。跨桌面不留下孤立浮环，关闭时按“没有 Codex 窗口时隐藏”决定隐藏或恢复自由位置。
- [x] **W07 · P1 · 源码　覆盖时锁定与恢复**　Windows 只有成功定位后才禁止拖动，仍能改固定偏好。覆盖期间禁止修改锁定状态，定位成功用 26 点，找不到时普通跟随并显示原因，关闭后恢复原尺寸、跟随、锁定及位置。
- [ ] **W08 · P1 · 平台　确认原生按钮身份及真实点击**　Windows 依赖按钮名称前缀和矩形，且缓存偏移。只接受窗口内部、尺寸足够且可操作的真实用量按钮。测新旧侧栏、换语言、折叠、缩放、按钮消失、再次出现。左键只打开原生用量菜单，右键仍可设置。无法确认时不转发。
- [x] **W09 · P2 · 源码　覆盖扫描与故障恢复**　现在每 3 秒全量查按钮。优先局部搜索，连续失败按 1/2/4/8/15 秒退避，成功或换窗时复位。拒绝旧窗口迟到结果，区分找不到窗口、控件不可见、调用失败。
- [ ] **W10 · P2 · 平台　系统权限与性能**　检查可访问性不可用、应用升级、新进程和权限变化后能否恢复，给出 Windows 可用的状态和处理入口。Mac 专有授权文案不移植。对比静止、拖动、关闭跟随后的扫描次数和资源释放。

Mac 实现 · [Docking](../macos/Sources/QuotaCore/Docking.swift) / [CodexFollow](../macos/Sources/QuotaCore/CodexFollow.swift) / [FullscreenDetection](../macos/Sources/QuotaCore/FullscreenDetection.swift) / [RingSpacePresentation](../macos/Sources/QuotaCore/RingSpacePresentation.swift) / [UsageSearchBackoff](../macos/Sources/QuotaCore/UsageSearchBackoff.swift) / [CodexUsageLocator](../macos/Sources/QuotaRing/CodexUsageLocator.swift) / [RingApplication](../macos/Sources/QuotaRing/RingApplication.swift)

Windows 实现 · [Positioning](../windows/app/Positioning.cs) / [RingWindow](../windows/app/RingWindow.cs) / [Settings](../windows/app/Settings.cs)

行为测试 · [CodexFollowTests](../macos/Tests/QuotaCoreTests/CodexFollowTests.swift) / [FullscreenDetectionTests](../macos/Tests/QuotaCoreTests/FullscreenDetectionTests.swift) / [RingSpacePresentationTests](../macos/Tests/QuotaCoreTests/RingSpacePresentationTests.swift) / [UsageOverlayTests](../macos/Tests/QuotaCoreTests/UsageOverlayTests.swift) / [UsageSearchBackoffTests](../macos/Tests/QuotaCoreTests/UsageSearchBackoffTests.swift) / [CodexAccessibilityActivationTests](../macos/Tests/QuotaCoreTests/CodexAccessibilityActivationTests.swift) / [AuthorizationHistoryTests](../macos/Tests/QuotaCoreTests/AuthorizationHistoryTests.swift) / [CodexApplicationRegistryTests](../macos/Tests/QuotaRingTests/CodexApplicationRegistryTests.swift)

<a id="b01"></a>

## 账号、API 费用与密钥

- [x] **B01 · P0 · 复现　默认费用账期**　Mac 默认每月 7 日，Windows 为 1 日。新安装用本地时间 7 日零点，新旧账期分界前后分别验收。用户已保存的 1 日等自定义选择不能覆盖。
- [x] **B02 · P0 · 源码　过期费用不跨账期**　Windows 仅保存金额与起止日期，展示时不检查有效期。即使刷新仍在进行，已跨账期或已达 900 秒的费用也不能当作本期金额。显示过期、最后成功时间和重试操作。
- [x] **B03 · P0 · 源码　费用响应不完整时不报成功**　Windows 缺 has_more 会视为结束，未校验结果类型，分页上限 32。缺字段、重复或空游标、错误 object、非美元和中途失败均不能显示部分总和。按 Mac 最多 100 页，合法空数组才显示 $0.00。
- [x] **B04 · P1 · 源码　配置开关与删除联动**　Windows 关闭 API 仍显示配置项，只要开启即出现费用卡，删除 Key 后开关还在。关闭时收起表单，仅启用且已配 Key 时展示费用卡。删除成功后清空费用、关闭开关并取消查询。
- [x] **B05 · P1 · 源码　保存与密钥操作失败**　Windows 首次无 Key 也会保存项目与预算，读写在 UI 线程。首次必须有可用 Key，留空只复用已有 Key。模拟读取阻塞、写入或删除失败，界面可操作、配置不误报成功、可重试。保留 Windows 用户级加密。
- [x] **B06 · P1 · 源码　切页保留未保存草稿**　Windows 每次构建页面都重建输入控件。输入项目、起始日、预算和测试 Key，切页或关窗再开，草稿应保留在会话内。保存或删除后清理密钥输入，不能写入普通偏好或日志。
- [x] **B07 · P1 · 源码　费用刷新与竞态**　Windows 每开完整面板都请求费用。对齐未满 300 秒复用、手动可强刷、同一时刻只查一次。切项目、关开功能、保存或删除 Key 时，旧响应不得覆盖新配置，离线要分清未配置与暂时离线。
- [x] **B08 · P1 · 源码　套餐识别与预算**　Windows 直接接收 planType，缺账号类型校验和独立重新识别入口。测试非 ChatGPT、未知套餐、Team、Business、Pro 100/200/500。预算手填优先，清空恢复自动，变更套餐只重算比例，不伪造新费用时间。
- [x] **B09 · P1 · 源码　费用卡信息与越额显示**　项目查询显示项目标识及悬停 ID，组织查询明确范围。预算缺失只显示费用，超额允许已用超过 100%，剩余不低于 0%。失败、过期、配置缺失提供相应提示和设置入口，费用不影响订阅环。
- [x] **B10 · P2 · 回归　短月与时区**　人工指定 29、30、31 日，经过二月再到三月应回到设定日。闰年、跨年、当地夏令时取本地月界，切换起始日后不能留旧条形图。全程用模拟费用。

Mac 实现 · [CodexAccountPlan](../macos/Sources/QuotaCore/CodexAccountPlan.swift) / [OpenAIUsage](../macos/Sources/QuotaCore/OpenAIUsage.swift) / [OpenAIUsageController](../macos/Sources/QuotaRing/OpenAIUsageController.swift)

Windows 实现 · [Costs](../windows/app/Costs.cs) / [Quota](../windows/app/Quota.cs) / [RingWindow](../windows/app/RingWindow.cs) / [Details](../windows/app/Details.cs)

行为测试 · [CodexAccountPlanTests](../macos/Tests/QuotaCoreTests/CodexAccountPlanTests.swift) / [OpenAIUsageTests](../macos/Tests/QuotaCoreTests/OpenAIUsageTests.swift) / [PerformanceLifecycleTests](../macos/Tests/QuotaRingTests/PerformanceLifecycleTests.swift)

<a id="n01"></a>

## 通知与彩带

- [x] **N01 · P0 · 源码　恢复提醒和误报**　Windows 只要截止时间改变且用量下降就可能庆祝，重启也会沿用旧样本。Mac 只比较同池 600 秒内连续有效样本。触发条件为从耗尽恢复，或剩余增加至少 10 个百分点且满足以下任一条件（截止推进超过 60 秒、剩余达到 99%）。测 1 个百分点抖动、重启、换池和长时间休眠不误报。
- [x] **N02 · P1 · 源码　无截止时间仍可预警**　Windows 遇到缺重置时间就跳过整行。Mac 用未知周期标识去重。测无截止时间的 9% → 4% → 1%，每档只提示一次，补回截止时间本身不算恢复。
- [x] **N03 · P1 · 源码　低额度与预测提醒相互独立**　Windows 用 else if 排斥两种提醒。独立开关分别生效，同一份有效数据能同时满足两类规则，各自去重。提前量覆盖 15/30/60/120 分钟，过期、未预热、耗尽时无预测。
- [x] **N04 · P1 · 回归　阈值和持久化记录**　分别测试正好 10/5/1%、一次从 12% 降到 1%、同周期重启和新周期恢复。只补最紧急一档，隐藏的周期照常监测。去重按实际池和周期隔离，按 Mac 规则淘汰超过 35 天的旧记录。
- [x] **N05 · P1 · 源码　卡片提前天数**　Windows 只给 1、3、7 天。支持 1–30 天整数，默认 3 天。两张卡同一时间到期只提醒一次，已用、缺日期和过期卡不发。关闭子项后隐藏相应输入。
- [ ] **N06 · P1 · 平台　系统通知状态**　Windows 目前用托盘气泡，缺授权状态与系统设置入口。分别在系统允许、禁止、专注模式下测试，状态无法获知时标明未知。提醒不应擅自长期恢复已隐藏的托盘。
- [ ] **N07 · P2 · 回归　彩带独立与减少动态效果**　提醒关、彩带开仍可预览和真实触发。两个周期同时恢复只播放一次，调试和无效样本不触发。验证减少动画、全屏、点击穿透和播放后释放窗口。

Mac 实现 · [QuotaAlerts](../macos/Sources/QuotaCore/QuotaAlerts.swift) / [QuotaNotificationController](../macos/Sources/QuotaRing/QuotaNotificationController.swift) / [ResetConfetti](../macos/Sources/QuotaRing/ResetConfetti.swift)

Windows 实现 · [Alerts](../windows/app/Alerts.cs) / [Settings](../windows/app/Settings.cs) / [Preferences](../windows/app/Preferences.cs)

行为测试 · [QuotaAlertsTests](../macos/Tests/QuotaCoreTests/QuotaAlertsTests.swift)

<a id="d01"></a>

## 调试、更新与交付

- [x] **D01 · P1 · 复现　模拟倒计时真的走动**　Windows 每次读取模拟数据都重新加 3 天和 2 小时。优先保留真实截止时间。没有 5 小时截止时，仅进入调试时生成一次 1 小时后的时间。等待 60 秒，提示和两个面板应同步减少 60 秒。
- [x] **D02 · P1 · 源码　调试隔离和退出**　Mac 切换调试会取消旧请求并清空恢复基线。Windows 快速开关可能接收旧响应，且隐藏真实卡片。保留真实元数据、明确标注模拟值，不触发告警或写入模拟值，退出立即刷新。
- [x] **D03 · P2 · 源码　调试窗口与诊断**　Windows 五连击后只有隐藏页和两个滑杆。补齐独立窗口、精确用量读数、周期选择和可复制的窗口诊断。诊断只含位置、屏幕、跟随与覆盖状态，不能带敏感账号内容。
- [x] **R01 · P1 · 平台　更新检查与可用版本**　Windows 仅查 GitHub 最新发布，含 Windows 字样未必就是匹配的 x64 包。测试只有 Mac 包、旧版本、同版本、预发布、网络错误和有效新包。只在有可用目标包时报告更新，手动与每小时自动检查独立。
- [x] **R02 · P1 · 平台　真实安装和失败恢复**　普通预览版缺 Windows 更新公钥，自动安装入口不可用。使用隔离测试版本验证发布产物、签名校验、替换、重启、设置保留和失败恢复。现有签名单测不能代替完成一次升级。
- [x] **R03 · P2 · 源码　发布流程**　Windows 工作流只编译和测试，正式发布流程仍以 Mac 为主。确认 x64 产物命名、版本、签名、校验和、许可证、下载说明和升级路径相互一致。先在本地或测试发布演练，不在本轮发布。
- [x] **R04 · P1 · 源码　把差异变成可重复测试**　Windows 当前用一个控制台测试程序和独立 smoke 入口。按本清单建立固定时间、模拟 App Server、模拟费用和状态序列测试。让 CI 运行离线回归，有桌面的环境再跑交互验收。
- [ ] **R05 · P2 · 回归　跨平台交付核验**　Mac 跑原 Swift 测试、跟随、覆盖和全屏检查，Windows 跑编译、离线断言、模拟 UI、混合 DPI、虚拟桌面和真实登录流程。两边共用脱敏输入，记录版本、分辨率、系统和未测项。

Mac 实现 · [QuotaDebugState](../macos/Sources/QuotaCore/QuotaDebugState.swift) / [DebugWindow](../macos/Sources/QuotaRing/DebugWindow.swift) / [AppUpdater](../macos/Sources/QuotaRing/AppUpdater.swift) / [RingApplication](../macos/Sources/QuotaRing/RingApplication.swift)

Windows 实现 · [RingWindow](../windows/app/RingWindow.cs) / [Settings](../windows/app/Settings.cs) / [Alerts](../windows/app/Alerts.cs) / [Updates](../windows/app/Updates.cs) / [Smoke](../windows/app/Smoke.cs)

行为测试 · [HoverAndDebugTests](../macos/Tests/QuotaCoreTests/HoverAndDebugTests.swift) / [PerformanceLifecycleTests](../macos/Tests/QuotaRingTests/PerformanceLifecycleTests.swift)

## 复验清单

第三轮先做前 7 项 P1，再做后 4 项 P2。表中每行分开记录自动化证据和实际环境验收，两列都满足后再勾选。手测时先记下原开关，结束后还原。有未保存的 API 草稿时请先保存，退出程序会丢弃草稿。

| 编号 | 第三轮完成的工作 | 仍需实测 |
|---|---|---|
| U01 | 「关于」连点应用图标 5 次，打开「启用调试」后，托盘默认在一个图标里显示双环，悬停显示两个带调试标记的读数，无需更换账号。已测关闭调试恢复原偏好。 | 检查时钟旁和 ∧ 折叠区。悬停看两个读数，左右键均打开同一个完整用量面板，再点任一键收起。关闭调试开关后恢复原图标，退出应用无残留。有双周期账号时再查真实重置时间。 |
| U08 | 「调试 → 聚焦圆环」支持键盘定位。程序实际调用辅助功能接口，已验证打开紧凑卡片、在环旁展开菜单和收起菜单。移出时立即关提示。 | 用讲述人读单环、双环和离线状态。按 Enter、Shift+F10 与 Esc，核对朗读、焦点、打开和收起。悬停约 350 毫秒后提示，拖动或移出消失。 |
| S03 | 注册和取消后读回完整命令。模拟带空格路径、程序搬迁、系统禁用、拒绝写入、静默失败、取消注册。未修改真实启动项。 | 在测试用户下启用并重新登录，确认仅一个实例。在 Windows 启动应用中禁用后回到通用页，应提示系统禁用。移动测试副本后核对路径提示，最后关闭开关。 |
| W03 | 启用逐显示器 DPI。排除 Explorer 桌面，模拟负坐标 150% 屏幕、全屏临时拖动、拔屏回到 100% 主屏、重连后恢复原位置。 | 单屏先在自由模式进出全屏，移动圆环并打开设置，检查退出后恢复。混合缩放、真实拔插与焦点留待有第二块屏幕时测试。 |
| W06 | 结合[虚拟桌面查询](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ivirtualdesktopmanager-iswindowoncurrentvirtualdesktop)和 DWM 隐藏标记。原生测试覆盖最小化、关闭和重建，模拟桌面查询不可用。 | 在 Windows 打开跟随并关闭「没有 Codex 窗口时隐藏」。把 Codex 移至另一虚拟桌面，原桌面不应残留圆环，移回后应恢复。关闭最后一个窗口后应回到自由位置。 |
| W08 | 按 Mac 逻辑要求整个按钮都在侧栏或页脚矩形内。隔离窗口以 200% 缩放验证覆盖中心、左键只调用一次、右键菜单、中英文、折叠、恢复、变宽、失效拒绝调用和错误父窗。 | 在实际 Codex 新旧侧栏切换语言和缩放，折叠后展开。仅覆盖成功时左键打开原生用量菜单，右键打开设置菜单。失败时用「重新查找额度控件」。 |
| N06 | 调试窗口的「窗口信息」可发不含账户信息的测试通知。独立临时图标复用并重置 10 秒计时，已测重绘、重叠和清理。 | 隐藏常规托盘图标后点测试通知，间隔 5 秒再点一次。核对最后一次后约 10 秒图标消失。分别观察允许、禁用、专注时的状态和实际送达。系统状态无法证明单应用送达。 |
| S06 | 原生 TogglePattern、导航名称、重建后按控件标识恢复焦点、紧凑面板键盘焦点和系统配色。通过模拟高对比度和开关状态接口检查。 | 实际高对比度下用 Tab、空格走完设置和两个面板，讲述人读开关状态和额度。检查切换后焦点是否仍在同一项。 |
| W10 | 移动期间暂停新控件探测。允许手动重查，诊断含扫描、命中、异常次数和耗时。隔离窗口移动 8 次，8 次缓存命中，0 次全量扫描。 | 在真实 Codex 静止、持续拖动、重启和关闭跟随后各记一次诊断。权限恢复后重查，确认扫描不持续增长、关闭跟随后 CPU 回落。 |
| N07 | 本轮系统允许动画。已测禁用动画、调试、重复触发保护，真实 WPF 窗口检查不激活和穿透样式、播放后释放、提前关闭清理。 | 关闭额度提醒，开启彩带，在桌面和全屏分别预览。播放中点击下层按钮，核对焦点不变、按钮响应、结束后没有残留窗口。 |
| R05 | Windows 10.0.26200.0，单屏 200%，版本 0.8.8，真实账号仅返回 10080 分钟。移植 [Swift 页脚与跨屏样例](../macos/Tests/QuotaCoreTests/UsageOverlayTests.swift)，在 100%、150%、200% 验证按钮命中和聊天区排除。 | Mac 运行下方步骤并记录结果。Windows 仍缺实际双屏、跨虚拟桌面、真实双周期等场景。 |

### 两端对照步骤

1. Mac 项目根目录执行 `zsh macos/test.sh`，需要本地构建时执行 `zsh macos/build.sh`，打开 `macos/build/CodexRing.app`。Windows 在项目根目录执行 `./windows/test.ps1 -NativeChecks -Live`。其中 `-Live` 只读本地登录态，结果不打印邮箱。
2. 用相同模拟输入，本周已用 38%、5 小时已用 77%。双选后比较剩余 62% 和 23%、内外圈、切换中心及左右键。退出调试再测真实账号。
3. 普通跟随下最小化和还原 Codex。关闭跟随后进入全屏，拖动圆环并退出。开启覆盖后收起和展开侧栏，点一次圆环。记录每步位置、焦点和打开的菜单。
4. 回传系统、Codex 版本、屏幕分辨率与缩放、测试通过或失败数、出现差异的步骤。无需邮箱、密钥或完整日志。

## 验证记录

### 第三轮

- `a514df1` 覆盖 7 项 P1。`67f82d6` 补充 P2、双周期预览自动还原、跨平台坐标样例与模拟回归。
- `./windows/test.ps1 -NativeChecks -Live` 编译无警告和错误，离线断言、原生窗口、动画清理和只读登录检查通过。8 次移动缓存测试用时 37 毫秒，仅代表本机隔离窗口。
- 单文件发布后重新运行 `--smoke`。实际窗口渲染四个角的 alpha 均为 0，中心为 246。仅测试进程使用软件渲染，便于桌面断开时继续检查透明度。

### 第二轮

| 提交 | 覆盖与结果 |
|---|---|
| `c96b465` | F04、F07、D02。模拟安装路径、401、协议错误、连接中断、超时退出、手动连点和调试取消。失败保留最后成功时间，退出调试立即恢复真实查询。 |
| `87a10c8` | S02、S04、T03、T04、T07、N02–N05。验证周期选择、偏好恢复、纽约夏令时周末、用量刻度镜像、168/72/24 小时、无重置提醒、跳档及 1–30 天。U04、U09、B09、D01 同测两种面板切换、菜单顺序和禁用、项目范围、费用错误入口、固定时钟推进 60 秒。 |
| `b897f85` | U06、U07。两套主题、五种尺寸、单环和双环共 20 个组合，检查实际画笔宽度、标签、三位数、阈值及圆弧双侧采样。 |
| `dbb933c`、`0e952f1` | W01、W02、W04、W05、W07、W09。检查收起时可见宽度、菜单展开、跟随位置隔离、原尺寸恢复、扫描延迟序列与缓存。原生窗口测试单独创建主窗和辅助窗，验证最小化、关闭、重建和控件归属。U10 测长列表滚到底后 60 次更新，滚动位置与卡片实例保持稳定，关窗清理计时回调。 |
| `abfdc40` | R01、R02、R04。仅匹配新版正式 x64 文件。隔离测试在临时目录构建 1.2.3 和 1.2.4，错误签名和版本不符均被拒绝。替换后模拟故障成功回滚，再次升级重启并读回独立的测试偏好。 |
| `68ada05` | S05、D03。跟随系统及五种语言切换，检查标题、菜单和占位符。独立调试窗提供精确输入、周期选择、可复制的窗口诊断。 |
| `098de56` | R03。用内存中的临时签名密钥演练打包，在本机核验程序启动和四个文件摘要。更新了 CI 配置，未触发远端工作流，未发布版本。 |

可复跑 [行为测试](../windows/app/BehaviorChecks.cs)、[协议测试](../windows/tests/FakeServer.cs)、[计费与提醒测试](../windows/tests/ParityTests.cs) 和[隔离升级演练](../windows/test-upgrade.ps1)。本机执行方式见 [Windows 说明](../windows/README.md)。

### 第一轮

| 本地提交 | 输入与验证结果 |
|---|---|
| `a130dad` | Q01–Q04、F01–F03、T01。先在旧版跑出 5 个失败断言。修复后测试覆盖手选池缺失、用量为空、5 小时到期、300/301 秒、重连去重、漏行后 15 秒补查、预热 8:59/9:00。断网用模拟事件，未中断真实网卡。 |
| `03f8cb1` | F06、B01–B03、B10、N01。检查子进程环境、工作目录、月界、夏令时、900 秒失效、无效费用页、重复游标、第 100 页、恢复抖动与长间隔。费用与提醒使用模拟数据。 |
| `dae9969` | U03、S01。初次安装与旧版偏好分别测试。完整面板包含账号、订阅、费用，点击圆环只有订阅和重置卡。U10 连续 60 次更新保持卡片实例，仍需验证滚动、焦点和释放。 |
| `f7f621e` | W01–W09 部分完成。模拟四边、负坐标副屏、标题栏和原生按钮候选范围。混合 DPI、全屏、虚拟桌面、侧栏真实点击均留待实测。 |
| `0509272`、`2edc9e1` | 修复打包脚本。U01 部分完成，U02 已验证。双选为 62/23，单选只保留对应图标。过期的 5 小时不借用周值。关闭数字只留应用名，关闭托盘隐藏两枚图标。启动时只创建一个圆环窗口。 |
| `2edc9e1` 补测 | Q05–Q07、U05、T02、T05、T06。测试池别名、空映射与 null、100 毫秒预测差、26.5%、预估不足一分钟、北京时间跨年、剩余 0.3 秒、重置卡总数未知与明细缺失。D01 已测调试截止时间固定，尚待真实持续计时。 |
| `d08da70`、`f402105` | F05、F06。用[模拟子进程](../windows/tests/FakeServer.cs)延迟账号请求，额度先返回。检查只读请求、环境隔离、退出取消和拒绝来自子进程的反向请求。WPF 测试验证额度失败不清套餐，切换账号清空旧额度，退出登录不沿用自动预算。F07 还缺不同安装方式的实机矩阵。 |
| `6cdefb0` | B04–B08。测试模拟密钥读取阻塞、写入失败重试、删除失败与成功、草稿切页和关窗、手填预算和自动识别、300 秒费用复用、取消后迟到响应和断网。B09 已测超额 125% 与剩余 0%，错误引导还需核对。所有密钥和费用均来自测试替身，未调用真实费用接口。 |

在 Windows 运行 [离线及本机接入测试](../windows/test.ps1) 和打包版 [界面测试](../windows/app/Smoke.cs)。构建 0 错误、0 警告，14 张模拟预览。本机 Codex 可返回账号、套餐及 10080 分钟额度。双周期采用模拟值。隐私扫描与 4 项 Python 测试通过。

本机未在 macOS 运行 Swift 测试。通知区域实际排序和收纳、系统通知、真实费用与签名发布仍需单独验收。界面模拟不代替实机结果。

**后续记录格式**　`编号 · 输入与环境 · 期望 · 实际 · 证据路径或测试名 · 提交号`。仅使用脱敏数据。Windows 参考[构建说明](../windows/README.md)，Mac 参考[开发说明](development.md)。视觉参照见[圆环](images/rings.png)、[详情](images/menu-panel.png)、[圆环设置](images/ring-settings.png)、[提醒](images/alert-settings.png)、[API](images/api-settings.png)和[关于](images/about-settings.png)。
