@echo off
rem Allège et recadre un modèle généré (plateforme IA) pour le jeu, avec Blender en ligne de commande.
rem Usage : Tools\preparer-modele.bat entree.glb sortie.glb [--triangles 4000] [--taille 1.2] [--hauteur 1] [--tuile] [--apercu img.png]
rem Voir Tools\blender\preparer_modele.py pour le détail des options.
setlocal
set BLENDER=C:\Program Files\Blender Foundation\Blender 5.1\blender.exe
if not exist "%BLENDER%" (
  echo Blender introuvable : %BLENDER%
  exit /b 1
)
"%BLENDER%" -b -P "%~dp0blender\preparer_modele.py" -- %*
