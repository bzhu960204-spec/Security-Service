@echo off
rem 本地一键检查：restore -> build -> format -> test。任何一步失败立即以非零退出码退出。
rem 测试使用公司电脑过滤条件（AGENTS.md §6.3）。T0.5 会在此补充前端检查。
setlocal
set DOTNET_CLI_TELEMETRY_OPTOUT=1
set TESTINGPLATFORM_TELEMETRY_OPTOUT=1
set DOTNET_NOLOGO=1
cd /d "%~dp0.."

echo === restore ===
dotnet restore Bulwark.slnx
if errorlevel 1 exit /b 1

echo === build ===
dotnet build Bulwark.slnx -c Release --no-restore
if errorlevel 1 exit /b 1

echo === format ===
dotnet format Bulwark.slnx --verify-no-changes --no-restore
if errorlevel 1 exit /b 1

echo === test ===
dotnet test --solution Bulwark.slnx -c Release --no-build --filter-not-trait "Category=RequiresAdmin" --filter-not-trait "Category=Mutating" --filter-not-trait "Category=VmOnly"
if errorlevel 1 exit /b 1

echo === contracts ===
dotnet run --project tools/Bulwark.ContractsGen -c Release --no-build -- --check --out ui/src/api/contracts.gen.ts
if errorlevel 1 exit /b 1

echo === verify OK ===
exit /b 0
