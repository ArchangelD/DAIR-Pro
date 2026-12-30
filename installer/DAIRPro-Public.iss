#ifndef SourceDir
#define SourceDir "..\artifacts\publish"
#endif
[Setup]
AppId={{E87BE2CD-1D24-433F-988D-558E4C4BFEA1}
AppName=D’AIR Pro
AppVersion=1.0.0
LicenseFile=Windows-SDK-terms.txt
AppPublisher=Danil Lobachev
DefaultDirName={localappdata}\Programs\DAIR Pro
DefaultGroupName=D’AIR Pro
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\artifacts\installer
OutputBaseFilename=DAIRPro-Public-1.0.0-Setup
SetupIconFile=..\src\DAIRPro\Assets\DAIRPro.ico
UninstallDisplayIcon={app}\DAIRPro.exe
Uninstallable=not IsQATest
CreateUninstallRegKey=not IsQATest
ChangesAssociations=yes
Compression=lzma2/fast
LZMANumBlockThreads=1
SolidCompression=yes
WizardStyle=modern
DisableProgramGroupPage=yes
CloseApplications=no
RestartApplications=no
[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"
[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked; Check: not IsQATest
Name: "fileintegration"; Description: "Register D’AIR Pro as an optional Open with application"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked; Check: not IsQATest
[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: "Data\*,Data.*\*,.installed*,unins*.exe,unins*.dat,*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs
[Icons]
Name: "{userprograms}\D’AIR Pro"; Filename: "{app}\DAIRPro.exe"; WorkingDir: "{app}"; Check: not IsQATest
Name: "{userdesktop}\D’AIR Pro"; Filename: "{app}\DAIRPro.exe"; WorkingDir: "{app}"; Tasks: desktopicon; Check: not IsQATest
[Registry]
Root: HKCU; Subkey: "Software\Classes\DAIRPro.Audio"; ValueType: string; ValueData: "D’AIR Pro audio"; Tasks: fileintegration; Check: not IsQATest
Root: HKCU; Subkey: "Software\Classes\DAIRPro.Audio\DefaultIcon"; ValueType: string; ValueData: "{app}\DAIRPro.exe,0"; Tasks: fileintegration; Check: not IsQATest
Root: HKCU; Subkey: "Software\Classes\DAIRPro.Audio\shell\open\command"; ValueType: string; ValueData: """{app}\DAIRPro.exe"" ""%1"""; Tasks: fileintegration; Check: not IsQATest
Root: HKCU; Subkey: "Software\Classes\Applications\DAIRPro.exe"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "D’AIR Pro"; Tasks: fileintegration; Check: not IsQATest
Root: HKCU; Subkey: "Software\Classes\Applications\DAIRPro.exe\DefaultIcon"; ValueType: string; ValueData: "{app}\DAIRPro.exe,0"; Tasks: fileintegration; Check: not IsQATest
Root: HKCU; Subkey: "Software\Classes\Applications\DAIRPro.exe\shell\open\command"; ValueType: string; ValueData: """{app}\DAIRPro.exe"" ""%1"""; Tasks: fileintegration; Check: not IsQATest
[Run]
Filename: "{app}\DAIRPro.exe"; Description: "{cm:LaunchProgram,D’AIR Pro}"; Flags: nowait postinstall skipifsilent; Check: not IsQATest
[Code]
function IsQATest: Boolean;
begin
 Result := ExpandConstant('{param:QATEST|0}') = '1';
end;
procedure CurStepChanged(CurStep: TSetupStep);
begin
 if (CurStep = ssPostInstall) and (not IsQATest) then
  SaveStringToFile(ExpandConstant('{app}\.installed'), '', False);
end;


