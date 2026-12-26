#ifndef AppName
  #define AppName "FlowEncode"
#endif
#ifndef AppDisplayName
  #define AppDisplayName "FlowEncode"
#endif
#ifndef AppPublisher
  #define AppPublisher "frankie1024"
#endif
#ifndef AppPublisherUrl
  #define AppPublisherUrl "https://github.com/frankie1024/FlowEncode"
#endif
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef AppVersionInfo
  #define AppVersionInfo "0.0.0.0"
#endif
#ifndef AppExeName
  #define AppExeName "FlowEncode.exe"
#endif
#ifndef OutputDir
  #define OutputDir "."
#endif
#ifndef OutputBaseName
  #define OutputBaseName "FlowEncode_Setup_v" + AppVersion
#endif
#ifndef SourceDir
  #define SourceDir "."
#endif
#ifndef VisualCppRedistUrl
  #define VisualCppRedistUrl "https://aka.ms/vs/17/release/vc_redist.x64.exe"
#endif
#ifndef WindowsAppRuntimeInstallerUrl
  #define WindowsAppRuntimeInstallerUrl "https://download.microsoft.com/download/5ac018bb-e41f-46bc-a070-1d2b1672caf6/WindowsAppRuntimeInstall-x64.exe"
#endif
#ifndef SetupIconFile
  #define SetupIconFile ""
#endif
#ifndef WizardImageFile
  #define WizardImageFile ""
#endif
#ifndef WizardSmallImageFile
  #define WizardSmallImageFile ""
#endif
#define AppId "{{679B3447-8856-4CA5-99F4-291221F43274}"

