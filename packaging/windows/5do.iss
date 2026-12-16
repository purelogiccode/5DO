; 5DO Windows installer (Inno Setup 6.3+).
;
; Build with packaging/windows/build-installer.ps1. The script passes BundleDir,
; AppVersion, Architecture, and the architecture compatibility directives. The
; installer is unsigned unless a sign tool is supplied with -SignCommand.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif

#ifndef VersionInfoVersion
  #define VersionInfoVersion "0.0.0.0"
#endif

#ifndef BundleDir
  #define BundleDir "..\..\artifacts\bundle\win-x64"
#endif

#ifndef Architecture
  #define Architecture "x64"
#endif

#ifndef ArchitecturesAllowed
  #define ArchitecturesAllowed "x64compatible"
#endif

#ifndef ArchitecturesInstallIn64BitMode
  #define ArchitecturesInstallIn64BitMode "x64compatible"
#endif

[Setup]
AppId={{7F1F20B2-6D06-4C2B-9C9D-0C9B1D5C6E11}
AppName=5DO
AppVersion={#AppVersion}
AppVerName=5DO {#AppVersion}
AppPublisher=5DO
AppPublisherURL=https://github.com/purelogiccode/5DO
AppSupportURL=https://github.com/purelogiccode/5DO/issues
AppUpdatesURL=https://github.com/purelogiccode/5DO/releases
VersionInfoVersion={#VersionInfoVersion}
VersionInfoDescription=5DO Setup
VersionInfoProductName=5DO
VersionInfoCompany=5DO
DefaultDirName={autopf}\5DO
DefaultGroupName=5DO
DisableProgramGroupPage=yes
OutputBaseFilename=5do-{#AppVersion}-win-{#Architecture}-setup
OutputDir=..\..\artifacts\installers
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed={#ArchitecturesAllowed}
ArchitecturesInstallIn64BitMode={#ArchitecturesInstallIn64BitMode}
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=commandline dialog
ChangesAssociations=yes
CloseApplications=yes
RestartApplications=no
SetupIconFile=..\..\src\FiveDo.Frontend.Avalonia\icon2.ico
LicenseFile=..\..\LICENSE
UninstallDisplayIcon={app}\FiveDo.exe
UninstallDisplayName=5DO {#AppVersion}
#ifdef SignToolName
SignTool={#SignToolName}
SignedUninstaller=yes
#endif

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"
Name: "fileassoc"; Description: "Associate 3DO disc images (.iso, .cue, .chd, .bin, .cdi, .nrg, .mds, .mdx, .ccd, .m3u) with 5DO"; GroupDescription: "File associations:"

[Files]
Source: "{#BundleDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\5DO"; Filename: "{app}\FiveDo.exe"
Name: "{group}\5DO CLI"; Filename: "{app}\FiveDo.Cli.exe"
Name: "{group}\Uninstall 5DO"; Filename: "{uninstallexe}"
Name: "{autodesktop}\5DO"; Filename: "{app}\FiveDo.exe"; Tasks: desktopicon

[Registry]
; Per-user associations when the installer runs without elevation, machine-wide
; associations when the user elevates. HKA selects the correct hive.
Root: HKA; Subkey: "Software\Classes\.iso"; ValueType: string; ValueName: ""; ValueData: "5DO.Disc"; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.cue"; ValueType: string; ValueName: ""; ValueData: "5DO.Disc"; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.chd"; ValueType: string; ValueName: ""; ValueData: "5DO.Disc"; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.cdi"; ValueType: string; ValueName: ""; ValueData: "5DO.Disc"; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.nrg"; ValueType: string; ValueName: ""; ValueData: "5DO.Disc"; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.mds"; ValueType: string; ValueName: ""; ValueData: "5DO.Disc"; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.mdx"; ValueType: string; ValueName: ""; ValueData: "5DO.Disc"; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.ccd"; ValueType: string; ValueName: ""; ValueData: "5DO.Disc"; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.bin"; ValueType: string; ValueName: ""; ValueData: "5DO.Disc"; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.m3u"; ValueType: string; ValueName: ""; ValueData: "5DO.Playlist"; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\5DO.Disc"; ValueType: string; ValueName: ""; ValueData: "3DO Disc Image"; Flags: uninsdeletekey; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\5DO.Disc\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\FiveDo.exe,0"; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\5DO.Disc\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\FiveDo.exe"" ""%1"""; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\5DO.Playlist"; ValueType: string; ValueName: ""; ValueData: "3DO Disc Playlist"; Flags: uninsdeletekey; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\5DO.Playlist\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\FiveDo.exe,0"; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\5DO.Playlist\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\FiveDo.exe"" ""%1"""; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\Applications\FiveDo.exe"; ValueType: none; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\Applications\FiveDo.exe\SupportedTypes"; ValueType: string; ValueName: ".iso"; ValueData: ""; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\Applications\FiveDo.exe\SupportedTypes"; ValueType: string; ValueName: ".cue"; ValueData: ""; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\Applications\FiveDo.exe\SupportedTypes"; ValueType: string; ValueName: ".chd"; ValueData: ""; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\Applications\FiveDo.exe\SupportedTypes"; ValueType: string; ValueName: ".cdi"; ValueData: ""; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\Applications\FiveDo.exe\SupportedTypes"; ValueType: string; ValueName: ".nrg"; ValueData: ""; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\Applications\FiveDo.exe\SupportedTypes"; ValueType: string; ValueName: ".mds"; ValueData: ""; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\Applications\FiveDo.exe\SupportedTypes"; ValueType: string; ValueName: ".mdx"; ValueData: ""; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\Applications\FiveDo.exe\SupportedTypes"; ValueType: string; ValueName: ".ccd"; ValueData: ""; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\Applications\FiveDo.exe\SupportedTypes"; ValueType: string; ValueName: ".bin"; ValueData: ""; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\Applications\FiveDo.exe\SupportedTypes"; ValueType: string; ValueName: ".m3u"; ValueData: ""; Tasks: fileassoc

[Run]
Filename: "{app}\FiveDo.exe"; Description: "Launch 5DO"; Flags: nowait postinstall skipifsilent

[Code]
const
  AssociationBackupKey = 'Software\5DO\InstallerAssociationBackup';
  AssociationInstalledValue = 'Installed';
  ApplicationKey = 'Software\Classes\Applications\FiveDo.exe';

procedure BackupAssociation(const Extension: String);
var
  SourceKey: String;
  Value: String;
begin
  if RegValueExists(HKA, AssociationBackupKey, Extension + '_exists') then
  begin
    Exit;
  end;

  SourceKey := 'Software\Classes\' + Extension;
  if RegQueryStringValue(HKA, SourceKey, '', Value) then
  begin
    RegWriteStringValue(HKA, AssociationBackupKey, Extension + '_exists', '1');
    RegWriteStringValue(HKA, AssociationBackupKey, Extension + '_value', Value);
  end
  else
  begin
    RegWriteStringValue(HKA, AssociationBackupKey, Extension + '_exists', '0');
  end;
end;

procedure BackupAssociations;
begin
  BackupAssociation('.iso');
  BackupAssociation('.cue');
  BackupAssociation('.chd');
  BackupAssociation('.cdi');
  BackupAssociation('.nrg');
  BackupAssociation('.mds');
  BackupAssociation('.mdx');
  BackupAssociation('.ccd');
  BackupAssociation('.bin');
  BackupAssociation('.m3u');
  RegWriteStringValue(HKA, AssociationBackupKey, AssociationInstalledValue, '1');
end;

procedure RestoreAssociation(const Extension: String);
var
  ExistsFlag: String;
  TargetKey: String;
  Value: String;
  CurrentValue: String;
  HasCurrent: Boolean;
  OwnedBy5DO: Boolean;
begin
  if not RegQueryStringValue(HKA, AssociationBackupKey, Extension + '_exists', ExistsFlag) then
  begin
    Exit;
  end;

  TargetKey := 'Software\Classes\' + Extension;
  CurrentValue := '';
  HasCurrent := RegQueryStringValue(HKA, TargetKey, '', CurrentValue);
  OwnedBy5DO := (not HasCurrent) or (CurrentValue = '5DO.Disc') or (CurrentValue = '5DO.Playlist');
  if OwnedBy5DO then
  begin
    if ExistsFlag = '1' then
    begin
      Value := '';
      if not RegQueryStringValue(HKA, AssociationBackupKey, Extension + '_value', Value) then
      begin
        Value := '';
      end;
      RegWriteStringValue(HKA, TargetKey, '', Value);
    end
    else
    begin
      RegDeleteValue(HKA, TargetKey, '');
      RegDeleteKeyIfEmpty(HKA, TargetKey);
    end;
  end;

  RegDeleteValue(HKA, AssociationBackupKey, Extension + '_exists');
  RegDeleteValue(HKA, AssociationBackupKey, Extension + '_value');
end;

procedure DeleteSupportedType(const Extension: String);
begin
  RegDeleteValue(HKA, ApplicationKey + '\SupportedTypes', Extension);
end;

procedure RestoreAssociations;
var
  InstalledFlag: String;
begin
  if not RegQueryStringValue(HKA, AssociationBackupKey, AssociationInstalledValue, InstalledFlag) then
  begin
    Exit;
  end;

  if InstalledFlag = '1' then
  begin
    RestoreAssociation('.iso');
    RestoreAssociation('.cue');
    RestoreAssociation('.chd');
    RestoreAssociation('.cdi');
    RestoreAssociation('.nrg');
    RestoreAssociation('.mds');
    RestoreAssociation('.mdx');
    RestoreAssociation('.ccd');
    RestoreAssociation('.bin');
    RestoreAssociation('.m3u');
    DeleteSupportedType('.iso');
    DeleteSupportedType('.cue');
    DeleteSupportedType('.chd');
    DeleteSupportedType('.cdi');
    DeleteSupportedType('.nrg');
    DeleteSupportedType('.mds');
    DeleteSupportedType('.mdx');
    DeleteSupportedType('.ccd');
    DeleteSupportedType('.bin');
    DeleteSupportedType('.m3u');
    RegDeleteKeyIfEmpty(HKA, ApplicationKey + '\SupportedTypes');
    RegDeleteKeyIfEmpty(HKA, ApplicationKey);
    RegDeleteValue(HKA, AssociationBackupKey, AssociationInstalledValue);
  end;

  RegDeleteKeyIfEmpty(HKA, AssociationBackupKey);
  RegDeleteKeyIfEmpty(HKA, 'Software\5DO');
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then
  begin
    if WizardIsTaskSelected('fileassoc') then
    begin
      BackupAssociations;
    end;
  end
  else if CurStep = ssPostInstall then
  begin
    SaveStringToFile(ExpandConstant('{app}\.5do-install'), 'installed', False);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    DeleteFile(ExpandConstant('{app}\.5do-install'));
  end
  else if CurUninstallStep = usPostUninstall then
  begin
    RestoreAssociations;
  end;
end;
