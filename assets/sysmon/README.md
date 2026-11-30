# 壁垒的 Sysmon 推荐配置

`bulwark-sysmon.xml` 是壁垒“行为日志”功能（`activity.sysmon`，[ADR-0012](../../docs/架构/ADR-0012-行为日志与活动数据模型.md)）推荐的 Sysmon 配置。任务卡 T1.10，由 Opus 编写。

## 壁垒不会替你安装或配置 Sysmon

- 安装包**不包含** Sysmon（Sysinternals 的许可条款不允许再分发），壁垒也**不会**自动下载、安装 Sysmon 或执行 `sysmon -c`（AGENTS.md §5.3、ADR-0012 §1）。
- 需要行为日志时，请自己从微软官方网站下载 Sysmon，然后**在管理员终端中**执行：

  ```
  Sysmon64.exe -accepteula -i "C:\Program Files\Bulwark\sysmon\bulwark-sysmon.xml"    首次安装
  Sysmon64.exe -c "C:\Program Files\Bulwark\sysmon\bulwark-sysmon.xml"                已安装 Sysmon，只更换配置
  ```

  壁垒的“行为日志”页面会显示可以直接复制的命令（路径以实际安装位置为准）。
- 需要 Sysmon 15.0 或更高版本（配置的 `schemaversion` 为 4.90）。

## 记录什么

| Sysmon 事件 | 是否记录 | 说明 |
|---|---|---|
| 1 进程创建 | ✅ | 排除三个 Windows 自带、启动极其频繁的辅助进程：`conhost.exe`（每个控制台程序都会带一个）、`SearchProtocolHost.exe`、`SearchFilterHost.exe`（Windows 搜索索引）。排除规则使用 `C:\Windows\System32\` 下的完整路径，普通用户无法在该目录写入，不能借此隐藏自己的程序 |
| 3 网络连接 | ✅ | 排除目标为本机回环地址（`127.0.0.1`、`::1`）的连接 |
| 16 配置变更 | （Sysmon 总会记录） | 壁垒用其中的 `ConfigurationFileHash` 判断当前是否为推荐配置 |
| 其他全部事件 | ❌ | 在配置中逐个写成空的 `include` 规则，确保不会因为 Sysmon 的默认行为而启用。M1 只读取事件 1 和 3（ADR-0012 §2），记录其他事件只会占用日志空间和 CPU |

其他设置：

- `HashAlgorithms = sha256`：只计算壁垒保存的 SHA-256（`process_activity.hashes`），不计算 MD5、SHA1、IMPHASH，减少开销。
- `DnsLookup = False`：不对网络连接的目标地址做反向 DNS 查询，避免额外的网络请求和延迟；因此行为日志中的“目标主机名”为空，只显示 IP 地址。
- **没有启用任何拦截功能**：`FileBlockExecutable`、`FileBlockShredding` 都是空规则。这份配置只记录，不会阻止任何程序运行或删除文件。

## 不要直接修改这个文件

壁垒通过比较本文件的 SHA-256 与 Sysmon 事件 16 中的 `ConfigurationFileHash`，判断你当前使用的是否为推荐配置。只要改动一个字节（包括换行符），状态就会显示为“其他配置”。为此仓库在 `.gitattributes` 中把它标为 `-text`，签出时不做换行转换。

如果需要自己的规则，请复制一份另存为其他文件再修改；壁垒仍会读取事件 1 和 3，只是状态显示为“其他配置”。

## 日志容量

Sysmon 事件日志的默认容量较小（通常为 64 MB）。日志写满后旧记录会被覆盖，如果在壁垒读取之前就被覆盖，行为日志中会出现缺口（壁垒会记录一条“行为日志有缺口”的警告，ADR-0012 §2）。经常出现这条警告时，可以在管理员终端中加大日志容量，例如 256 MB：

```
wevtutil sl Microsoft-Windows-Sysmon/Operational /ms:268435456
```

## 隐私

进程的命令行可能包含密码等敏感信息。壁垒只把命令行保存在本机数据库中，不写入诊断日志；普通用户在界面上只能看到自己运行的程序的命令行，其他用户的命令行会被隐藏（ADR-0012 §4）。

## 验证状态

- [x] XML 格式正确；仓库中的测试（`Bulwark.Architecture.Tests` 的 `SysmonConfigTests`）检查：只有事件 1、3 有记录规则，其他事件全部为空规则，没有启用拦截功能，排除规则只使用 `C:\Windows\System32\` 下的完整路径。
- [ ] 在私人电脑或测试虚拟机中执行 `Sysmon64.exe -c bulwark-sysmon.xml`，确认 Sysmon 接受该配置（schema 校验），并且日志中只出现事件 1、3、16 以及 Sysmon 自身的状态事件（4）。**公司电脑不得安装 Sysmon**（AGENTS.md §2.3）。
