#ifndef AppVersion
  #define AppVersion "1.4.0"
#endif
#ifndef PublishDir
  #define PublishDir "..\artifacts\publish\win-x64"
#endif
#ifndef OutputDir
  #define OutputDir "..\artifacts"
#endif

#define AppName "月语悬浮球"
#define AppPublisher "七月风语"
#define AppExeName "YueYuOrb.exe"

[Setup]
AppId={{CB89B2C1-41C1-47A6-8B73-CF54C6D0D403}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={localappdata}\Programs\YueYuOrb
DefaultGroupName=月语悬浮球
UninstallDisplayIcon={app}\{#AppExeName}
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19044
PrivilegesRequired=lowest
OutputDir={#OutputDir}
OutputBaseFilename=YueYuOrb-{#AppVersion}-win-x64-setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
SetupLogging=yes
Uninstallable=yes
UsePreviousAppDir=yes

[Languages]
Name: "chinesesimp"; MessagesFile: "Languages\ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加任务:"; Flags: unchecked
Name: "clearuserdata"; Description: "卸载时清除本用户月语悬浮球数据"; GroupDescription: "卸载选项:"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; AfterInstall: QueueProgramCompression

[Icons]
Name: "{group}\月语悬浮球"; Filename: "{app}\{#AppExeName}"
Name: "{autodesktop}\月语悬浮球"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "启动月语悬浮球"; Flags: nowait postinstall skipifsilent

[Code]
var
  ProgramFilesToCompress: TArrayOfString;

function GetVolumePathNameW(FileName, VolumePath: String; PathLength: Cardinal): Boolean;
  external 'GetVolumePathNameW@kernel32.dll stdcall';
function GetVolumeInformationW(RootPath, VolumeName: String; VolumeLength: Cardinal;
  var Serial, MaxComponent, Flags: Cardinal; FileSystem: String; FileSystemLength: Cardinal): Boolean;
  external 'GetVolumeInformationW@kernel32.dll stdcall';

procedure QueueProgramCompression;
var
  FileName, Extension: String;
  Index: Integer;
begin
  FileName := ExpandConstant(CurrentFileName);
  Extension := Lowercase(ExtractFileExt(FileName));
  if (Extension <> '.dll') and (Extension <> '.exe') then
    Exit;
  Index := GetArrayLength(ProgramFilesToCompress);
  SetArrayLength(ProgramFilesToCompress, Index + 1);
  ProgramFilesToCompress[Index] := FileName;
end;

function IsInstallVolumeNtfs: Boolean;
var
  VolumePath, VolumeName, FileSystem: String;
  Serial, MaxComponent, Flags: Cardinal;
  Terminator: Integer;
begin
  Result := False;
  SetLength(VolumePath, 32768);
  if not GetVolumePathNameW(ExpandConstant('{app}'), VolumePath, Length(VolumePath)) then
    Exit;
  Terminator := Pos(#0, VolumePath);
  if Terminator > 0 then SetLength(VolumePath, Terminator - 1);
  SetLength(VolumeName, 261);
  SetLength(FileSystem, 32);
  if GetVolumeInformationW(VolumePath, VolumeName, Length(VolumeName), Serial,
      MaxComponent, Flags, FileSystem, Length(FileSystem)) then
  begin
    Terminator := Pos(#0, FileSystem);
    if Terminator > 0 then SetLength(FileSystem, Terminator - 1);
    Result := CompareText(FileSystem, 'NTFS') = 0;
  end;
end;

procedure RunProgramCompression(Parameters: String);
var
  Status: Integer;
begin
  if not Exec(ExpandConstant('{sys}\compact.exe'), '/C /I /Q' + Parameters,
      ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, Status) then
    Log('NTFS compression could not start. Installation remains usable.')
  else if Status <> 0 then
    Log('NTFS compression reported exit code ' + IntToStr(Status));
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Index: Integer;
  Parameters, Argument: String;
begin
  if (CurStep <> ssPostInstall) or (GetArrayLength(ProgramFilesToCompress) = 0) then
    Exit;
  if not IsInstallVolumeNtfs then
  begin
    Log('NTFS compression skipped on the target volume.');
    Exit;
  end;
  Parameters := '';
  for Index := 0 to GetArrayLength(ProgramFilesToCompress) - 1 do
  begin
    Argument := ' "' + ProgramFilesToCompress[Index] + '"';
    if (Length(Parameters) > 0) and (Length(Parameters) + Length(Argument) > 7000) then
    begin
      RunProgramCompression(Parameters);
      Parameters := '';
    end;
    Parameters := Parameters + Argument;
  end;
  if Length(Parameters) > 0 then RunProgramCompression(Parameters);
  SetArrayLength(ProgramFilesToCompress, 0);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: String;
begin
  if (CurUninstallStep = usPostUninstall) and WizardIsTaskSelected('clearuserdata') then
  begin
    DataDir := ExpandConstant('{localappdata}\FloatDesk');
    if DirExists(DataDir) then
      DelTree(DataDir, True, True, True);
  end;
end;
