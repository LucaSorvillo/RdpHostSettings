; Installer di RDP Host Settings. Lo compila build.ps1, che passa in Source la cartella pubblicata.

#ifndef Source
  #error Usa build.ps1: serve la cartella pubblicata
#endif
#if Ver < EncodeVer(6, 6, 0)
  #error Serve Inno Setup 6.6 o successivo
#endif

#define AppName "RDP Host Settings"
#define AppExe "RdpHostSettings.exe"
#define AppUrl "https://github.com/LucaSorvillo/RdpHostSettings"

; Deve coincidere con DataFolder.InstalledName.
#define DataFolder "{commonappdata}\RdpHostSettings"

[Setup]
AppId={{B7C0C9D4-5E0B-4C52-9A5D-6F1F3B0E7A21}
AppName={#AppName}
AppVersion={#GetStringFileInfo(AddBackslash(Source) + AppExe, PRODUCT_VERSION)}
AppPublisher=LucaSorvillo
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}/issues
VersionInfoVersion={#GetVersionNumbersString(AddBackslash(Source) + AppExe)}
; Sempre in Programmi: un'app che gira da amministratore non deve stare in una cartella che tutti possono modificare.
DefaultDirName={autopf}\RdpHostSettings
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.22000
; Deve coincidere con App.RunningMutex.
AppMutex=Global\RdpHostSettings
OutputBaseFilename=RdpHostSettings-setup-x64
SetupIconFile=..\src\RdpHostSettings\Assets\AppIcon.ico
UninstallDisplayName={#AppName}
UninstallDisplayIcon={app}\{#AppExe}
WizardStyle=modern dynamic
ShowLanguageDialog=no
Compression=lzma2/max
SolidCompression=yes

[Languages]
; La prima vale per chi usa Windows in un'altra lingua.
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "it"; MessagesFile: "compiler:Languages\Italian.isl"

[Messages]
it.ButtonYes=&Sì
en.ConfirmUninstall=Do you want to remove %1?%n%nThe Remote Desktop settings stay as they are. To go back to the Windows ones, apply the Default preset in the app first.
it.ConfirmUninstall=Vuoi rimuovere %1?%n%nLe impostazioni di Desktop remoto restano come sono. Per tornare a quelle di Windows, applica prima il preset Default dall'app.

[CustomMessages]
en.KeepData=Do you want to keep the backups and the saved combinations?%n%nThey are in %1. If you choose No, they are deleted.
it.KeepData=Vuoi conservare i backup e le combinazioni salvate?%n%nSono in %1. Se scegli No vengono eliminati.

[Files]
Source: "{#Source}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs
; Dice all'app che è installata: senza questo file terrebbe i dati accanto all'exe, come la versione portable.
Source: "installed.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: postinstall nowait skipifsilent runascurrentuser

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Folder: String;
begin
  if CurUninstallStep <> usPostUninstall then
    Exit;

  { In modalità silenziosa non si può chiedere: i backup restano. }
  Folder := ExpandConstant('{#DataFolder}');
  if DirExists(Folder) and not UninstallSilent then
    if MsgBox(FmtMessage(CustomMessage('KeepData'), [Folder]), mbConfirmation, MB_YESNO) = IDNO then
      DelTree(Folder, True, True, True);
end;
