@echo off
rem Builds Concilium.exe (Windows, 64-bit, self-contained, single file).
rem Needs the .NET 8 SDK: https://dotnet.microsoft.com/download/dotnet/8.0
rmdir /s /q dist 2>nul
dotnet publish Concilium.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -p:DebugSymbols=false -o dist
echo.
echo Copy ONLY dist\Concilium.exe to other PCs. You do not need other files or the .NET runtime.
echo Do NOT use the files in the bin\ folder: they need the .NET runtime and other files next to them.
pause
