@echo off
rem Fabrique le dossier de jeu a donner a un ami : builds\Isekai, et le meme en un fichier zip.
rem Il n'a besoin ni de Godot, ni de .NET. Les modeles d'export de Godot sont ranges a cote de Godot
rem (chemin dans export_presets.cfg).
call "%~dp0godot-path.bat"
set "OUT=%PROJECT_DIR%\builds\Isekai"
if exist "%OUT%" rmdir /s /q "%OUT%"
mkdir "%OUT%\Licences" || goto :erreur
pushd "%PROJECT_DIR%"
dotnet build Isekai.sln -nologo -v q || goto :erreur
"%GODOT_CONSOLE%" --headless --path "%PROJECT_DIR%" --export-release "Windows" "%OUT%\Isekai.exe"
if not exist "%OUT%\Isekai.pck" goto :erreur
rem Steam : sa bibliotheque et le numero de test de Valve (a retirer quand le jeu aura le sien).
copy /y "Libraries\Steamworks.NET\steam_api64.dll" "%OUT%" >nul || goto :erreur
copy /y steam_appid.txt "%OUT%" >nul || goto :erreur
copy /y "Tools\version-a-donner\LISEZ-MOI.txt" "%OUT%" >nul || goto :erreur
copy /y CREDITS.md "%OUT%\Licences\Credits.txt" >nul
copy /y "Libraries\Steamworks.NET\LICENSE.txt" "%OUT%\Licences\Steamworks.NET.txt" >nul
copy /y "Tools\version-a-donner\Godot.txt" "%OUT%\Licences\Godot.txt" >nul || goto :erreur
for /d %%D in (Assets\Fonts\*) do copy /y "%%D\OFL.txt" "%OUT%\Licences\Police %%~nxD.txt" >nul
if exist builds\Isekai.zip del builds\Isekai.zip
"%SystemRoot%\System32\tar.exe" -a -c -f builds\Isekai.zip -C builds Isekai || goto :erreur
popd
echo Pret : %PROJECT_DIR%\builds\Isekai.zip
exit /b 0
:erreur
echo La version a installer n'a pas pu etre preparee.
exit /b 1
