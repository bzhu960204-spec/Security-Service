# AGENTS.md —— 给 AI 编码助手的项目规范

> 本文件由 Opus 编写，**所有 AI 会话在动手前必须读完**。与任务卡冲突时，以本文件和 `docs/架构/` 中的 ADR 为准；如果你认为规范本身有问题，**停下来说明**，不要自行变通。

## 0. 项目一句话

**壁垒（Bulwark）**：个人 Windows 10/11 电脑上的安全管控软件，用来替代 360。查杀交给 Microsoft Defender，壁垒负责**管控**（自启动、安装、联网、程序运行）、**合规检查**和**统一控制面板**。产品原则：**无广告、不推广、不收集数据、低误报、一切改动可撤销**。

必读：

| 文档 | 内容 |
|---|---|
| [docs/架构/README.md](docs/架构/README.md) | ADR 索引与总体架构图 |
| [docs/项目搭建/实施计划.md](docs/项目搭建/实施计划.md) | 模型分工、里程碑、任务卡模板 |
| [docs/项目搭建/方案文档.md](docs/项目搭建/方案文档.md) | 产品方案与功能清单（F1–F30） |
| 当前任务卡 `docs/任务卡/M*/T*.md` | 你这次要做的事 |

---

## 1. 先判断你在哪台电脑上（每次会话开始时执行）

```powershell
$env:BULWARK_HOST_PROFILE
([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
```

| `BULWARK_HOST_PROFILE` | 当前进程已提权 | 判定 | 适用规则 |
|---|---|---|---|
| `company` | 任意 | **公司电脑** | §2 公司电脑规则 |
| 未设置 | 否 | **按公司电脑处理**（无法确定时一律从严） | §2 公司电脑规则 |
| `vm` | 任意 | 测试虚拟机 | 可以运行拦截类测试（§8.3） |
| `personal` | 任意 | 私人开发电脑 | 可以安装服务做只读验证；**拦截类测试仍然只在虚拟机中做** |

---

## 2. 公司电脑规则（强制）

这台电脑是公司资产，受公司安全软件监控，当前用户没有管理员权限。壁垒的很多功能（监控进程、改启动项、结束进程、改防火墙）在公司安全软件看来与恶意软件行为相同。

### 2.1 壁垒在公司电脑上只能处于“只记录”或“完全禁用”状态

- 安全上限（ADR-0004）最高只能是 **`ObserveOnly`（只记录）**。代码层面已有两重保证：没有管理员权限就无法创建受信任的 `safety.json`；`BULWARK_HOST_PROFILE=company` 会强制上限为 `ObserveOnly`。
- **完全禁用**：设置用户环境变量 `BULWARK_SAFETY_CEILING=Off`，壁垒所有功能都不运行（包括监控）。在开发与壁垒功能无关的部分（界面、存储、IPC）时，**推荐使用这个设置**：
  ```powershell
  [Environment]::SetEnvironmentVariable('BULWARK_SAFETY_CEILING', 'Off', 'User')   # 新终端生效
  ```
- **不得**以任何方式（改代码默认值、加调试开关、写测试替身注入到真实运行的服务中）让壁垒在公司电脑上真正改动系统。

### 2.2 公司电脑上允许做的事

- 写代码、构建、运行单元测试（`Category` 不是 `RequiresAdmin`、`Mutating`、`VmOnly` 的测试）
- 在浏览器中开发界面（`npm.cmd run dev`，使用模拟数据）
- 以 Development 环境在控制台运行服务，只做**只读**查询；运行 Desktop 连接它
- 写文档、任务卡

### 2.3 公司电脑上禁止做的事

继承 [开发环境搭建.md §0](docs/项目搭建/开发环境搭建.md) 的全部禁止事项，另外：

- 禁止 `bulwark-cli install` / `uninstall` / `panic`，禁止安装任何 Windows 服务
- 禁止运行任何需要管理员权限的命令，禁止触发或尝试绕过 UAC
- 禁止安装 Sysmon、修改防火墙 / WDAC / Defender 设置 / ASR 规则、添加 Defender 排除项
- 禁止运行 `Mutating`、`VmOnly`、`RequiresAdmin` 类测试
- 禁止运行 `.ps1` 脚本，禁止修改 PowerShell 执行策略。仓库中的辅助脚本一律写成 `.cmd`；npm 用 `npm.cmd` / `npx.cmd`
- 禁止为了“让测试通过”而修改系统位置（`HKLM`、`C:\Windows`、`C:\Program Files`、`%ProgramData%`）
- 遇到需要管理员权限、安全软件告警、网络被拦截时：**立即停止并报告**，不要尝试任何变通方法

