@echo off
setlocal
if exist "%~dp0AdvancedTools\ReonNotch.exe" start "" /wait "%~dp0AdvancedTools\ReonNotch.exe" --setup-classic "%~dp0PixelPerch\pixelperch.exe"
if exist "%~dp0PixelPerch\pixelperch.exe" start "" "%~dp0PixelPerch\pixelperch.exe"
endlocal
