@echo off
setlocal
cd /d "%~dp0"
docker info >nul 2>&1 || goto unavailable
if not exist .env (
 powershell.exe -NoProfile -Command "Set-Content -Encoding ASCII -Path .env -Value ('DB_PASSWORD='+[guid]::NewGuid().ToString('N'))" || goto failed
)
docker compose up -d --build || goto failed
powershell.exe -NoProfile -Command "for($i=0;$i -lt 60;$i++){try{Invoke-RestMethod 'http://127.0.0.1:5051/api/ready' -TimeoutSec 2 -ErrorAction Stop;exit 0}catch{Start-Sleep 1}};exit 1" || goto failed
start "" "http://localhost:5051"
echo Running at http://localhost:5051
pause
exit /b 0
:unavailable
echo Start Docker Desktop in Linux containers mode and try again.
pause
exit /b 1
:failed
docker compose logs --tail 30 api
echo Check Docker Desktop, port availability and previous errors.
pause
exit /b 1
