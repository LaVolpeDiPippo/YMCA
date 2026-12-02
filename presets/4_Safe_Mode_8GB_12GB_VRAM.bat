@echo off
setlocal
REM ============================================================================
REM  PRESET 4: Safe Mode — 8-12 GB VRAM Compatibility (FG OFF, VSync ON)
REM ============================================================================
for %%I in ("%~dp0..") do set "ROOT=%%~fI"
call "%ROOT%\RAZDA4A XEN.bat" --no-gui --safe --nofg
