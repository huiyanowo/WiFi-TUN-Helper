## Wi-Fi TUN 助手 3.0 · Windows x64

**制作署名**（由项目发布者提供）  
「本软件全部由 GPT-6.3 制作。」具体模型版本未经独立核验。

请下载 [WiFi-TUN-Helper-v3.0.0-win-x64.zip](https://github.com/huiyanowo/WiFi-TUN-Helper/raw/refs/heads/main/dist/WiFi-TUN-Helper-v3.0.0-win-x64.zip)，解压后启动其中的 EXE。GitHub 自动生成的 Source code 压缩包用于自行编译。程序未数字签名，需管理员权限。

- 勾选 **TUN 双向联动** 后，打开 TUN 会关闭物理 Wi-Fi 的 IPv4 转发。关闭 TUN 并保持 Clash Verge 运行，助手确认状态后会开启转发。
- 可选登录自启、托盘暂停、手动开关、自动跟随 Wi-Fi 或指定网卡。首次运行默认不启用联动和自启。
- 适配 Clash Verge 2.6.0 的标准配置路径与 Mihomo 网卡。发布前已进行模拟测试与本机只读预演，未实测实际切换网络设置及重启登录。

使用 PowerShell 的 `Get-FileHash` 可核对压缩包与[SHA256SUMS.txt](https://github.com/huiyanowo/WiFi-TUN-Helper/blob/main/dist/SHA256SUMS.txt) 中的校验值。

## 免责声明

本项目是独立的第三方工具，与 Clash Verge Rev、Mihomo 和 Microsoft 无官方关联。请仅在有权管理的设备和网络上使用，并遵守所在网络的使用规定。

本软件需要管理员权限，会更改目标物理 Wi-Fi 接口的 IPv4 转发状态。开启转发可能改变网络流量的转发路径，关闭转发可能影响移动热点、网络共享或其他依赖转发的应用。首次使用前请记下原有状态。暂停或退出不会自动还原先前设置。如出现异常，请先暂停联动，再手动恢复原有状态。

软件按现状提供，不保证网络连通性、兼容性、认证会话持续有效或适用于特定用途。在适用法律允许的范围内，作者和版权持有人不对使用本软件造成的损失承担责任。完整条款见 [MIT 许可证](https://github.com/huiyanowo/WiFi-TUN-Helper/blob/main/LICENSE)。
