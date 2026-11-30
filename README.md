# 壁垒（Bulwark）

个人 Windows 10/11 电脑上的安全管控软件，用来替代 360：查杀交给 Microsoft Defender，壁垒负责**管控**（自启动、安装、联网、程序运行）、**合规检查**和**统一控制面板**。无广告、不推广、不收集数据、低误报、一切改动可撤销。

## 构建与测试

需要 .NET 10 SDK（见 [开发环境搭建](docs/项目搭建/开发环境搭建.md)）。

```cmd
dotnet build Bulwark.slnx -c Release
dotnet test --solution Bulwark.slnx --filter-not-trait "Category=RequiresAdmin" --filter-not-trait "Category=Mutating" --filter-not-trait "Category=VmOnly"
dotnet format Bulwark.slnx --verify-no-changes
```

一键执行全部检查：`eng\verify.cmd`。

## 发布与安装（只在测试虚拟机中执行）

```cmd
cd ui && npm.cmd run build && cd ..
eng\publish.cmd
rem 管理员终端：
bulwark-cli install --from artifacts\publish
bulwark-cli status
rem 从安装目录以外运行：
bulwark-cli uninstall --purge-data
```

目标电脑需要安装 .NET 10 桌面运行时。公司电脑上禁止执行 `install` / `uninstall`（见 [AGENTS.md](AGENTS.md) §2.3）。

## 文档

- [AGENTS.md](AGENTS.md)：编码规范与工作流程（所有开发会话必读）
- [docs/](docs/)：方案文档、实施计划、架构决策记录（ADR）、任务卡
