@echo off
setlocal
REM ============================================================================
REM  PRESET 5: 16 GB RAM / 16 GB VRAM memory trim - native rendering, FG OFF
REM ============================================================================
for %%I in ("%~dp0..") do set "ROOT=%%~fI"
call "%ROOT%\RAZDA4A XEN.bat" --no-gui --host16 --nofg
