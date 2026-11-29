@echo off
rem 本地一键检查：restore -> build -> format -> test -> 前端检查。任何一步失败立即以非零退出码退出。
rem 测试使用公司电脑过滤条件（AGENTS.md §6.3）。参数 --skip-ui：只检查 .NET 部分。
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

if /i "%~1"=="--skip-ui" goto done

pushd ui
if errorlevel 1 exit /b 1

echo === ui: npm ci ===
call npm.cmd ci
if errorlevel 1 popd & exit /b 1

echo === ui: lint ===
call npm.cmd run lint
if errorlevel 1 popd & exit /b 1

echo === ui: format:check ===
call npm.cmd run format:check
if errorlevel 1 popd & exit /b 1

echo === ui: typecheck ===
call npm.cmd run typecheck
if errorlevel 1 popd & exit /b 1

echo === ui: test ===
call npm.cmd test
if errorlevel 1 popd & exit /b 1

echo === ui: build ===
call npm.cmd run build
if errorlevel 1 popd & exit /b 1

popd

:done
echo === verify OK ===
exit /b 0
