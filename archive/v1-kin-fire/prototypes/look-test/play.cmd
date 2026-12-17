@echo off
rem Starts the playable test (hero, sword, bandits in the dusk village). Double-click to run.
set "T=%~dp0..\..\.tools"
rem After the move into archive/v1-kin-fire/ the toolchain sits four levels up
if not exist "%T%" set "T=%~dp0..\..\..\..\.tools"
set "DOTNET_ROOT=%T%\dotnet"
set "DOTNET_CLI_HOME=%T%\dotnet-home"
set "PATH=%T%\dotnet;%PATH%"
set "HOME=%T%\godot-home"
set "APPDATA=%T%\godot-home\appdata"
start "" "%T%\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --path "%~dp0." -- --frame=play
