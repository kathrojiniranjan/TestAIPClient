@echo off

set TARGETPATH=%1

REM Adding Apply sensitivity label call command 
reg add HKLM\SOFTWARE\Classes\CLSID\{5D3CE662-96C7-4852-8D01-AF2E619598D2} /f
reg add HKLM\SOFTWARE\Classes\CLSID\{5D3CE662-96C7-4852-8D01-AF2E619598D2}\LocalServer32 /t REG_SZ /d "%TARGETPATH%..\Output\MSIP.App.exe" /f

REM First Level main menu with the product name
reg add HKLM\SOFTWARE\Classes\AllFileSystemObjects\shell\Microsoft.Azip.RightClick /f
reg add HKLM\SOFTWARE\Classes\AllFileSystemObjects\shell\Microsoft.Azip.RightClick /t REG_SZ /d "Apply sensitivity label with Microsoft Purview" /f
reg add HKLM\SOFTWARE\Classes\AllFileSystemObjects\shell\Microsoft.Azip.RightClick /t REG_SZ /v "MultiSelectModel" /d "Player" /f
reg add HKLM\SOFTWARE\Classes\AllFileSystemObjects\shell\Microsoft.Azip.RightClick\DropTarget /f
reg add HKLM\SOFTWARE\Classes\AllFileSystemObjects\shell\Microsoft.Azip.RightClick\DropTarget /t REG_SZ /v "CLSID" /d "{5D3CE662-96C7-4852-8D01-AF2E619598D2}" /f
reg add HKLM\SOFTWARE\Classes\AllFileSystemObjects\shell\Microsoft.Azip.RightClick /t REG_EXPAND_SZ /v "Icon" /d "%TARGETPATH%..\Output\MSIP.NativeRes.dll,-101" /f
reg add HKLM\SOFTWARE\Classes\AllFileSystemObjects\shell\Microsoft.Azip.RightClick /t REG_EXPAND_SZ /v "MUIVerb" /d "@%TARGETPATH%..\Output\MSIP.NativeRes.dll,-1001" /f

