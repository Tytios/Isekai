@echo off
rem Fabrique (ou met a jour) une copie jouable du jeu, a part, depuis le dernier commit : on y joue sans
rem ouvrir l'editeur et sans etre gene par le travail en cours dans ce dossier.
rem Resultat : ..\Isekai-jouable\JOUER.bat. Les sauvegardes sont les memes que celles du jeu lance d'ici.
call "%~dp0godot-path.bat"
for %%I in ("%PROJECT_DIR%\..\Isekai-jouable") do set "PLAY_DIR=%%~fI"
if not exist "%PLAY_DIR%\.git" git clone --quiet "%PROJECT_DIR%" "%PLAY_DIR%" || goto :erreur
rem Cette copie n'est jamais modifiee a la main : elle suit exactement le dernier commit.
git -C "%PLAY_DIR%" fetch --quiet origin || goto :erreur
git -C "%PLAY_DIR%" reset --quiet --hard origin/main || goto :erreur
pushd "%PLAY_DIR%"
rem Compiler d'abord : l'import a besoin des types de ressources du jeu.
dotnet build Isekai.csproj -nologo -v q || goto :erreur
"%GODOT_CONSOLE%" --headless --path "%PLAY_DIR%" --import || goto :erreur
popd
> "%PLAY_DIR%\JOUER.bat" echo @start "" "%GODOT%" --path "%PLAY_DIR%" -- --review-lessons
echo Pret : %PLAY_DIR%\JOUER.bat
exit /b 0
:erreur
echo La copie jouable n'a pas pu etre preparee.
exit /b 1
