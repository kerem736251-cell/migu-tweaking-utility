@echo off
rem Migu: neueste Version holen, Release bauen und hochladen, dann Backend deployen.
cd /d "%USERPROFILE%\Documents\claude\migu-tweaking-utility" || (echo Repo-Ordner nicht gefunden. & pause & exit /b 1)
echo === 1/3 Neueste Version von GitHub holen ===
git pull || (echo git pull fehlgeschlagen. & pause & exit /b 1)
echo === 2/3 Release bauen und hochladen ===
powershell -NoProfile -ExecutionPolicy Bypass -File "scripts\release.ps1" || (echo release.ps1 fehlgeschlagen. & pause & exit /b 1)
echo === 3/3 Backend deployen ===
cd backend
call npx.cmd wrangler deploy || (echo Deploy fehlgeschlagen. & pause & exit /b 1)
echo.
echo Fertig. Neue Rollen und Tweaks sind live, die App updatet sich bei allen automatisch.
pause
