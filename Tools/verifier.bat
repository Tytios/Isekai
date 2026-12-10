@echo off
rem Verification complete du projet : compilation, tests, puis lancement court sans fenetre.
rem C'est ce que Claude execute avant de terminer une tache. Resultat dans la console.
rem Option : verifier.bat auto   -> pas de pause a la fin (utilisation automatique par Claude Code).
set "PAUSE_CMD=pause"
if /I "%~1"=="auto" set "PAUSE_CMD=rem"
call "%~dp0godot-path.bat"
pushd "%PROJECT_DIR%"

echo === 1/4 Import des ressources par Godot ===
"%GODOT_CONSOLE%" --headless --path "%PROJECT_DIR%" --import || goto :erreur

rem Compilation par dotnet uniquement : la compilation par Godot (--build-solutions --quit)
rem reste parfois bloquee sans jamais se fermer.
echo === 2/4 Compilation de la solution ===
dotnet build Issekai.sln -nologo -v q || goto :erreur

echo === 3/4 Tests ===
dotnet test Tests\Issekai.Simulation.Tests\Issekai.Simulation.Tests.csproj -nologo -v q || goto :erreur

echo === 4/4 Lancement court (exploration, sans fenetre) ===
"%GODOT_CONSOLE%" --headless --path "%PROJECT_DIR%" --quit-after 300 -- --start=Exploration || goto :erreur

echo.
echo Tout est OK.
popd
%PAUSE_CMD%
exit /b 0

:erreur
echo.
echo ECHEC : voir les messages ci-dessus.
popd
%PAUSE_CMD%
exit /b 1
