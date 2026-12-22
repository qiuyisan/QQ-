# QQ 轻提醒（QQLightNotify）

一个常驻 Windows 系统托盘的桌面小工具：QQ 收到新消息时，**不用打开聊天窗口**，就能在屏幕上一个可调节的位置看到浮窗，显示「发消息的人 + 消息摘要」。

消息摘要最多显示 **10 个字**；超过 10 个字时，只显示前 10 个字并追加 `...`，不会把后半句露在屏幕上。

![浮窗预览](docs/preview-overlay.png)

![设置界面](docs/preview-settings.png)

> 上面的界面由程序实际渲染得到。设置截图拍摄时，这台测试机的 Windows 通知总开关处于关闭状态，因此程序如实显示黄色提示“系统通知已关闭”，而不是假装正在监听。

## 先看这三条前提

QQ 轻提醒使用 **Windows 官方通知监听接口**，不注入、不修改 QQ，也不解密 QQ 数据库。因此：

1. **QQ 必须已登录并保持运行**（可以直接最小化到托盘，不需要打开聊天窗口）。
2. **QQ 自己必须产生 Windows 系统通知**：在 QQ 的「设置 → 消息通知」中开启系统通知提醒，并且不要屏蔽想接收提醒的会话/群。
3. **Windows 必须允许系统通知**：Windows 通知总开关打开，允许 QQ 发送通知，并保留通知内容预览（不要开启“隐藏通知内容”）。

如果 QQ 完全退出、被设为免打扰，或者 QQ/Windows 关闭了通知，那么系统不会产生通知，本程序也就收不到消息。这是所有“不侵入 QQ”的方案共同的边界。

## 直接运行

1. 打开 [dist/QQLightNotify.exe](dist/QQLightNotify.exe)（或下载 [dist/QQLightNotify-1.0.1.zip](dist/QQLightNotify-1.0.1.zip)，解压后运行其中的 `QQLightNotify.exe`）。无需安装；Windows 10/11 x64 自带的 .NET Framework 4.8 即可运行。
2. 首次启动会打开设置窗口，并自动向 Windows 请求一次“读取通知”的权限。若系统弹出提示，请选择 **允许**。
3. 按窗口左下角状态调整：
   - 绿色 **正在监听**：QQ、Windows 通知与权限都正常。
   - 黄色 **系统通知已关闭**：点击右下角 **打开通知设置**，打开 Windows 通知总开关并允许 QQ 通知。
   - 黄色 **QQ 通知已关闭**：在 Windows 通知设置里允许 QQ 通知。
   - 黄色 **等待 QQ 启动 / QQ 未运行**：登录并启动 QQ；最小化到托盘即可。
4. 点击 **发送测试提醒**。几秒后浮窗出现，显示“测试发送者”和截断后的摘要；几秒后自动隐藏，程序继续驻留托盘。
5. 点击 **预览并拖动**，浮窗会一直显示示例预览。按住卡片拖到想要的位置，或直接点选位置预设、填写 X/Y 坐标。点击 **结束预览** 退出预览。

关闭设置窗口时程序不会退出，只是在系统托盘里继续守候。左键单击托盘图标可以重新打开设置；右键单击可以暂停提醒、开机自启或退出。

## 功能说明

### 新消息浮窗

- 始终置顶、不抢焦点；支持深色圆角卡片、发送者首字头像和显示进度线。
- 显示 **发送者 + 消息摘要**。摘要按“用户感知的字”计数：中文、英文字母、数字都算一个；一个 emoji、带肤色的 emoji、ZWJ 组合表情（如 👨‍👩‍👧‍👦）和一个国旗也算一个。
- 摘要不超过 10 个字时完整显示，不加省略号；超过 10 个字时只显示前 10 个字并追加 `...`。换行、制表符和多余空格会被合并成空格，不可见的双向控制字符会被移除。
- 默认显示 6 秒；可在设置中用滑块调整为 3–15 秒。按住浮窗拖动期间计时会暂停，松手后重新计时。
- 连续收到多条新消息时按到达顺序逐条显示（最多排队 8 条待显示）。同一通知被 QQ 更新内容时，会当作一条新提醒显示。
- 程序启动前已经在通知中心里的历史通知不会重放。

### 位置调节

- **拖动**：直接按住浮窗卡片拖到任意位置（系统托盘 → 预览并调整位置）。
- **预设**：左上、右上、左下、右下、居中。
- **精确坐标**：输入 X/Y，或直接点击“恢复默认”。支持多显示器，可在“屏幕”下拉框中选择目标显示器；坐标使用 Windows 物理像素。
- **边缘吸附**：拖到工作区边缘 24 像素内会自动贴边。
- 位置与设置保存在 `%LOCALAPPDATA%\QQLightNotify\config.json`，重启后继续生效；换屏幕或分辨率变化时会自动把浮窗拉回可见范围。