---

## 3. 目录约定

详见 [ADR-0001](docs/架构/ADR-0001-解决方案结构与依赖规则.md)。

```
src/Bulwark.Contracts/         IPC 接口与 DTO（只有 POCO 和接口）
src/Bulwark.Core/              领域逻辑，不调用 Windows API
src/Bulwark.Ipc/               管道名、客户端、服务端身份校验
src/Bulwark.Platform.Windows/  所有 Windows API 调用
src/Bulwark.Storage/           SQLite 与迁移
src/Bulwark.Service/           Windows 服务（SYSTEM）
src/Bulwark.Desktop/           WPF + WebView2 外壳（普通用户）
src/Bulwark.Cli/               bulwark-cli
tools/Bulwark.ContractsGen/    TS 类型生成器
tests/<项目>.Tests/            测试，与 src 一一对应；另有 Bulwark.Architecture.Tests、Bulwark.Testing
ui/                            React + TypeScript + Vite
eng/                           .cmd 辅助脚本
docs/架构/                     ADR（Opus 编写）
docs/任务卡/M*/                任务卡（Opus 编写）
```

- 项目引用只允许 ADR-0001 表格中列出的方向，由架构测试强制。**Desktop 不得引用 Core / Platform.Windows / Storage。**
- 项目内部按**功能**分文件夹（`Defender/`、`Autostart/`、`Safety/`），不要建 `Helpers/`、`Utils/`、`Models/`、`Services/` 之类的大杂烩目录。
- 一个文件一个公共类型，文件名 = 类型名。
- 新增 NuGet 包：版本写在 `Directory.Packages.props`；只用微软官方或广泛使用的知名包；**在任务卡没有列出的情况下新增包，要在完成报告中说明理由**。

---

## 4. C# 编码规范

### 4.1 基本

- .NET 10、C# 最新版本；可空引用类型开启；**警告视为错误**。不要用 `#pragma warning disable` 或 `!` 运算符压制警告，除非附带一行注释说明为什么安全。
- 文件范围命名空间（`namespace Bulwark.Core.Safety;`），命名空间与文件夹路径一致。
- 类默认 `sealed`；只在需要被继承时去掉。不需要对外公开的类型用 `internal`（测试通过 `InternalsVisibleTo` 访问）。
- DTO 和值对象用 `record`；Contracts 中的 DTO 用 `sealed record` + `required init` 属性。
- 标识符一律英文；代码注释可以用中文，只在需要说明“为什么”时写；面向用户的文字（界面、安全事件摘要、Cli 输出）用中文；诊断日志用英文（ADR-0007）。
- 格式以 `.editorconfig` 为准，提交前执行 `dotnet format`。

### 4.2 异步、时间、依赖注入

- 所有 I/O 方法都是异步的，名称以 `Async` 结尾，最后一个参数是 `CancellationToken cancellationToken`。
- 禁止 `.Result`、`.Wait()`、`GetAwaiter().GetResult()`（`Main` 之外）；禁止 `async void`（WPF 事件处理器除外，且其中必须捕获异常）。
- 时间一律通过注入的 `TimeProvider` 获取，禁止直接使用 `DateTime.Now`、`DateTime.UtcNow`、`DateTimeOffset.UtcNow`；测量耗时用 `TimeProvider.GetTimestamp()` / `GetElapsedTime()`。存储与传输一律用 UTC。
- 通过构造函数注入依赖；禁止服务定位器（在业务代码中注入 `IServiceProvider` 再取服务）；禁止可变的静态状态。
- 路径一律来自 `IAppPaths`（ADR-0005），禁止自己拼 `%ProgramData%` 等路径。

### 4.3 错误处理与日志

- 按 [ADR-0006](docs/架构/ADR-0006-错误处理.md)：鉴权失败就拒绝，管控失败就放行，不确定时不改系统。
- 禁止空 `catch`；`catch (Exception)` 只出现在 ADR-0006 列出的边界位置，并且必须记录日志。
- 只用 `ILogger<T>`；消息模板 + 命名占位符，禁止字符串插值；不记录敏感信息（ADR-0007 §5）。

### 4.4 Windows API：必须使用 CsWin32

