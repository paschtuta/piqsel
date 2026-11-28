; Piqsel installer (Inno Setup 6.3+ / 7)
; Build with tools\build.ps1, which publishes the app first.

#define AppName "Piqsel"
#define AppVersion "1.3.0"
#define AppExe "Piqsel.exe"
#define PublishDir "..\publish"

[Setup]
AppId={{8C1F4E2A-5B7D-4C3E-9A61-2F0D7B5E9C41}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Piqsel
AppCopyright=© 2026 Piqsel
VersionInfoVersion={#AppVersion}.0
VersionInfoDescription={#AppName} Setup
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
DisableWelcomePage=no
; Installs per-user without admin by default; the wizard offers "install for all users" too.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\dist
OutputBaseFilename=Piqsel_Setup_x64
SetupIconFile=..\src\Piqsel\Assets\piqsel.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
WizardStyle=modern
WizardSizePercent=110
WizardImageFile=art\wizard-164.bmp,art\wizard-205.bmp,art\wizard-246.bmp,art\wizard-328.bmp
WizardSmallImageFile=art\small-55.bmp,art\small-69.bmp,art\small-83.bmp,art\small-110.bmp
Compression=lzma2/ultra64
SolidCompression=yes
CloseApplications=yes
ChangesAssociations=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Messages]
WelcomeLabel2=This will install [name/ver] on your computer.%n%nPiqsel upscales your photos to 1080p, 2K, 4K, 8K or any custom size, using AI on your graphics card or fast classic resampling. Everything runs locally; nothing is uploaded.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "contextmenu"; Description: "Add ""Upscale with Piqsel"" to the right-click menu of images"; GroupDescription: "Integration:"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\image\shell\Piqsel"; ValueType: string; ValueName: ""; ValueData: "Upscale with Piqsel"; Flags: uninsdeletekey; Tasks: contextmenu
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\image\shell\Piqsel"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\{#AppExe}"",0"; Tasks: contextmenu
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\image\shell\Piqsel\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"" ""%1"""; Tasks: contextmenu

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
; In-app updates run this installer with /SILENT /update=1 and expect Piqsel to reopen afterwards.
Filename: "{app}\{#AppExe}"; Flags: nowait; Check: IsAppUpdate

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\Temp\Piqsel"

[Code]
function IsAppUpdate: Boolean;
begin
  Result := ExpandConstant('{param:update|0}') = '1';
end;
