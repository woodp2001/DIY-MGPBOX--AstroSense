; =============================================================================
; Inno Setup 6 Script — AstroSense Box (10Micron GM1000HPS V2 ASCOM Local Server)
; Standard ASCOM Driver Installer (use after building ASCOM.TenMicronReset.Switch.exe
; via ascom-driver\Build-And-Register.ps1 on a PC with ASCOM Platform installed).
; =============================================================================

#define MyAppName      "AstroSense Box (10Micron GM1000HPS V2)"
#define MyAppShortName "AstroSense Box"
#define MyAppVersion   "1.2.0"
#define MyAppPublisher "Patrick Wood"
#define MyAppExeName   "ASCOM.TenMicronReset.Switch.exe"

[Setup]
AppId={{A9E7D412-5C8B-4F31-9B10-10A1C0D00004}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppShortName}
DefaultGroupName={#MyAppShortName}
DisableProgramGroupPage=yes
PrivilegesRequired=admin
OutputDir=..\dist
OutputBaseFilename=AstroSense-Box-Setup-v{#MyAppVersion}
SetupIconFile=..\ascom-driver\ASCOM.TenMicronReset.Switch\astrosense.ico
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible x86compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\{#MyAppExeName}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a &Desktop shortcut for AstroSense Box"; GroupDescription: "Additional shortcuts:"

[Files]
Source: "..\ascom-driver\ASCOM.TenMicronReset.Switch\bin\Release\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\ascom-driver\ASCOM.TenMicronReset.Switch\astrosense.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\USER_MANUAL.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\AstroSense_Box_User_Manual.pdf"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\nina-templates\*"; DestDir: "{app}\nina-templates"; Flags: ignoreversion
Source: "..\hardware\pro_micro_wiring_diagram.jpg"; DestDir: "{app}\hardware"; Flags: ignoreversion
Source: "..\hardware\pro_micro_wiring_diagram.svg"; DestDir: "{app}\hardware"; Flags: ignoreversion
Source: "..\firmware\TenMicronUsbReset\TenMicronUsbReset.ino"; DestDir: "{app}\firmware\TenMicronUsbReset"; Flags: ignoreversion
Source: "..\ascom-driver\tools\Test-TenMicronUsbReset.ps1"; DestDir: "{app}\tools"; Flags: ignoreversion

[Icons]
Name: "{group}\AstroSense Box Monitor"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\astrosense.ico"
Name: "{group}\ASCOM Settings Dialog"; Filename: "{app}\{#MyAppExeName}"; Parameters: "/setup"; IconFilename: "{app}\astrosense.ico"
Name: "{group}\User Manual"; Filename: "{app}\USER_MANUAL.md"
Name: "{group}\Wiring Diagram"; Filename: "{app}\hardware\pro_micro_wiring_diagram.jpg"
Name: "{group}\Uninstall {#MyAppShortName}"; Filename: "{uninstallexe}"
Name: "{commondesktop}\AstroSense Box"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\astrosense.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Parameters: "/regserver"; StatusMsg: "Registering AstroSense Box ASCOM Switch and Weather Local Server..."; Flags: runhidden waituntilterminated
Filename: "{app}\{#MyAppExeName}"; Description: "Launch AstroSense Box Live Monitor"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{app}\{#MyAppExeName}"; Parameters: "/unregserver"; RunOnceId: "UnregAstroSenseBox"; Flags: runhidden waituntilterminated

[Code]
function InitializeSetup(): Boolean;
var
  AscomInstalled: Boolean;
begin
  AscomInstalled :=
    FileExists(ExpandConstant('{commonpf32}\Common Files\ASCOM\Interface\ASCOM.DeviceInterfaces.dll')) or
    FileExists(ExpandConstant('{commonpf}\Common Files\ASCOM\Interface\ASCOM.DeviceInterfaces.dll'));
  if not AscomInstalled then
  begin
    MsgBox('ASCOM Platform (7.x or 6.6 SP2+) was not found on this computer.' + #13#10 + #13#10 +
           'Please install ASCOM Platform from https://ascom-standards.org/ before running this setup.', mbCriticalError, MB_OK);
    Result := False;
    Exit;
  end;
  Result := True;
end;
