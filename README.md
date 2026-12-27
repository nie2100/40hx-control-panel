# 40HX Control Panel

面向 NVIDIA 显卡的独立 Windows 控制面板，最初为 CMP 40HX（TU106，换 DEVID 后
显示为 RTX 2070）编写。支持功耗墙、核心频率下限、风扇下限、显存频率/实时 RPM
监控，以及可选的 V19 显存恒频 7001 补丁。功耗/核心/风扇/显存监控使用标准
`nvidia-smi` 和 NVML，其他 NVIDIA 型号经过适配也可使用。

**它不是一键解锁包**，也不负责解锁显卡；它是在解锁后的卡上做日常控制的独立工具。
项目名、窗口标题、托盘名和 exe 名为英文，界面按钮/标签目前保持简体中文。

[![40HX Control Panel](docs/panel.png)](docs/panel.png)

## 功能

- **功耗墙**：读取/设置 `power.limit`。
- **核心频率下限**：`nvidia-smi -lgc 下限,上限`，默认 900 MHz；可勾选“固定值锁定”，
  恢复默认走 `-rgc`。
- **显存频率**：显示 `clocks.current.memory`。
- **实时风扇 RPM**：调用 `nvmlDeviceGetFanSpeedRPM`，在风扇百分比后显示
  `风扇: 36 % / 1301 RPM`；接口不可用时只显示百分比。
- **风扇下限**：软件闭环。自动温控为主，低于下限时拉回下限，自动目标高于下限时
  保持自动。点“自动温控”或正常退出程序会恢复自动。
- **V19 显存恒频 7001**：可选、带哈希校验的 12 字节 `vbios` 注册表补丁，支持应用/
  撤销；需重启驱动或冷启动生效；默认不应用。只对已知的 40HX V19 镜像生效。
- **开机保持**：在 exe 同目录写 `40hx-panel.ini`，创建当前用户的登录任务
  `40HX Control Panel Keep`。
  - 风扇下限已启用：登录后用 `--background` 常驻（托盘），维持风扇下限；再次启动
    exe 会唤起已有窗口。
  - 风扇下限未启用：登录任务只执行一次 `--apply-saved`，应用功耗/核心后退出，
    不留下后台进程。
  - 要连风扇下限一起保持：先设置并点“应用下限”，再勾“开机保持”。
- **满载测试**：CUDA 烧机（PTX `sm_75`），用于观察温度、功耗和风扇。主要面向
  Turing；其他架构可能需要改 PTX 目标。

## 快速开始

1. 下载仓库根目录的 [`40HX Control Panel.exe`](./40HX%20Control%20Panel.exe)
   （或从 Release 下载）。
2. 右键 → 以管理员身份运行。程序通过 manifest 要求管理员权限。
3. 打开后直接显示当前 GPU 状态，无需安装。
4. 运行时在 exe 同目录生成 `40hx.log`；启用“开机保持”后生成 `40hx-panel.ini`。

环境要求：

- Windows 10/11，.NET Framework 4.8（使用系统自带 csc 编译）。
- NVIDIA 驱动提供 `nvidia-smi` 与 `nvml.dll`。
- 管理员权限（UAC）。
- 目前 GPU 索引固定为 0；多卡系统需要改源码。

## V19 显存恒频补丁（先看这里）

V19 按钮修改显示类键下的 `vbios` 二进制值：

```
HKLM\SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}
```

- 只接受已知的 40HX V19 镜像。程序会校验 SHA-256 以及 PS[0]/PS[3] 字节后再写入；
  未知 `vbios` 会被拒绝。
- 已知原版 → 补丁版：
  - `b295b4ac…` → `99d303d8…`（本机 40HX 测试镜像）
  - `dfe7ed94…` → `3f943584…`（Sbaoor-fly 的 V19 参考镜像）
- 12 字节补丁位于偏移 `0x2BB70` 和 `0x2BC33`；`0x4E1FF` 的校验和会重算并复核。
- 应用后需要重启（或重载驱动）才会看到显存 7001 MHz；重启前界面仍显示当前值。
- **切换 DEVID、运行一键解锁包、升级驱动前，必须先点“撤销补丁”并重启。**
  界面上有红字提示，应用前也会弹确认框。
- 本程序不内置 VBIOS、不刷写 SPI、不启用显示输出；只改注册表 `vbios`。
- 其他型号点击按钮会提示“vbios 不是已知 V19”并拒绝写入，不要绕过检查。

## 开机保持

- 配置文件 `40hx-panel.ini` 在 exe 同目录，保存功耗、核心值和模式、风扇下限
  （关闭时为 `-1`）。
- 计划任务名为 `40HX Control Panel Keep`，当前用户登录时触发，使用
  `InteractiveToken` + `HighestAvailable`，动作指向 exe 绝对路径。
- 移动 exe 后，请取消再勾选“开机保持”以刷新任务路径。
- 保持开启且风扇下限开启时，点窗口 X 会隐藏到托盘；托盘“退出”会停止进程并恢复
  自动风扇。再次启动 exe 会唤起已有窗口，不会启动第二个控制器。
- 保持开启但风扇下限关闭时，点 X 直接退出；下次登录只做一次性应用，不常驻。
- 不要用任务管理器强制结束后台进程：强制结束时不会执行风扇清理，风扇可能停在最后
  一次手动下限；需要重新打开面板点“自动温控”（或重启）恢复。

