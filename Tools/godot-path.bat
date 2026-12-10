@echo off
rem Chemin de Godot 4.7.2 .NET sur ce PC. C'est le SEUL endroit a modifier si Godot change de dossier.
set "GODOT_DIR=C:\Users\tophe\Documents\GODOT\Godot_v4.7.2-stable_mono_win64"
set "GODOT=%GODOT_DIR%\Godot_v4.7.2-stable_mono_win64.exe"
set "GODOT_CONSOLE=%GODOT_DIR%\Godot_v4.7.2-stable_mono_win64_console.exe"
rem Dossier du projet (parent du dossier Tools).
for %%I in ("%~dp0..") do set "PROJECT_DIR=%%~fI"
