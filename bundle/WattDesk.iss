[Setup]
AppId=WattDesk.Native
AppName=WattDesk
AppVersion=2.3.2
DefaultDirName={autopf}\WattDesk
DefaultGroupName=WattDesk
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
MinVersion=10.0.22000
PrivilegesRequired=admin
OutputDir=.
OutputBaseFilename=WattDesk-Setup-x64
SetupIconFile=..\app\Watt.ico
UninstallDisplayIcon={app}\Watt.ico
WizardStyle=modern
Compression=zip/1
SolidCompression=no
DisableProgramGroupPage=yes
AppMutex=Local\WattDesk.Instance
[Languages]
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
[Tasks]
Name: "startup"; Description: "Запускать WattDesk при входе в Windows"
Name: "desktop"; Description: "Добавить ярлык на рабочий стол"
Name: "pawn"; Description: "Установить драйвер PawnIO для датчиков, если он отсутствует"; Check: NeedPawn
[Files]
Source: "..\out\Release\*"; DestDir: "{app}"; Excludes: "page*.png,check.*,*.pdb,*.txt,*.bak,*.log"; Flags: recursesubdirs createallsubdirs ignoreversion
Source: "installed.flag"; DestDir: "{app}"; Flags: ignoreversion
Source: "PawnIO_setup.exe"; DestDir: "{tmp}"; Flags: deleteafterinstall; Tasks: pawn; Check: NeedPawn
[Icons]
Name: "{userprograms}\WattDesk"; Filename: "{app}\WattDesk.exe"
Name: "{userdesktop}\WattDesk"; Filename: "{app}\WattDesk.exe"; Tasks: desktop
Name: "{userstartup}\WattDesk"; Filename: "{app}\WattDesk.exe"; Parameters: "--tray"; Tasks: startup
[Run]
Filename: "{app}\WattDesk.exe"; Description: "Открыть WattDesk"; Flags: postinstall nowait skipifsilent runasoriginaluser
Filename: "{app}\WattDesk.exe"; Parameters: "--updated ""{srcexe}"""; Flags: nowait runasoriginaluser; Check: IsUpdate
[Code]
function IsUpdate: Boolean;
begin
 Result := ExpandConstant('{param:UPDATE|0}')='1';
end;
function NeedPawn: Boolean;
begin
 Result := not RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\PawnIO');
end;
var RebootDriver: Boolean;
procedure CurStepChanged(Step: TSetupStep);
var Code: Integer;
begin
 if (Step=ssPostInstall) and WizardIsTaskSelected('pawn') and NeedPawn then begin
 if Exec(ExpandConstant('{tmp}\PawnIO_setup.exe'), '-install -silent', '', SW_HIDE, ewWaitUntilTerminated, Code) and ((Code=0) or (Code=3010)) then RebootDriver := Code=3010
 else MsgBox('PawnIO не установлен. WattDesk продолжит работу с доступными датчиками и оценками.',mbInformation,MB_OK);
 end;
end;
function NeedRestart(): Boolean;
begin
 Result := RebootDriver;
end;

