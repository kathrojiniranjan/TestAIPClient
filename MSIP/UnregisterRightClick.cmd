@echo off

reg delete HKLM\SOFTWARE\Classes\CLSID\{5D3CE662-96C7-4852-8D01-AF2E619598D2} /f
reg delete HKLM\SOFTWARE\Classes\AllFilesystemObjects\shell\Microsoft.Azip.RightClick /f

rem Remove old legacy keys:
reg delete HKCR\CLSID\{5D3CE662-96C7-4852-8D01-AF2E619598D2} /f
reg delete HKCR\CLSID\{2AD9C0AD-EA1B-4DFE-8E3E-CB7E36C1B43F} /f
reg delete HKCR\CLSID\{7B84861E-D3EE-4D51-AAA4-2C8ECB5238C4} /f
reg delete HKCR\CLSID\{D915B193-F29F-455D-AF74-D668F9E32D21} /f
reg delete HKCR\AllFileSystemObjects\shell\Microsoft.Azip.RightClick /f
reg delete HKCR\AllFileSystemObjects\shell\Microsoft.Azip.FileFormatSpy /f
reg delete HKCR\Microsoft.Azip.MainMenu /f
echo Ended with exit code %errorlevel%
exit /b 0