### 其他

- **暂停提醒**：暂停后仍保持监听和记录，但不弹出浮窗；恢复后不会补发暂停期间的消息（设置里和托盘右键都有开关）。
- **开机自动启动**：写入 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`，登录后以 `--background` 静默驻留托盘。如果系统策略禁止写启动项，设置会恢复原状态并提示原因。
- **单实例**：再次双击程序会唤起已有实例的设置窗口，而不是启动第二份。
- **命令行测试**：程序已运行时执行下面命令，会在已有实例中弹出测试提醒；程序未运行时则会启动托盘并显示测试提醒：

  ```powershell
  .\QQLightNotify.exe --test "测试发送者" "这是一条超过十个字的测试消息"
  ```

### 隐私与边界

- 通过 Windows 官方 `UserNotificationListener` 读取 QQ 通知。Windows 10 的非打包桌面进程读不到 Win32 应用（包括 QQ）的 `AppInfo`，因此本程序还会**只读**查询 Windows 通知索引（`%LOCALAPPDATA%\Microsoft\Windows\Notifications\wpndatabase.db`）中的“通知 ID → 来源应用标识”对应关系来确认通知来自 QQ；只读取通知 ID 和应用标识，不读取索引里的通知正文或载荷，也不会修改、点击或清除系统通知。QQ 音乐、QQ 游戏、QQ 浏览器等不会被误收。
- 不读取 QQ 窗口、QQ 数据库或进程内存，不截屏，不注入 DLL，不发送任何网络请求。
- 发送者、消息正文只存在于内存队列，**不写入日志或配置文件**；日志只记录权限状态、异常和计数。配置里只有位置、时长、暂停、开机自启等设置。
- Windows 通知中心自己的历史记录由 Windows 管理，本程序不会修改、点击或清除系统通知。
- 发送者取自 QQ 通知的第一行文本。群消息的标题格式由 QQ 版本决定：多数情况下第一行是发言人，部分版本可能是群名；消息摘要始终取后续正文。若 QQ 或 Windows 关闭了“显示通知内容”，则只能得到“发来一条新消息”之类的占位提示。
- 仅支持 Windows 10（1809 及以上）/ Windows 11 x64。不支持 Windows 7、macOS、Linux 或纯手机 QQ。

## 常见问题

**状态显示“系统通知已关闭”，但 QQ 通知明明是开的？**  
这是 Windows 的全局通知总开关（`HKCU\Software\Microsoft\Windows\CurrentVersion\PushNotifications\ToastEnabled`）被关掉了。点击设置右下角的 **打开通知设置**，或在 Windows 设置中打开“通知和操作 / 通知”。本程序不会擅自修改你的系统开关。

**状态是“正在监听”，但没有任何浮窗？**  
依次检查：QQ 是否最小化到托盘并已登录；QQ 自身是否开启“系统通知提醒”；会话/群是否被屏蔽或免打扰；Windows 是否开启专注助手/勿扰模式；是否开启了“隐藏通知内容”。也可以让好友发一条包含十几个字的消息，并观察 Windows 是否先弹出了 QQ 自身的通知——只有 QQ 先发出通知，本程序才读得到。

**显示“读取异常”或错误码 0x80070490？**  
说明 Windows 还没为 QQ 注册好通知通道。先启动/登录一次 QQ，在 QQ 中确认系统通知开关能正常打开，再回到设置点“重新授权”。Windows 通知服务异常时，重启 Windows 后通常恢复。

**已经显示“正在监听”，QQ 也有系统通知，但日志里反复出现 `NotImplementedException`？**
那是旧版 1.0.0 的问题：Windows 10 的未打包桌面进程读取 Win32 QQ 通知的 `AppInfo` 会抛异常，旧版会因此跳过通知。请更新到 **1.0.1**，并先从托盘右键退出旧版，再运行新版。更新后日志里不应再出现 `One notification could not be read | NotImplementedException`。

**如何设置 QQ 的系统通知？**  
QQ 9.9.x 里通常在「设置 → 消息通知」中，打开“系统通知提醒”（不同版本名称可能略有不同），并按需要开启“群消息”“好友消息”。QQ 要保持登录和运行。  
Windows 10 在「设置 → 系统 → 通知和操作」，Windows 11 在「设置 → 系统 → 通知」：打开通知总开关，找到 QQ 并允许通知、显示横幅和通知内容。

**退出和卸载？**  
托盘右键 →「退出 QQ 轻提醒」。先在设置里关掉“开机自动启动”（或删除注册表 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 下的 `QQLightNotify` 值），再删除程序目录；`%LOCALAPPDATA%\QQLightNotify` 里只有设置和运行日志，可以一并删除。

## 文件与源码

```
dist/
  QQLightNotify.exe          直接运行的 64 位程序（约 230 KB，免安装）
  QQLightNotify.exe.config   .NET Framework 4.8 启动配置
  QQLightNotify-1.0.1.zip    可直接分发的压缩包