- **所有** Win32 API 一律通过 [CsWin32](https://github.com/microsoft/CsWin32) 生成：在项目的 `NativeMethods.txt` 中添加函数名或常量名，然后使用 `Windows.Win32.PInvoke.Xxx`。
- **禁止**手写 `[DllImport]`、`[LibraryImport]`、`extern` 声明，禁止从网上复制 P/Invoke 签名。架构测试会扫描源码，出现即失败。
- 只有 `Bulwark.Platform.Windows` 和 `Bulwark.Ipc` 可以使用 CsWin32。其他项目需要系统能力时，在 Platform.Windows 中封装一个接口。
- **能用托管 API 就用托管 API**：`Microsoft.Win32.Registry`、`System.ServiceProcess.ServiceController`、`System.Management`（WMI）、`System.Diagnostics.Eventing.Reader`、`System.Security.AccessControl`、`System.IO.Pipes` 等。CsWin32 用于托管 API 覆盖不到的部分。
- 如果 CsWin32 生成不了你需要的 API（元数据中没有），停下来报告，由 Opus 决定。
- 错误处理：`BOOL` 返回失败时立即 `throw new Win32Exception(Marshal.GetLastPInvokeError(), ...)`；`HRESULT` 用 `.ThrowOnFailure()`；句柄用 `SafeHandle` + `using`。

### 4.5 启动外部进程

- 使用**绝对路径**（例如 `Path.Combine(Environment.SystemDirectory, "sc.exe")`），禁止依赖 PATH 搜索。
- 用 `ProcessStartInfo.ArgumentList` 逐个传参，**禁止**拼接命令行字符串，**禁止** `cmd.exe /c`。
- 优先用 API 而不是调用命令行工具；确实需要调用 PowerShell 时，参数不得来自外部输入，并在任务卡中写明。

---

## 5. 安全规则（必须遵守，评审重点）

### 5.1 所有拦截 / 改动功能必须受策略模式控制

详见 [ADR-0004](docs/架构/ADR-0004-策略模式安全上限与改动闸门.md)。

1. **任何**改动系统状态的操作（注册表、系统文件、服务、计划任务、防火墙、进程、Defender 设置……，壁垒自己的数据目录除外）都必须写成 `ISystemMutation`，并且**只能**通过 `IMutationGate.ExecuteAsync` 执行。禁止在其他地方调用 `.ApplyAsync(`，架构测试会检查。
2. 每个功能有一个 `FeatureId`，启动前读取 `IFeatureModeProvider.GetEffectiveMode`：`Disabled` 时**不启动任何监听**。
3. **代码中的默认模式一律是 `Audit`**。禁止把 `Enforce` 写成默认值、写进示例配置的默认项或测试替身的生产注册中。
4. 禁止新增任何能**提高**安全上限的途径（环境变量、命令行参数、注册表、调试开关……）。提高上限只有一种方式：管理员写入的受信任 `safety.json`。
5. 可撤销的操作必须在 `CaptureUndoAsync` 中提供撤销信息，`Remediate` 类必须可撤销。本质上不可撤销的操作（例如结束进程、启动扫描）返回 null，并且必须在任务卡中注明、经 Opus 同意。
6. `MutationKind.Operate` 只用于用户主动发起、良性、Windows 本身允许普通用户执行的操作。新增 Operate 类操作必须由 Opus 确认。

### 5.2 权限与通信

详见 [ADR-0002](docs/架构/ADR-0002-进程间通信.md)、[ADR-0003](docs/架构/ADR-0003-权限模型与调用方鉴权.md)、[ADR-0008](docs/架构/ADR-0008-界面架构与前后端通信.md)。

- 写操作只能放在 `IAdminApi`；`IUserApi` 只能有只读查询和受限请求（例如“申请放行”）。不确定一个方法该放哪里时，放 `IAdminApi` 并在报告中说明。
- 不得修改管道 ACL、调用方识别、`AdminCaller`、服务端身份校验的逻辑，除非任务卡明确要求；修改后必须由 Opus 评审。
- 禁止新增任何本机 HTTP / TCP 监听端口。
- 桥接器只能通过白名单方法暴露能力；禁止通用的“转发任意方法”；禁止开启 WebView2 Host Objects。
- 管理员操作只能经 UAC 启动 `bulwark-cli`；Cli 不自行提权；参数由代码构造，不拼接界面传来的原始字符串。

### 5.3 其他

- 禁止任何遥测、统计上报、广告、推广、自动下载并执行代码。联网功能（病毒库更新由 Defender 自己完成；M2 起的 winget、黑名单更新等）必须在任务卡中列出目标域名。
- 禁止把密钥、令牌、个人信息写进代码、测试数据或日志。
- SQL 一律参数化（ADR-0005）。
- 来自外部的路径先 `Path.GetFullPath` 规范化；警惕重解析点（符号链接、目录联接）。
- 涉及以上任何一条的改动，在完成报告中单独列出，标记“需 Opus 评审”。

---

## 6. 测试规范

### 6.1 必须附带测试

- **每张任务卡交付的代码都必须附带测试**，没有测试的任务卡不算完成。
- 新的 `ISystemMutation` / 功能必须至少有三类测试：有效模式为 `Disabled`（不监听、不改动）、`Audit`（只记录 `Simulated` 事件，不调用 `ApplyAsync`）、`Enforce`（先备份再改动，可撤销）。
- 修 bug 先写能复现 bug 的测试。

### 6.2 工具与写法

- C#：xUnit v3 + NSubstitute。前端：Vitest + Testing Library。
- 测试命名：`方法或场景_条件_期望结果`，例如 `Resolve_UntrustedFileSaysFull_ReturnsObserveOnly`。
- Core 和 Storage 的测试不得依赖真实系统状态：Windows 能力通过接口模拟；时间用 `FakeTimeProvider`（`Microsoft.Extensions.Time.Testing`）；文件用每个测试独立的临时目录，测试结束删除。
- 测试之间不得共享可变状态，必须能并行运行；管道名使用随机后缀（ADR-0002）。

### 6.3 测试分类（xUnit Trait `Category`）

| Category | 含义 | 公司电脑 | CI | 私人电脑 | 虚拟机 |
|---|---|---|---|---|---|
| （无） | 普通单元测试 | ✅ | ✅ | ✅ | ✅ |
| `Integration` | 读取真实 Windows 状态（只读） | ✅ | ✅ | ✅ | ✅ |
| `RequiresAdmin` | 需要已提权才能运行（只读或只改测试自己创建的临时对象） | ❌ | ✅ | ✅ | ✅ |
| `Mutating` | 会改动真实系统状态 | ❌ | ❌ | ❌ | ✅ |
| `VmOnly` | 只能在可还原的虚拟机中运行 | ❌ | ❌ | ❌ | ✅ |

- 常量定义在 `tests/Bulwark.Testing/TestCategories.cs`。
- 需要提权的测试在未提权时用 `Assert.Skip(...)` 跳过，而不是失败。
- 测试运行器是 **Microsoft Testing Platform（MTP）**，由 `global.json` 的 `test.runner` 启用（xUnit v3 4.x 只支持 MTP v2，.NET 10 SDK 的 VSTest 模式无法运行）。因此**不能**使用 VSTest 的 `--filter "Category!=..."` 表达式；指定解决方案 / 项目统一用 `--solution` / `--project`。一律使用下面的写法：

  | 场景 | 命令 |
  |---|---|
  | 公司电脑（`eng\verify.cmd` 同此） | `dotnet test --solution Bulwark.slnx --filter-not-trait "Category=RequiresAdmin" --filter-not-trait "Category=Mutating" --filter-not-trait "Category=VmOnly"` |
  | CI（运行器已提权） | `dotnet test --solution Bulwark.slnx -c Release --no-build --filter-not-trait "Category=Mutating" --filter-not-trait "Category=VmOnly" --report-xunit-trx --results-directory TestResults` |
  | 单个项目 | `dotnet test --project tests/Bulwark.Core.Tests`（可再加上面的过滤参数） |
  | 按命名空间 / 类 / 方法筛选 | `--filter-namespace`、`--filter-class`、`--filter-method`（xUnit 的 MTP 参数，取值为完整名称） |

- 退出码 **8** 表示“过滤后一个测试也没有运行”，视为失败，**不要**用 `--ignore-exit-code 8` 掩盖。因此每个测试项目都必须至少有一个在公司电脑过滤条件下会运行的测试；做不到时停下来报告。
- xUnit v3 会带入 MTP 的使用数据上报扩展。运行测试的环境必须设置 `DOTNET_CLI_TELEMETRY_OPTOUT=1`（或 `TESTINGPLATFORM_TELEMETRY_OPTOUT=1`）：开发电脑按 [开发环境搭建.md](docs/项目搭建/开发环境搭建.md) 设置用户环境变量，`eng\verify.cmd` 和 CI 在脚本中设置。

---

## 7. 前端规范

- TypeScript `strict`；禁止 `any`（确实需要时用 `unknown` 再收窄）；禁止 `// @ts-ignore`。
- `ui/src/api/contracts.gen.ts` 是生成文件，禁止手改；修改 Contracts 后重新生成。
- 页面只通过 `hooks/` / `ApiClient` 取数据；禁止直接访问 `window.chrome.webview`；禁止任何外部网络请求和外部资源。
- 每个新的 `ApiClient` 方法都要有模拟实现。
- 界面文字用中文；组件用 Ant Design，不再引入第二个组件库。
- 提交前：`npm.cmd run lint`、`npm.cmd run format:check`、`npm.cmd run typecheck`、`npm.cmd test`、`npm.cmd run build` 全部通过。

---

## 8. 工作流程

### 8.1 领取任务卡

1. 读本文件 → 读任务卡 → 读任务卡引用的 ADR 和文件。**不要**大范围浏览与任务无关的代码。
2. 只做任务卡“要做什么”中的事；“不要做什么”中的事一律不做。发现任务卡之外的问题，记在完成报告里，不要顺手改。
3. 任务卡中的接口签名是约定：**不要修改**。确实需要修改时，停下来说明原因。

### 8.2 遇到以下情况立即停止并报告

- 需要管理员权限 / UAC，而你在公司电脑上
- 任务卡与 ADR 冲突，或者任务卡要求的东西做不到
- 需要修改 ADR 规定的安全机制（§5）
- 同一个问题尝试两种不同方法仍未解决（实施计划规定：Sonnet 连续两次失败就升级给 Opus）
- 安全软件告警、网络被拦截、包无法下载

### 8.3 拦截类功能的测试

- 只在测试虚拟机中进行，测试前恢复到干净快照。
- 虚拟机中以管理员身份写入受信任的 `%ProgramData%\Bulwark\config\safety.json`（`{"safetyCeiling":"Full"}`）后重启服务，才能测试 `Enforce`。
- 每次测试后验证 `bulwark-cli panic` 能撤销全部改动。

### 8.4 完成的定义

- [ ] 任务卡中的验收标准全部满足（逐条列出结果）
- [ ] `dotnet build -c Release` 无警告无错误
- [ ] `dotnet test --solution Bulwark.slnx`（按所在电脑的分类过滤，写法见 §6.3）全部通过；或直接运行 `eng\verify.cmd`
- [ ] `dotnet format --verify-no-changes` 通过
- [ ] 涉及前端时，§7 的检查全部通过
- [ ] 没有修改任务卡范围之外的文件（生成文件、锁文件除外）

### 8.5 完成报告格式

```markdown
## 完成报告：T?.? 标题
- 运行环境：公司电脑 / 私人电脑 / 虚拟机
- 验收标准：逐条 ✅ / ❌ + 说明
- 执行的验证命令及结果摘要
- 新增的 NuGet / npm 包及理由
- 偏离任务卡的地方及理由
- 需要 Opus 评审的改动（涉及 §5 的必须列出）
- 发现但未处理的问题
```

### 8.6 Git

- 一张任务卡一个分支：`task/T0.4-scaffold`。
- 提交信息：`T0.4: 简短中文描述`。
- 不提交：`bin/`、`obj/`、`node_modules/`、`ui/dist/`、`*.db`、日志、`.vs/`、个人配置。
- 提交前确认没有密钥或个人信息。

---

## 9. 禁止事项速查

| # | 禁止 |
|---|---|
| 1 | 在公司电脑上让壁垒真正改动系统；在公司电脑上运行需要管理员权限的命令或测试 |
| 2 | 绕过 `IMutationGate` 改动系统；把 `Enforce` 作为默认值；新增提高安全上限的途径 |
| 3 | 手写 P/Invoke（`DllImport` / `LibraryImport` / `extern`） |
| 4 | Desktop 引用 Core / Platform.Windows / Storage；违反 ADR-0001 的项目引用 |
| 5 | 新增本机 HTTP / TCP 端口；WebView2 Host Objects；桥接器通用转发 |
| 6 | 把写操作放进 `IUserApi`；在服务端绕过调用方身份检查 |
| 7 | 拼接 SQL；拼接命令行；`cmd.exe /c`；依赖 PATH 查找系统工具 |
| 8 | 空 `catch`；日志字符串插值；在日志中记录敏感信息 |
| 9 | `DateTime.Now` / `UtcNow`；`.Result` / `.Wait()`；`async void`（WPF 事件除外） |
| 10 | 遥测、广告、推广、自动下载执行代码；前端访问外部网络 |
| 11 | 交付没有测试的代码；为了让测试通过而删除或弱化测试 |
| 12 | 运行 `.ps1` 脚本、修改执行策略、使用 `certutil` / `bitsadmin` 下载 |
| 13 | 修改已提交的数据库迁移脚本；手改 `contracts.gen.ts` |
| 14 | 超出任务卡范围修改代码；擅自修改任务卡中的接口签名 |
