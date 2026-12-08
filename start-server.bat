@echo off
setlocal EnableExtensions

cd /d "%~dp0"

echo ==========================================
echo   斗地主服务端一键重启 (Nakama + PostgreSQL)
echo ==========================================
echo.

docker info >nul 2>&1
if errorlevel 1 (
    echo [错误] Docker 未运行，请先启动 Docker Desktop。
    if /i not "%~1"=="--no-pause" pause
    exit /b 1
)

echo [1/3] 停止旧服务端...
docker compose down --remove-orphans
if errorlevel 1 (
    echo [错误] 停止旧服务端失败。
    if /i not "%~1"=="--no-pause" pause
    exit /b 1
)

echo.
echo [2/3] 重新编译 Go 模块并启动服务...
docker compose up -d --force-recreate --wait
if errorlevel 1 (
    echo [错误] 启动失败，最近日志：
    docker compose logs --tail 40
    if /i not "%~1"=="--no-pause" pause
    exit /b 1
)

echo.
echo [3/3] 检查运行时模块...
docker compose logs nakama --tail 300 | findstr /C:"Startup done" >nul
if errorlevel 1 (
    echo [警告] 未在最近日志中发现 Startup done，请执行 docker compose logs nakama 检查。
) else (
    echo [OK] Nakama 已启动，doudizhu.so 已加载。
)

echo.
echo 服务地址：
echo   HTTP API : http://127.0.0.1:7350
echo   控制台   : http://127.0.0.1:7351  ^(admin / password^)
echo.
docker compose ps
echo.
echo 查看实时日志：docker compose logs -f nakama
echo 停止服务端  ：docker compose down

if /i not "%~1"=="--no-pause" pause
endlocal
