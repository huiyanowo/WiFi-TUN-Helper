# Wi-Fi TUN 助手

在 Windows 上跟随 Clash Verge 的 TUN 开关，自动调整当前物理 Wi-Fi 网卡的 IPv4 转发。适合需要在 TUN 和网络共享之间切换的用户。

[下载 Windows x64 版](https://github.com/huiyanowo/WiFi-TUN-Helper/raw/refs/heads/main/dist/WiFi-TUN-Helper-v3.0.0-win-x64.zip) · [发布说明及免责声明](RELEASE.md) · [校验值](dist/SHA256SUMS.txt) · [完整使用说明](使用说明.txt) · [MIT 许可证](LICENSE)

**制作署名**（由项目发布者提供）  
「本软件全部由 GPT-6.3 制作。」具体模型版本未经独立核验。

![双向联动与登录自启设置，使用模拟数据](preview.png)

## 快速开始

1. 下载发行版 ZIP，解压并运行 `Wi-Fi TUN 助手 3.0.exe`。程序未数字签名，需管理员权限。建议先核对校验值或自行编译。
2. 核对面板中高亮的网卡。多张物理无线网卡同时连接时，请手动选择目标。
3. 勾选 **TUN 双向联动**。启用或恢复时会立即按当前状态同步。需要后台运行时点 **收至托盘**。

| Clash Verge 状态 | 助手行为 |
| --- | --- |
| TUN 开启且 Mihomo 网卡已连接 | 关闭 Wi-Fi 的 IPv4 转发 |
| Clash Verge 正在运行，TUN 关闭且虚拟网卡已断开 | 再次确认后开启 Wi-Fi 的 IPv4 转发 |
| 开关未知、两种状态不一致或没有唯一目标 | 等待，不更改转发 |

双向联动每 2 秒检查一次。右键托盘图标可暂停、恢复或手动切换。手动操作会暂停双向联动。仅需自动关闭转发时，可使用单向模式。助手不提供校园网自动登录功能。

## 权限与本地设置

- 面向 Windows x64，按 Clash Verge 2.6.0 和名为 `Mihomo` 的 `Meta Tunnel` 网卡适配。便携版、不同配置路径或自定义网卡名可能导致识别失败。
- 读取当前用户配置目录下 `io.github.clash-verge-rev.clash-verge-rev/verge.yaml` 的 `enable_tun_mode`，不修改 Clash 配置。使用 Windows PowerShell 的 `Set-NetIPInterface` 修改 ActiveStore，不禁用 IPv4 协议。
- 偏好保存在注册表 `HKLM\SOFTWARE\WiFiTunHelper\<用户 SID>`。开启 **开机自启** 后，助手会将一份程序副本放入 Program Files，并为当前用户注册登录时以最高可用权限运行的计划任务，参数为 `--tray`。取消勾选可删除任务。移除程序前请先关闭自启。

## 从源码构建

在带有 .NET Framework 4.x 编译器的 Windows x64 系统上运行 `Build.cmd`。脚本先用 `IconGen.cs` 生成图标，再编译 `CampusTunHelper.exe`。无需安装第三方包。

在仓库根目录打开 PowerShell，运行以下命令进行模拟测试。

```powershell
$csc = "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /codepage:65001 /platform:x64 /r:System.Management.dll /r:Microsoft.CSharp.dll /out:ReadTest.exe Network.cs Startup.cs ReadTest.cs
.\ReadTest.exe
& $csc /codepage:65001 /platform:x64 /r:System.Management.dll /out:SwitchTest.exe Network.cs SwitchTest.cs
.\SwitchTest.exe
```

`ReadTest.exe preview` 会读取本机网卡并用 `-WhatIf` 预演。输出可能包含网络名称，分享前请脱敏。

## 免责声明

本项目是独立的第三方工具，与 Clash Verge Rev、Mihomo 和 Microsoft 无官方关联。请仅在有权管理的设备和网络上使用，并遵守所在网络的使用规定。

本软件需要管理员权限，会更改目标物理 Wi-Fi 接口的 IPv4 转发状态。开启转发可能改变网络流量的转发路径，关闭转发可能影响移动热点、网络共享或其他依赖转发的应用。首次使用前请记下原有状态。暂停或退出不会自动还原先前设置。如出现异常，请先暂停联动，再手动恢复原有状态。

软件按现状提供，不保证网络连通性、兼容性、认证会话持续有效或适用于特定用途。在适用法律允许的范围内，作者和版权持有人不对使用本软件造成的损失承担责任。完整条款见 [MIT 许可证](https://github.com/huiyanowo/WiFi-TUN-Helper/blob/main/LICENSE)。

