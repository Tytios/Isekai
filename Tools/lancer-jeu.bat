@echo off
rem Lance le jeu sans passer par l'editeur.
rem Compilation par dotnet (paquets via NuGet.config) : la compilation par Godot
rem (--build-solutions --quit) reste parfois bloquee sans jamais se fermer.
rem Option : lancer-jeu.bat exploration   -> demarre directement dans le bac a sable.
call "%~dp0godot-path.bat"
pushd "%PROJECT_DIR%"
"%GODOT_CONSOLE%" --headless --path "%PROJECT_DIR%" --import || goto :erreur
dotnet build Issekai.sln -nologo -v q || goto :erreur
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
