@echo off
rem Régénère tous les modèles 3D du jeu (Assets\Models\Generated) avec Blender :
rem décor et village, personnages, créatures, monstres, armes, hall et gestes. Voir les scripts de Tools\blender.
setlocal
set BLENDER=C:\Program Files\Blender Foundation\Blender 5.1\blender.exe
if not exist "%BLENDER%" (
  echo Blender introuvable : %BLENDER%
  exit /b 1
)
"%BLENDER%" -b -P "%~dp0blender\generer_decor.py" -- "%~dp0..\Assets\Models\Generated"
for %%S in (personnages creatures monstres armes hall) do "%BLENDER%" -b -P "%~dp0blender\generer_%%S.py" -- "%~dp0..\Assets\Models"

rem La capitale : ses modeles, puis sa scene.
for %%S in (generer_capitale batir_capitale) do "%BLENDER%" -b -P "%~dp0blender\%%S.py"

rem Les enseignes, puis leur place devant chaque etablissement (en dernier : elles se posent sur les scenes).
"%BLENDER%" -b -P "%~dp0blender\generer_enseignes.py"

rem Les sanctuaires d'Elumine, sa statue, ses haltes et les petits autels.
"%BLENDER%" -b -P "%~dp0blender\generer_autels.py"
