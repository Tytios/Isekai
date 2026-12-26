@echo off
rem Verification complete du projet : compilation, tests, puis lancement court sans fenetre.
rem Option : verifier.bat auto   -> pas de pause a la fin (utilisation automatique par un outil).
set "PAUSE_CMD=pause"
if /I "%~1"=="auto" set "PAUSE_CMD=rem"
call "%~dp0godot-path.bat"
pushd "%PROJECT_DIR%"

echo === 1/5 Import des ressources par Godot ===
"%GODOT_CONSOLE%" --headless --path "%PROJECT_DIR%" --import || goto :erreur

rem Compilation par dotnet uniquement : la compilation par Godot (--build-solutions --quit)
rem reste parfois bloquee sans jamais se fermer.
echo === 2/5 Compilation de la solution ===
dotnet build Isekai.sln -nologo -v q || goto :erreur

echo === 3/5 Tests ===
dotnet test Tests\Isekai.Simulation.Tests\Isekai.Simulation.Tests.csproj -nologo -v q || goto :erreur
dotnet run --project Tools\textes || goto :erreur

echo === 4/5 Lancement court (exploration, puis debut de partie complet, sans fenetre) ===
"%GODOT_CONSOLE%" --headless --path "%PROJECT_DIR%" --quit-after 1500 -- --start=Exploration || goto :erreur

"%GODOT_CONSOLE%" --headless --path "%PROJECT_DIR%" --quit-after 3000 -- --start=Prologue --offline --rush || goto :erreur

echo === 5/5 Sondes (le jeu se controle lui-meme) ===
rem Cinq parts independantes, lancees ensemble ; --probe=1 a --probe=5 pour en refaire une seule a la main.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0sondes.ps1" || goto :erreur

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