## 其他 NVIDIA 显卡 / 适配说明

通用部分是功耗墙、核心下限/固定、风扇下限、显存频率/RPM、状态和烧机测试，不依赖
“40HX”这个型号名。用于其他型号前注意：

- 程序固定 GPU 索引 0，使用驱动提供的 `nvidia-smi` 字段；老驱动或特殊型号可能
  显示 `[N/A]`。
- `clocks.max.graphics` 作为核心上限；默认 900 MHz 是 40HX 的降压/稳定做法，
  不是通用值。
- 风扇范围用 `nvmlDeviceGetMinMaxFanSpeed` 查询；RPM 支持取决于型号/驱动，取不到
  时退回百分比。
- V19 按钮是 40HX 专用。支持其他 VBIOS 需要加入对应原版/补丁 SHA-256、偏移并
  重新验证校验和；不要把 40HX 补丁用在其他型号。
- 烧机 PTX 是 `sm_75`，其他架构可能无法运行；可以不用烧机，只使用功耗/核心/
  风扇/监控。
- 任务名和配置文件名按用户共享；同一用户只运行一个控制面板实例。

## 构建

整个程序是一个 C# 源文件加 Win32 manifest：

```
src\40hx-gui.cs
src\40hx.manifest
build.ps1
```

PowerShell：

```powershell
.\build.ps1
```

手动命令（64 位编译器示例）：

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" `
  /nologo /target:winexe /out:"40HX Control Panel.exe" `
  /win32manifest:src\40hx.manifest `
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
  src\40hx-gui.cs
```

源码按 .NET Framework 4.x WinForms 编译，PE32，manifest 要求
`requireAdministrator` 和 DPI aware。中文源码字符串需要文件保留 UTF-8 BOM。

## 实测（CMP 40HX，驱动 621.47）

- 核心下限 900 MHz 可用；该值是这张 40HX 上针对低功耗档位切换闪屏/顿挫的经验值，
  不是所有卡的通用结论。
- 风扇下限目标 50% 时，实测采样约 41~53%（`sec1=41, sec2=53, sec3=52, sec4=47,
  sec5=46, sec6=48, sec7=51, sec8=49`）；停止后 1 秒仍约 44%，随后回到自动目标
  36%。这是软件闭环的控制目标，不是硬件保证。
- 36% 时 RPM 实测约 1301，界面显示正常。
- V19 离线 SHA-256 往返：`b295b4ac…` → `99d303d8…` → `b295b4ac…`。
  真实注册表应用/撤销后回到原版；测试期间没有重启，驱动仍加载原版。
- 登录任务：风扇下限关闭模式创建 `--apply-saved`，执行后退出、无后台进程；风扇
  下限开启模式创建 `--background`，后台常驻、托盘和再次启动唤起窗口测试通过。
- 任务创建已检查 `/Create` 退出码并回读 XML 核对命令、参数、工作目录；带空格的
  `40HX Control Panel.exe` 路径实测通过。

以上是单卡/单驱动上的结果，其他型号、VBIOS 版本和驱动需要自行验证。

## 已知限制

- **V19 没有自动原版备份**：目前只有哈希/PS 字节/校验和/回读校验，以及撤销功能；
  多显示键或部分写入失败时没有自动回滚，也没有把原 `vbios` 自动落盘备份。应用前
  请自行备份原 VBIOS 镜像；其他型号请勿使用 40HX 补丁。
- **强制结束可能留下手动风扇**：正常退出、托盘退出、自动温控和
  `--apply-saved` 会恢复自动；任务管理器强杀或崩溃不会执行清理，也没有外部看门狗。
  请使用托盘“退出”或“自动温控”。
- **登录时序**：登录任务用 `schtasks /Run` 实测过动作，但没有在不同机器上完整走
  真正注销/重启的循环；开机就登录时若驱动尚未就绪，一次性的功耗/核心应用可能失败
  且不会自动重试。首次使用请自行验证。
- **风扇下限以 fan0 目标为判据**：双风扇卡的两个风扇目标可能不同；当前只读 fan0
  的目标，低于下限时把两个风扇都设为下限。
- **界面为中文**：项目名/窗口标题/托盘/exe 为英文，界面标签为简体中文；暂无完整
  英文 UI。
- 本程序不是硬件刷写工具，不解锁显卡；与 NVIDIA 及上游项目无隶属关系。

## 参考与许可

- V19 12 字节补丁的偏移/字节/哈希参考自
  [Sbaoor-fly/40HX_Display_unlock](https://github.com/Sbaoor-fly/40HX_Display_unlock)。
- 核心下限 900 MHz 思路参考自
  [S1CCHEN/40HX-Unlock-Tool](https://github.com/S1CCHEN/40HX-Unlock-Tool)。
- 40HX 解锁上下文参考 [nie2100/40hx-unlock-recovery](https://github.com/nie2100/40hx-unlock-recovery)。

详见 [CREDITS.md](CREDITS.md)。许可按本仓库 [LICENSE](LICENSE)：允许在自有的
NVIDIA 显卡上自用、备份、修改；未经作者书面许可禁止再分发、二次打包、改名销售、
转卖或作为商品/服务/付费教程的一部分对外提供。