[Setup]
AppId={#AppId}
AppName={#AppDisplayName}
AppVersion={#AppVersion}
AppVerName={#AppDisplayName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppPublisherUrl}
AppSupportURL={#AppPublisherUrl}
AppUpdatesURL={#AppPublisherUrl}
DefaultDirName={autopf64}\{#AppName}
UsePreviousAppDir=yes
DefaultGroupName={#AppDisplayName}
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
WizardImageFile={#WizardImageFile}
WizardSmallImageFile={#WizardSmallImageFile}
SetupIconFile={#SetupIconFile}
UninstallDisplayIcon={app}\{#AppExeName}
OutputDir={#OutputDir}
OutputBaseFilename={#OutputBaseName}
VersionInfoCompany={#AppPublisher}
VersionInfoDescription={#AppDisplayName} Setup
VersionInfoProductName={#AppDisplayName}
VersionInfoProductTextVersion={#AppVersion}
CloseApplications=yes
RestartApplications=no
ChangesAssociations=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: "\mcp\*"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppDisplayName}"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"
Name: "{autodesktop}\{#AppDisplayName}"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchProgram,{#AppDisplayName}}"; Flags: nowait postinstall skipifsilent; Check: ShouldLaunchApplication

[Code]
const
  PrerequisiteCount = 2;
  PrerequisiteVisualCpp = 0;
  PrerequisiteWindowsAppRuntime = 1;

  PrerequisiteStateInstalled = 0;
  PrerequisiteStateMissing = 1;
  PrerequisiteStateUnknown = 2;

  PrerequisiteActionInstall = 0;
  PrerequisiteActionSkip = 1;

  VisualCppRedistUrl = '{#VisualCppRedistUrl}';
  VisualCppRedistName = 'vc_redist.x64.exe';
  WindowsAppRuntimeInstallerUrl = '{#WindowsAppRuntimeInstallerUrl}';
  WindowsAppRuntimeInstallerName = 'WindowsAppRuntimeInstall-x64.exe';

var
  PrerequisitePage: TInputOptionWizardPage;
  DownloadPage: TDownloadWizardPage;
  InstallProgressPage: TOutputMarqueeProgressWizardPage;
  PrerequisiteStates: array[0..PrerequisiteCount - 1] of Integer;
  PrerequisiteVersions: array[0..PrerequisiteCount - 1] of string;
  AllowApplicationLaunch: Boolean;

procedure RemoveLegacyVapourSynthRegistrationForRoot(const RootKey: Integer);
var
  CurrentProgId: string;
  TemplatePath: string;
begin
  { Only clean FlowEncode's own legacy .vpy association; never touch VSScope or other editors. }
  if RegQueryStringValue(RootKey, 'Software\Classes\.vpy', '', CurrentProgId) and
     (CompareText(CurrentProgId, 'FlowEncode.VapourSynthScript') = 0) then
    RegDeleteValue(RootKey, 'Software\Classes\.vpy', '');

  RegDeleteValue(RootKey, 'Software\Classes\.vpy\OpenWithProgids', 'FlowEncode.VapourSynthScript');

  if RegQueryStringValue(RootKey, 'Software\Classes\.vpy\ShellNew', 'FileName', TemplatePath) and
     (Pos('vapoursynthscript.vpy', Lowercase(TemplatePath)) > 0) and
     (Pos('flowencode', Lowercase(TemplatePath)) > 0) then
    RegDeleteKeyIncludingSubkeys(RootKey, 'Software\Classes\.vpy\ShellNew');

  RegDeleteKeyIncludingSubkeys(RootKey, 'Software\Classes\FlowEncode.VapourSynthScript');
  RegDeleteKeyIncludingSubkeys(RootKey, 'Software\Classes\Applications\FlowEncode.exe');
end;

procedure RemoveLegacyShellNewRegistration();
var
  TemplatePath: string;
  MenuText: string;
  HasLegacyShellNewRegistration: Boolean;
begin
  HasLegacyShellNewRegistration :=
    RegQueryStringValue(HKCU, 'Software\Classes\.vpy\ShellNew', 'FileName', TemplatePath) and
    (Pos('\flowencode\data\templates\vapoursynthscript.vpy', Lowercase(TemplatePath)) > 0);

  if HasLegacyShellNewRegistration then
    RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\.vpy\ShellNew');

  if HasLegacyShellNewRegistration and
     RegQueryStringValue(HKCU, 'Software\Classes\VapourSynthScript', '', MenuText) and
     ((MenuText = 'VapourSynth Script') or (MenuText = 'VapourSynth 视频脚本')) then
    RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\VapourSynthScript');

  RemoveLegacyVapourSynthRegistrationForRoot(HKLM);
  RemoveLegacyVapourSynthRegistrationForRoot(HKCU);
end;

function IsPlainDirectory(const Path: String): Boolean;
var
  Entry: TFindRec;
begin
  Result := False;
  if FindFirst(Path, Entry) then
  begin
    { Do not follow a junction or directory symlink when cleaning an old installation. }
    Result := ((Entry.Attributes and $10) <> 0) and ((Entry.Attributes and $400) = 0);
    FindClose(Entry);
  end;
end;

procedure RemoveLegacyBridge();
var
  Root, Assets, Editor, Python, Manifest, Name: String;
  Content: AnsiString;
  Entry: TFindRec;
begin
  Root := ExpandConstant('{app}\mcp');
  if not IsPlainDirectory(Root) then Exit;

  { Only remove dependencies shipped with this installation. Never recurse into user files. }
  if LoadStringFromFile(Root + '\FlowEncode.Mcp.deps.json', Content) then
  begin
    Manifest := String(Content);
    if Pos('"FlowEncode.Mcp/', Manifest) > 0 then
    begin
      if FindFirst(Root + '\*.dll', Entry) then
      begin
        repeat
          Name := Entry.Name;
          if (Pos('"' + Name + '":', Manifest) > 0) or (Pos('/' + Name + '":', Manifest) > 0) then
            DeleteFile(Root + '\' + Name);
        until not FindNext(Entry);
        FindClose(Entry);
      end;
      if Pos('"createdump.exe":', Manifest) > 0 then DeleteFile(Root + '\createdump.exe');
      DeleteFile(Root + '\FlowEncode.Application.pdb');
      DeleteFile(Root + '\FlowEncode.Domain.pdb');
      DeleteFile(Root + '\FlowEncode.Infrastructure.pdb');
      Assets := Root + '\Assets';
      Editor := Assets + '\VapourSynthEditor';
      Python := Editor + '\python';
      if IsPlainDirectory(Assets) and IsPlainDirectory(Editor) and IsPlainDirectory(Python) then
      begin
        DeleteFile(Python + '\comparison_sampling.py');
        DeleteFile(Python + '\diagnose_script.py');
        DeleteFile(Python + '\introspect_runtime.py');
        DeleteFile(Python + '\preview_host.py');
        DeleteFile(Python + '\repair_analysis.py');
        DeleteFile(Python + '\repair_scan.py');
        DeleteFile(Python + '\video_source_loader.py');
        RemoveDir(Python);
        RemoveDir(Editor);
        RemoveDir(Assets);
      end;
    end;
  end;
  DeleteFile(Root + '\FlowEncode.Mcp.exe');
  DeleteFile(Root + '\FlowEncode.Mcp.dll');
  DeleteFile(Root + '\FlowEncode.Mcp.pdb');
  DeleteFile(Root + '\FlowEncode.Mcp.runtimeconfig.json');
  DeleteFile(Root + '\FlowEncode.Mcp.deps.json');
  RemoveDir(Root);
end;

procedure RemoveLegacyEditorFiles();
var
  EditorDir: string;
begin
  EditorDir := ExpandConstant('{app}\Assets\VapourSynthEditor');
  if IsPlainDirectory(EditorDir) then
    DelTree(EditorDir, True, True, True);

  DeleteFile(ExpandConstant('{app}\Microsoft.Web.WebView2.Core.dll'));
  DeleteFile(ExpandConstant('{app}\Microsoft.Web.WebView2.WinForms.dll'));
  DeleteFile(ExpandConstant('{app}\Microsoft.Web.WebView2.Wpf.dll'));
  DeleteFile(ExpandConstant('{app}\WebView2Loader.dll'));
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then
  begin
    RemoveLegacyShellNewRegistration();
    RemoveLegacyBridge();
    RemoveLegacyEditorFiles();
  end;
end;

function GetPrerequisiteName(const Index: Integer): string;
begin
  case Index of
    PrerequisiteVisualCpp:
      Result := 'Microsoft Visual C++ Redistributable x64';
    PrerequisiteWindowsAppRuntime:
      Result := 'Windows App Runtime 2.7.2 x64';
  else
    Result := 'Unknown prerequisite';
  end;
end;

function GetPrerequisiteDescription(const Index: Integer): string;
begin
  case Index of
    PrerequisiteVisualCpp:
      Result := 'Required for the WinUI desktop app runtime.';
    PrerequisiteWindowsAppRuntime:
      Result := 'Required for the unpackaged Windows App SDK host.';
  else
    Result := '';
  end;
end;

function IsLaunchCriticalPrerequisite(const Index: Integer): Boolean;
begin
  Result :=
    (Index = PrerequisiteVisualCpp) or
    (Index = PrerequisiteWindowsAppRuntime);
end;

function GetPrerequisiteImpactText(const Index: Integer): string;
begin
  if IsLaunchCriticalPrerequisite(Index) then
    Result := 'FlowEncode may not start without it.'
  else
    Result := 'Related features may not work without it.';
end;

function GetPrerequisiteInstallerName(const Index: Integer): string;
begin
  case Index of
    PrerequisiteVisualCpp:
      Result := VisualCppRedistName;
    PrerequisiteWindowsAppRuntime:
      Result := WindowsAppRuntimeInstallerName;
  else
    Result := '';
  end;
end;

function GetPrerequisiteDownloadUrl(const Index: Integer): string;
begin
  case Index of
    PrerequisiteVisualCpp:
      Result := VisualCppRedistUrl;
    PrerequisiteWindowsAppRuntime:
      Result := WindowsAppRuntimeInstallerUrl;
  else
    Result := '';
  end;
end;

function GetPrerequisiteInstallParameters(const Index: Integer): string;
begin
  case Index of
    PrerequisiteVisualCpp:
      Result := '/install /passive /norestart';
    PrerequisiteWindowsAppRuntime:
      Result := '';
  else
    Result := '';
  end;
end;

function GetPrerequisiteRetryMessage(const Index: Integer; const Detail: string): string;
begin
  Result :=
    GetPrerequisiteName(Index) + ' did not finish installing.' + #13#10#13#10 +
    GetPrerequisiteImpactText(Index);

  if Trim(Detail) <> '' then
  begin
    Result := Result + #13#10#13#10 + 'Details:' + #13#10 + Detail;
  end;

  Result := Result + #13#10#13#10 + 'Retry installation, skip it, or cancel Setup?';
end;

function GetPowerShellPath(): string;
begin
  Result := ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe');
end;

function JoinCapturedOutput(const Lines: TArrayOfString): string;
var
  Index: Integer;
begin
  Result := '';
  for Index := 0 to GetArrayLength(Lines) - 1 do
  begin
    if Result <> '' then
      Result := Result + #13#10;
    Result := Result + Trim(Lines[Index]);
  end;
end;

function ExecutePowerShellScriptAndCapture(
  const ScriptBody: string;
  var ResultCode: Integer;
  var StdOutText: string;
  var StdErrText: string): Boolean;
var
  ScriptPath: string;
  Output: TExecOutput;
  ScriptLines: TArrayOfString;
begin
  ResultCode := -1;
  StdOutText := '';
  StdErrText := '';

  ScriptPath := ExpandConstant('{tmp}\flowencode_prereq_check.ps1');
  SetArrayLength(ScriptLines, 1);
  ScriptLines[0] := ScriptBody;
  SaveStringsToUTF8File(ScriptPath, ScriptLines, False);

  try
    Result := ExecAndCaptureOutput(
      GetPowerShellPath(),
      '-NoProfile -ExecutionPolicy Bypass -File ' + AddQuotes(ScriptPath),
      '',
      SW_HIDE,
      ewWaitUntilTerminated,
      ResultCode,
      Output);
  except
    StdErrText := GetExceptionMessage;
    Log('PowerShell detection failed to launch: ' + StdErrText);
    Result := False;
    exit;
  end;

  StdOutText := Trim(JoinCapturedOutput(Output.StdOut));
  StdErrText := Trim(JoinCapturedOutput(Output.StdErr));
end;

function VerifyMicrosoftSignedInstaller(const InstallerPath: string; var FailureDetail: string): Boolean;
var
  ResultCode: Integer;
  StdOutText: string;
  StdErrText: string;
  ScriptBody: string;
begin
  FailureDetail := '';
  ScriptBody :=
    '$path = @''' + #13#10 +
    InstallerPath + #13#10 +
    '''@' + #13#10 +
    '$signature = Get-AuthenticodeSignature -LiteralPath $path' + #13#10 +
    'if ($null -eq $signature) { Write-Error ''The file does not have an Authenticode signature.''; exit 1 }' + #13#10 +
    'if ($signature.Status -ne ''Valid'') { Write-Error (''Signature status: '' + $signature.Status + ''. '' + $signature.StatusMessage); exit 1 }' + #13#10 +
    '$certificate = $signature.SignerCertificate' + #13#10 +
    'if ($null -eq $certificate) { Write-Error ''The file does not have a signer certificate.''; exit 1 }' + #13#10 +
    '$subject = $certificate.Subject' + #13#10 +
    'if (($subject -notlike ''*O=Microsoft Corporation*'') -and ($subject -notlike ''*CN=Microsoft Corporation*'')) { Write-Error (''Unexpected signer: '' + $subject); exit 1 }' + #13#10 +
    'Write-Output (''Verified signer: '' + $subject)';

  if not ExecutePowerShellScriptAndCapture(ScriptBody, ResultCode, StdOutText, StdErrText) then
  begin
    FailureDetail := 'Signature verification could not be started.';
    if StdErrText <> '' then
      FailureDetail := FailureDetail + ' ' + StdErrText;
    Result := False;
    exit;
  end;

  if ResultCode <> 0 then
  begin
    FailureDetail := 'Signature verification failed.';
    if StdErrText <> '' then
      FailureDetail := FailureDetail + ' ' + StdErrText
    else if StdOutText <> '' then
      FailureDetail := FailureDetail + ' ' + StdOutText;
    Result := False;
    exit;
  end;

  if StdOutText <> '' then
    Log(StdOutText);
  Result := True;
end;

function TryDetectWindowsAppRuntimeVersion(var VersionText: string; var FailureDetail: string): Boolean;
var
  ResultCode: Integer;
  StdOutText: string;
  StdErrText: string;
  ScriptBody: string;
begin
  VersionText := '';
  FailureDetail := '';

  ScriptBody :=
    '$ErrorActionPreference = ''Stop''' + #13#10 +
    '$pkg = Get-AppxPackage Microsoft.WindowsAppRuntime.2 | Where-Object { $_.Architecture -eq ''X64'' -and [version]$_.Version -ge [version]''2.7.2.0'' } | Sort-Object { [version]$_.Version } -Descending | Select-Object -First 1' + #13#10 +
    'if ($null -ne $pkg) { [Console]::Out.WriteLine($pkg.Version.ToString()) }';

  if not ExecutePowerShellScriptAndCapture(ScriptBody, ResultCode, StdOutText, StdErrText) then
  begin
    FailureDetail := StdErrText;
    Result := False;
    exit;
  end;

  if ResultCode <> 0 then
  begin
    FailureDetail := StdErrText;
    if FailureDetail = '' then
      FailureDetail := 'PowerShell exited with code ' + IntToStr(ResultCode) + '.';
    Result := False;
    exit;
  end;

  VersionText := Trim(StdOutText);
  Result := True;
end;

procedure DetectVisualCppPrerequisite;
var
  InstalledFlag: Cardinal;
  VersionText: string;
  KeyPath: string;
begin
  KeyPath := 'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\X64';
  InstalledFlag := 0;
  VersionText := '';

  if RegQueryDWordValue(HKLM, KeyPath, 'Installed', InstalledFlag)
    and (InstalledFlag <> 0)
    and RegQueryStringValue(HKLM, KeyPath, 'Version', VersionText)
    and (Trim(VersionText) <> '') then
  begin
    PrerequisiteStates[PrerequisiteVisualCpp] := PrerequisiteStateInstalled;
    PrerequisiteVersions[PrerequisiteVisualCpp] := Trim(VersionText);
    Log('Detected Visual C++ Redistributable x64: ' + PrerequisiteVersions[PrerequisiteVisualCpp]);
  end
  else
  begin
    PrerequisiteStates[PrerequisiteVisualCpp] := PrerequisiteStateMissing;
    PrerequisiteVersions[PrerequisiteVisualCpp] := '';
    Log('Visual C++ Redistributable x64 was not detected.');
  end;
end;

procedure DetectWindowsAppRuntimePrerequisite;
var
  VersionText: string;
  FailureDetail: string;
begin
  if TryDetectWindowsAppRuntimeVersion(VersionText, FailureDetail) then
  begin
    if VersionText <> '' then
    begin
      PrerequisiteStates[PrerequisiteWindowsAppRuntime] := PrerequisiteStateInstalled;
      PrerequisiteVersions[PrerequisiteWindowsAppRuntime] := VersionText;
      Log('Detected Windows App Runtime 2.7.2 x64: ' + VersionText);
    end
    else
    begin
      PrerequisiteStates[PrerequisiteWindowsAppRuntime] := PrerequisiteStateMissing;
      PrerequisiteVersions[PrerequisiteWindowsAppRuntime] := '';
      Log('Windows App Runtime 2.7.2 x64 was not detected.');
    end;
  end
  else
  begin
    PrerequisiteStates[PrerequisiteWindowsAppRuntime] := PrerequisiteStateUnknown;
    PrerequisiteVersions[PrerequisiteWindowsAppRuntime] := '';
    if FailureDetail <> '' then
      Log('Windows App Runtime 2.7.2 x64 detection failed: ' + FailureDetail)
    else
      Log('Windows App Runtime 2.7.2 x64 detection failed.');
  end;
end;

procedure DetectSinglePrerequisite(const Index: Integer);
begin
  case Index of
    PrerequisiteVisualCpp:
      DetectVisualCppPrerequisite;
    PrerequisiteWindowsAppRuntime:
      DetectWindowsAppRuntimePrerequisite;
  end;
end;

procedure DetectPrerequisites;
begin
  DetectSinglePrerequisite(PrerequisiteVisualCpp);
  DetectSinglePrerequisite(PrerequisiteWindowsAppRuntime);
  AllowApplicationLaunch :=
    (PrerequisiteStates[PrerequisiteVisualCpp] = PrerequisiteStateInstalled) and
    (PrerequisiteStates[PrerequisiteWindowsAppRuntime] = PrerequisiteStateInstalled);
end;

function BuildPrerequisiteStatusLine(const Index: Integer): string;
begin
  case PrerequisiteStates[Index] of
    PrerequisiteStateInstalled:
      begin
        Result := '- ' + GetPrerequisiteName(Index) + ': installed';
        if Trim(PrerequisiteVersions[Index]) <> '' then
          Result := Result + ' (' + Trim(PrerequisiteVersions[Index]) + ')';
      end;
    PrerequisiteStateMissing:
      Result := '- ' + GetPrerequisiteName(Index) + ': missing';
  else
    Result := '- ' + GetPrerequisiteName(Index) + ': detection failed';
  end;

  Result := Result + #13#10 + '  ' + GetPrerequisiteDescription(Index) + ' ' + GetPrerequisiteImpactText(Index);
end;

function BuildPrerequisiteSummaryText(): string;
begin
  Result :=
    'Setup checked the Windows runtime components used by FlowEncode.' + #13#10#13#10 +
    BuildPrerequisiteStatusLine(PrerequisiteVisualCpp) + #13#10#13#10 +
    BuildPrerequisiteStatusLine(PrerequisiteWindowsAppRuntime) + #13#10#13#10 +
    'Choose how Setup should continue:' + #13#10 +
    '- Install missing prerequisites now: recommended.' + #13#10 +
    '- Skip prerequisite installation: Setup will continue, but the app may not start or some features may be unavailable.' + #13#10#13#10 +
    'Setup never reinstalls a prerequisite that was already detected.';
end;

function GetPendingPrerequisiteCount(): Integer;
var
  Index: Integer;
begin
  Result := 0;
  for Index := 0 to PrerequisiteCount - 1 do
  begin
    if PrerequisiteStates[Index] <> PrerequisiteStateInstalled then
      Result := Result + 1;
  end;
end;

function HasConfirmedMissingPrerequisites(): Boolean;
var
  Index: Integer;
begin
  Result := False;
  for Index := 0 to PrerequisiteCount - 1 do
  begin
    if PrerequisiteStates[Index] = PrerequisiteStateMissing then
    begin
      Result := True;
      exit;
    end;
  end;
end;

function HasRemainingCriticalPrerequisites(): Boolean;
var
  Index: Integer;
begin
  Result := False;
  for Index := 0 to PrerequisiteCount - 1 do
  begin
    if IsLaunchCriticalPrerequisite(Index)
      and (PrerequisiteStates[Index] <> PrerequisiteStateInstalled) then
    begin
      Result := True;
      exit;
    end;
  end;
end;

function BuildContinueWarningMessage(): string;
begin
  Result := 'Some prerequisites are still unavailable.' + #13#10#13#10;

  if HasRemainingCriticalPrerequisites() then
    Result := Result + 'FlowEncode may not start until the launch-critical runtimes are installed.'
  else
    Result := Result + 'FlowEncode can still be installed, but some features may remain unavailable.';

  Result := Result + #13#10#13#10 + 'Continue with the main installation anyway?';
end;

procedure RefreshPrerequisitePageContent;
begin
  if Assigned(PrerequisitePage) then
    PrerequisitePage.SubCaptionLabel.Caption := BuildPrerequisiteSummaryText();
end;

function DownloadPrerequisiteInstaller(const Index: Integer; var InstallerPath: string; var FailureDetail: string): Boolean;
var
  Url: string;
  BaseName: string;
begin
  InstallerPath := '';
  FailureDetail := '';

  Url := GetPrerequisiteDownloadUrl(Index);
  BaseName := GetPrerequisiteInstallerName(Index);
  InstallerPath := ExpandConstant('{tmp}\') + BaseName;

  if Url = '' then
  begin
    FailureDetail := 'No download URL is configured for this prerequisite.';
    Result := False;
    exit;
  end;

  try
    DownloadPage.Clear;
    DownloadPage.SetText(
      'Downloading ' + GetPrerequisiteName(Index),
      'Setup is downloading the Microsoft installer required for this prerequisite.');
    DownloadPage.Add(Url, BaseName, '');
    DownloadPage.Show;
    try
      DownloadPage.Download;
    finally
      DownloadPage.Hide;
    end;
  except
    FailureDetail := GetExceptionMessage;
    Result := False;
    exit;
  end;

  Result := FileExists(InstallerPath);
  if not Result then
  begin
    FailureDetail := 'The prerequisite installer download did not produce a file.';
    exit;
  end;

  Result := VerifyMicrosoftSignedInstaller(InstallerPath, FailureDetail);
end;

function IsPrerequisiteInstallerSuccessCode(const ResultCode: Integer): Boolean;
begin
  Result := (ResultCode = 0) or (ResultCode = 3010) or (ResultCode = 1641);
end;

function IsPrerequisiteInstallerRebootSuccessCode(const ResultCode: Integer): Boolean;
begin
  Result := (ResultCode = 3010) or (ResultCode = 1641);
end;

function LaunchPrerequisiteInstaller(
  const Index: Integer;
  const InstallerPath: string;
  var FailureDetail: string;
  var RebootRequired: Boolean): Boolean;
var
  ResultCode: Integer;
begin
  FailureDetail := '';
  RebootRequired := False;
  InstallProgressPage.SetText(
    'Installing ' + GetPrerequisiteName(Index),
    'A Microsoft installer window may appear. Finish that installation to continue with FlowEncode Setup.');

  InstallProgressPage.Show;
  try
    Result := Exec(
      InstallerPath,
      GetPrerequisiteInstallParameters(Index),
      '',
      SW_SHOWNORMAL,
      ewWaitUntilTerminated,
      ResultCode);
  finally
    InstallProgressPage.Hide;
  end;

  if not Result then
  begin
    FailureDetail := 'Setup could not launch the prerequisite installer.';
    exit;
  end;

  Log(GetPrerequisiteName(Index) + ' installer exit code: ' + IntToStr(ResultCode));
  RebootRequired := IsPrerequisiteInstallerRebootSuccessCode(ResultCode);

  if not IsPrerequisiteInstallerSuccessCode(ResultCode) then
  begin
    DetectSinglePrerequisite(Index);
    if PrerequisiteStates[Index] = PrerequisiteStateInstalled then
    begin
      Log(GetPrerequisiteName(Index) + ' was detected after installer exit code ' + IntToStr(ResultCode) + '.');
      Result := True;
      exit;
    end;

    FailureDetail := 'The prerequisite installer exited with code ' + IntToStr(ResultCode) + '.';
    Result := False;
  end;
end;

function WaitForPrerequisiteInstallation(const Index: Integer): Boolean;
var
  Attempt: Integer;
begin
  for Attempt := 0 to 29 do
  begin
    DetectSinglePrerequisite(Index);
    if PrerequisiteStates[Index] = PrerequisiteStateInstalled then
    begin
      Result := True;
      exit;
    end;

    Sleep(1000);
  end;

  Result := False;
end;

function PromptForPrerequisiteRetry(const Index: Integer; const Detail: string): Integer;
begin
  Result := MsgBox(
    GetPrerequisiteRetryMessage(Index, Detail),
    mbError,
    MB_ABORTRETRYIGNORE);
end;

function InstallSinglePrerequisite(const Index: Integer): Boolean;
var
  InstallerPath: string;
  FailureDetail: string;
  RebootRequired: Boolean;
  RetryChoice: Integer;
begin
  while True do
  begin
    if not DownloadPrerequisiteInstaller(Index, InstallerPath, FailureDetail) then
    begin
      RetryChoice := PromptForPrerequisiteRetry(Index, FailureDetail);
      if RetryChoice = IDRETRY then
        continue;
      Result := RetryChoice = IDIGNORE;
      exit;
    end;

    if LaunchPrerequisiteInstaller(Index, InstallerPath, FailureDetail, RebootRequired) then
    begin
      if WaitForPrerequisiteInstallation(Index) then
      begin
        Result := True;
        exit;
      end;

      if RebootRequired then
      begin
        Log(GetPrerequisiteName(Index) + ' installer requested a restart. Continuing setup.');
        Result := True;
        exit;
      end;

      FailureDetail := 'Setup could not verify that the prerequisite was installed.';
    end;

    DetectSinglePrerequisite(Index);
    RetryChoice := PromptForPrerequisiteRetry(Index, FailureDetail);
    if RetryChoice = IDRETRY then
      continue;

    Result := RetryChoice = IDIGNORE;
    exit;
  end;
end;

function InstallMissingPrerequisites(): Boolean;
var
  Index: Integer;
begin
  Result := False;

  for Index := 0 to PrerequisiteCount - 1 do
  begin
    if PrerequisiteStates[Index] <> PrerequisiteStateMissing then
      continue;

    if not InstallSinglePrerequisite(Index) then
      exit;
  end;

  DetectPrerequisites;
  Result := True;
end;

function ConfirmContinueWithoutPrerequisites(): Boolean;
begin
  Result := MsgBox(
    BuildContinueWarningMessage(),
    mbConfirmation,
    MB_YESNO) = IDYES;
end;

function HandlePrerequisitePageAdvance(): Boolean;
begin
  DetectPrerequisites;
  RefreshPrerequisitePageContent;

  if GetPendingPrerequisiteCount() = 0 then
  begin
    Result := True;
    exit;
  end;

  if PrerequisitePage.SelectedValueIndex = PrerequisiteActionSkip then
  begin
    Result := ConfirmContinueWithoutPrerequisites();
    exit;
  end;

  if not HasConfirmedMissingPrerequisites() then
  begin
    Result := ConfirmContinueWithoutPrerequisites();
    exit;
  end;

  if not InstallMissingPrerequisites() then
  begin
    Result := False;
    exit;
  end;

  RefreshPrerequisitePageContent;

  if GetPendingPrerequisiteCount() = 0 then
  begin
    Result := True;
    exit;
  end;

  Result := ConfirmContinueWithoutPrerequisites();
end;

procedure InitializePrerequisitePage;
begin
  PrerequisitePage := CreateInputOptionPage(
    wpWelcome,
    'Runtime Prerequisites',
    'Review the Windows components used by FlowEncode before the main files are installed.',
    '',
    True,
    False);
  PrerequisitePage.Add('Install missing prerequisites now (Recommended)');
  PrerequisitePage.Add('Skip prerequisite installation and continue');
  PrerequisitePage.SelectedValueIndex := PrerequisiteActionInstall;
  RefreshPrerequisitePageContent;
end;

procedure InitializeWizard;
begin
  DetectPrerequisites;
  InitializePrerequisitePage;
  DownloadPage := CreateDownloadPage(
    'Downloading prerequisites',
    'Setup is downloading the Microsoft prerequisite installer.',
    nil);
  DownloadPage.ShowBaseNameInsteadOfUrl := True;
  InstallProgressPage := CreateOutputMarqueeProgressPage(
    'Installing prerequisites',
    'Setup is waiting for the Microsoft prerequisite installer to finish.');
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := False;

  if Assigned(PrerequisitePage) and (PageID = PrerequisitePage.ID) then
    Result := WizardSilent or (GetPendingPrerequisiteCount() = 0);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;

  if Assigned(PrerequisitePage) and (CurPageID = PrerequisitePage.ID) then
    Result := HandlePrerequisitePageAdvance();
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if Assigned(PrerequisitePage) and (CurPageID = PrerequisitePage.ID) then
  begin
    DetectPrerequisites;
    RefreshPrerequisitePageContent;
  end;
end;

function ShouldLaunchApplication: Boolean;
begin
  Result := AllowApplicationLaunch;
end;
