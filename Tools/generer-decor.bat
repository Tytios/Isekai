@echo off
rem Régénère les tuiles, arbres, rochers et bâtiments low poly (Assets\Models\Generated) avec Blender.
rem Voir Tools\blender\generer_decor.py : palette, cotes et graines sont dans le script.
setlocal
set BLENDER=C:\Program Files\Blender Foundation\Blender 5.1\blender.exe
if not exist "%BLENDER%" (
  echo Blender introuvable : %BLENDER%
  exit /b 1
)
"%BLENDER%" -b -P "%~dp0blender\generer_decor.py" -- "%~dp0..\Assets\Models\Generated"
