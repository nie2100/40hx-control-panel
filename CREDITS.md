# 参考与致谢

本项目是独立控制面板，最初为 CMP 40HX（TU106，换 DEVID 后显示为 RTX 2070）编写；
功耗、核心频率、风扇、显存监控走标准 `nvidia-smi` / NVML，经过适配也可用于其他
NVIDIA 显卡。

| 项目 | 参考了什么 | 许可 |
|---|---|---|
| [Sbaoor-fly/40HX_Display_unlock](https://github.com/Sbaoor-fly/40HX_Display_unlock) | V19 12 字节显存恒频补丁布局（PS[0]/PS[3] 偏移、补丁字节、已知 V19 哈希） | 该仓库未发布 LICENSE 文件；仅作为公开资料参考，未包含其源文件 |
| [S1CCHEN/40HX-Unlock-Tool](https://github.com/S1CCHEN/40HX-Unlock-Tool) | 核心频率下限 900 MHz 的做法（`nvidia-smi -lgc`） | 该仓库未发布 LICENSE 文件；仅作为公开资料参考，未包含其源文件 |
| [DRACAKING/40HX-Gen3-P8](https://github.com/DRACAKING/40HX-Gen3-P8) | PCIe Gen3“P8 法”思路（先压 P8 再训练 Gen3、恢复 P0） | 该仓库未发布 LICENSE 文件；仅思路参考，未包含其脚本或 nvidiaInspector 二进制 |
| [falahati/NvAPIWrapper](https://github.com/falahati/NvAPIWrapper) | NVAPI 私有 PCIe 函数 ID 与 GetPCIEInfo 结构布局 | LGPL-3.0；仅参考接口 ID/结构定义，未包含其源文件 |
| NVIDIA NVAPI / NVML / `nvidia-smi` | 运行时监控、PCIe 链路接口、风扇/功耗/频率接口 | NVIDIA 驱动/SDK 条款 |
| [nie2100/40hx-unlock-recovery](https://github.com/nie2100/40hx-unlock-recovery) | 40HX 解锁上下文、V19 显示设置和原控制面板代码 | 该仓库另有许可 |

本仓库的 V19 实现是基于已公开补丁布局的独立 C# 实现；已知原版/补丁哈希用作安全
门限，未知 `vbios` 会被拒绝写入。

本仓库不内置 VBIOS 镜像、驱动二进制、固件或上游源文件。
应用图标为本项目原创绘制（矢量源 `src/40hx-app.svg`），未使用第三方素材。
