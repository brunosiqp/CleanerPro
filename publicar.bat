@echo off
rem Gera um unico CleanerPro.exe (nao precisa instalar o .NET na maquina de destino)
dotnet publish src\CleanerPro\CleanerPro.csproj -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true ^
  -o publish
echo.
echo Pronto: publish\CleanerPro.exe
pause
