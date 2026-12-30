@echo off
setlocal
where py >nul 2>&1
if errorlevel 1 goto fallback
py -3 -X utf8 "%~dp0inbox" %*
exit /b %ERRORLEVEL%
:fallback
python -X utf8 "%~dp0inbox" %*
exit /b %ERRORLEVEL%
