@echo off
rem Hyper-V Tool starten (normal per Doppelklick, nicht "Als Administrator").
start "" powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "%~dp0HyperV-Tool.ps1"
