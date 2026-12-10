@echo off
rem Ouvre le projet Issekai dans l'editeur Godot.
call "%~dp0godot-path.bat"
start "" "%GODOT%" --path "%PROJECT_DIR%" --editor
