# hrbust-Mentorust

哈尔滨理工大学有线校园网的非官方 Windows 客户端，基于 [fuqiuluo/mentorust](https://github.com/fuqiuluo/mentorust/tree/8496db040918ce10a87f90e1a7fd64461dfd4a17)。请仅用本人账号，并遵守校园网络使用规定。

## 使用前

- Windows x64，需要 .NET Framework 4.8 和 [Npcap](https://npcap.com/) 的 WinPcap 兼容模式。普通用户需有使用 Npcap 的权限。发行包不含驱动。
- 当前版本针对 **Realtek PCIe GbE Family Controller** 和锐捷模式 1。其他网卡型号未适配。若有多个同型号网卡，请勿使用此版本。
- 退出其他有线认证客户端，并避免同时启用多个校园网自启任务。

## v1.1.0 · Windows 有线认证冲突检测

图形界面和开机任务使用同一个后台启动器。每次启动连接时，启动器会在找到已保存的凭据后检查目标网卡。若 Windows 也在这张网卡上运行 802.1X，两个客户端可能同时响应，导致校园网间歇性断开。

- 默认开启自动修复。只在唯一匹配的 Realtek 有线网卡启用了自动连接、用户配置启用了 802.1X 且未强制执行时，才请求管理员确认。确认后用系统 netsh 关闭该网卡的有线自动认证并复查。设置会持续生效，影响使用这张网卡的其他 Windows 用户。
- 不停止系统服务、不删除认证配置、不修改 Wi-Fi 或其他网卡。组策略、强制认证、多个匹配网卡或无法识别的输出会跳过。支持常见中英文 netsh 输出。拒绝授权后仍会尝试连接，结果写入 startup.log。
- 在“校园网登录”中点击“检查认证冲突”可只读查看状态。若要使用单位的 Windows 认证，先禁用 Mentorust 自启并退出客户端，再点击“恢复 Windows 自动认证”。该按钮会启用系统认证并关闭自动修复；如果原本就关闭了系统认证，请勿使用该按钮。仅取消勾选不会恢复系统设置。
- 直接运行 Rust 命令行客户端不执行系统修复。PowerShell 中运行 `./MentorustSilent.exe wired-check | Out-String` 可以只读检查。
- 同步动态心跳、认证服务器来源检查和重认证失败分类。已连续联网至少 60 秒后，若重认证单独提示密码错误，等待 90 秒再登录一次，仍失败则停止。
- 心跳兼容处理参考 [MentoHUST Modern](https://github.com/jung233/mentohust-uni-modern/tree/ace530c7f30cc289a55ddd45d3e3ba5cecc50ea3) 的协议行为。

## v1.0.1 更新

- 认证时读取有线网卡当前的 IPv4 地址、掩码、网关、DNS 和 DHCP 状态，不修改系统网络设置。
- 独立处理网卡收发，增加报文长度检查。图形界面和开机任务共用后台重连逻辑。
- 从旧版升级时，先取消旧版自启，注销并重新登录，再解压新版、启用自启。保存在 Windows 凭据管理器里的账号仍可使用。

## 安装和连接

1. 从 [Releases](https://github.com/rigeyueqian/hrbust-Mentorust/releases) 下载 Windows x64 压缩包，完整解压到固定目录。请保留所有 EXE 文件。
2. 双击 **校园网登录.exe**，输入校园网账号和密码。「仅保存」不会联网。「保存并连接」会在后台连接，关闭图形窗口不影响联网。
3. 双击 **Enable-Startup.cmd** 启用当前用户登录后静默连接。成功显示 OK。移动目录前先运行 **Disable-Startup.cmd**，移动完成后重新启用。
4. 下次登录 Windows 后等待 20 秒，程序会等待有线链路接通，然后使用已保存的凭据认证。无需打开图形窗口。也可直接运行 MentorustSilent.exe。

正常关机、重启或注销时，认证成功后启动的 MentorustSession.exe 会监听 Windows 的会话结束通知，向有线网卡提交一次 EAPOL-Logoff。取消关机、锁屏、休眠不会主动下线。断电、强制结束、驱动提前停止或服务器未接收时无法保证下线。关闭图形登录窗口不会断网。

## 维护

- 凭据保存在当前用户的 Windows 凭据管理器，目标名为 Mentorust/HRBUST/Wired。同一用户下运行的程序可能访问该凭据。在图形窗口里可更新或清除。密码不作为命令行参数传递。
- 其他已认证会话异常退出后默认 4 秒重连。连续三次连接不足一分钟时，等待时间延长至至少 180 秒。首次认证被拒或服务器明确提示账号限制时停止。查找服务器超时后逐步延长重试间隔，上限 300 秒。启动时已有锐捷或 Mentorust 进程会跳过。
- 日志位于 %LOCALAPPDATA%\Mentorust 下。startup.log 记录启动阶段，session.log 记录监听和下线提交结果。提交成功仅代表网卡接受发送请求。
- 取消自启不会中断现有连接。卸载前取消自启、清除凭据，在注销并重新登录后删除安装目录。
- 运行 `Mentorust.exe network-check` 可查看各项网络参数是否读取成功。用 `MentorustSilent.exe test` 可自检重连策略，退出码 0 表示通过。本地自检可运行 `Mentorust.exe check` 检查网卡，`Mentorust.exe self-test` 用临时凭据验证保存与删除。PowerShell 运行 `(Start-Process .\MentorustSession.exe test -Wait -PassThru).ExitCode` 可模拟会话确认和取消，返回 0 为通过。模拟不会发送报文。
- 本版在目标机器上测试了认证、页面访问、凭据、网卡识别和模拟关机消息。未以真实关机验证服务器是否收到下线请求。

## 编译

Windows x64 下使用 Rust 1.85.1 GNU 工具链、MinGW-w64 GCC 和 binutils、.NET Framework 4.x 的 64 位 csc.exe，以及上面的 Npcap 环境。确保 cargo、gcc、dlltool、as 在 PATH 中。在仓库目录用 PowerShell 运行 `./build.ps1`，产物在 dist 下。Session.cs 为下线助手，WiredAuth.cs 检查 Windows 有线认证，Silent.cs 管理后台连接，Login.cs 提供图形界面，src 为 Rust 客户端。

## 许可

遵循上游 MIT 许可，详见 LICENSE。随附 pcap 源码保留原 MIT 和 Apache-2.0 许可。
