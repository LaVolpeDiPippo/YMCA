@echo off
setlocal
REM ============================================================================
REM  PRESET 1: Main — Pure Native (Zero Latency, Stage 3.8 Recommended)
REM ============================================================================
for %%I in ("%~dp0..") do set "ROOT=%%~fI"
call "%ROOT%\RAZDA4A XEN.bat" --no-gui --main --nofg
