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
