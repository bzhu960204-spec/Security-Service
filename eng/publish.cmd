@echo off
rem 发布 Service、Desktop、Cli 到同一个目录 artifacts\publish\（依赖框架，win-x64），供 bulwark-cli install --from 使用。
rem ui\dist 存在时一并复制到 artifacts\publish\ui\。目标电脑需要安装 .NET 10 桌面运行时。
setlocal
set DOTNET_CLI_TELEMETRY_OPTOUT=1
set DOTNET_NOLOGO=1
cd /d "%~dp0.."

set OUT=artifacts\publish
if exist "%OUT%" rmdir /s /q "%OUT%"
if exist "%OUT%" exit /b 1

for %%P in (Bulwark.Service Bulwark.Desktop Bulwark.Cli) do (
  echo === publish %%P ===
  dotnet publish "src\%%P\%%P.csproj" -c Release -r win-x64 --self-contained false -o "%OUT%"
  if errorlevel 1 exit /b 1
)

if exist "ui\dist\index.html" (
  echo === copy ui\dist ===
  xcopy "ui\dist" "%OUT%\ui\" /E /I /Y /Q >nul
  if errorlevel 1 exit /b 1
) else (
  echo WARNING: ui\dist not found, UI files were not copied. Run "npm.cmd run build" in ui first.
)

echo.
echo === publish OK: %OUT% ===
echo The target machine needs the .NET 10 Desktop Runtime (it includes the .NET Runtime).
echo Install from an elevated prompt: bulwark-cli install --from ^<this folder^>
exit /b 0