docs/                        界面预览、图标
src/                         全部 C# / XAML 源码
  ref/                       编译所需的 Windows SDK 引用元数据（不进入发布包）
tools/                       图标与预览图的生成脚本
tests/                       69 项单元测试 + 41 项桌面集成检查
build.ps1                    一键编译、测试、打包
```

## 从源码构建

只需要 Windows 自带的 .NET Framework 4.8 x64 编译器（`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`）和 PowerShell 5.1+；不需要安装 .NET SDK、Node.js 或任何第三方包，也不需要联网。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

该命令会编译程序、带上 Win32 图标与清单，并运行单元测试。要同时生成发布压缩包：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Zip
```

在有交互桌面的 Windows 会话中可运行集成检查（会临时显示并关闭程序窗口，结束后清理测试进程；运行前请先退出已经打开的 QQ 轻提醒）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\integration-test.ps1
```

## 已做的验证

- **单元测试 69 项全部通过**：空白/换行/双向字符清理、中文/英文/emoji/ZWJ 家庭表情/国旗/组合音标按字计数、10 字截断（不泄露第 11 字之后的正文）、发送者与正文解析、QQ 应用身份匹配、多显示器/负坐标/边缘吸附、配置读写、通知基线不重放与去重/原位更新。
- **桌面集成检查 41 项全部通过**（Windows 10 19045、1366×768）：设置窗口启动、位置预设即时移动浮窗、真实预览与测试提醒的可见文字（通过 UI Automation 读取）、自动隐藏、暂停/恢复、时长滑块、手动输入 X/Y、恢复默认、关闭设置后驻留托盘、第二次启动唤起设置、`--test` 转发到已运行实例、自定义位置跨重启保留、现有 Windows 通知存在时轮询不报错等。
- **Windows API 读取路径**：在这台机器上 `UserNotificationListener.GetAccessStatus()` 返回 `Allowed`，`GetNotificationsAsync(NotificationKinds.Toast)` 可正常调用并建立基线。  
- **2026-12-22 修复的真实问题**：在 Windows 10 未打包的 .NET Framework 进程中，`UserNotification.AppInfo` 对 Win32 应用（例如 QQ）的通知会抛出 `NotImplementedException`。旧版因此会跳过 QQ 通知，并在日志里每 0.5 秒反复写 `One notification could not be read | NotImplementedException`。v1.0.1 改为从 Windows 通知索引只读识别 QQ，`AppInfo` 仅作回退；已用真实 `UserNotification` 对象验证“通知 ID → 来源 QQ → 读取标题/正文”的路径，并确认存在 Windows 通知时轮询不再报错。
- **仍需在本机确认的一环**：测试会话尚未收到一条新的真实 QQ 消息，因此“QQ 发来一条新系统通知 → 浮窗自动出现”的实时闭环请在你的 QQ 登录后发一条消息确认。Windows 通知总开关此前关闭过，现已开启；通知文字解析、来源过滤、去重、浮窗显示由单元测试、真实通知对象验证和桌面集成检查覆盖。
- **开机自启**：写入的是当前用户的标准 `Run` 启动项。本次受策略限制的测试会话不允许写注册表，程序按设计提示失败并恢复了开关；没有把“已实测开机自启”算在通过项里。

## 许可证与参考

本项目按 **GNU Affero General Public License v3.0（AGPL-3.0）** 发布，详见仓库根目录的 `LICENSE` 文件。`src/ref/` 中的 `.winmd` 引用元数据取自 Microsoft 的 `Microsoft.Windows.SDK.Contracts` NuGet 包（Windows SDK 许可），仅用于编译时解析 Windows 运行时 API，详见该目录的 `README.txt`。

实现参考了 Microsoft 的 [通知监听器文档](https://learn.microsoft.com/windows/apps/develop/notifications/app-notifications/notification-listener)、Microsoft Q&A 的 [AppInfo throws NotImplementedException](https://learn.microsoft.com/en-ie/answers/questions/343672/c-uwp-appinfo-throws-notimplementedexception?orderby=oldest&page=1) 讨论，以及 QQ 通知结构相关的公开研究（QQBackup / qq-mcp 等）对 Windows 通知监听边界的说明。
