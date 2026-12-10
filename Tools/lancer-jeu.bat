@echo off
rem Lance le jeu sans passer par l'editeur.
rem La compilation passe par Godot lui-meme : il fournit ses paquets C# (Godot.NET.Sdk),
rem ce qui fonctionne meme si NuGet ne les connait pas encore sur ce PC.
rem Option : lancer-jeu.bat exploration   -> demarre directement dans le bac a sable.
call "%~dp0godot-path.bat"
pushd "%PROJECT_DIR%"
"%GODOT_CONSOLE%" --headless --path "%PROJECT_DIR%" --import || goto :erreur
"%GODOT_CONSOLE%" --headless --path "%PROJECT_DIR%" --build-solutions --quit || goto :erreur
set "EXTRA="
if /I "%~1"=="exploration" set "EXTRA=-- --start=Exploration"
"%GODOT%" --path "%PROJECT_DIR%" %EXTRA%
popd
exit /b 0
:erreur
echo La compilation a echoue.
popd
pause
exit /b 1
