chcp 65001
if exist bin\prepare-save.ps1 powershell -NoProfile -ExecutionPolicy Bypass -File bin\prepare-save.ps1
.\bin\me3.exe launch -p dionysus.me3
