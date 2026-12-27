; Version and CPU type are passed in by the build (/DMyAppVersion=2.1.0 /DMyArch=arm64).
; Single source for the version: the VERSION file (MAJOR.MINOR.PATCH). MyArch is x64 or arm64.
; Requires Windows 10 1809 (build 17763) or newer. x64 and ARM64 are both built; ARM64 can be switched off.
#ifndef MyAppVersion
  #define MyAppVersion "27.12.1"
#endif
; What people see and what the file is called (27.12-r2). MyAppVersion stays all numbers (27.8.0.2).
#ifndef MyAppLabel
  #define MyAppLabel MyAppVersion
#endif
#ifndef MyArch
  #define MyArch "x64"
#endif
#define MyAppName "VLC Updater"
#define MyAppExe "VLCUpdater.exe"
#define MyAppUrl "https://github.com/strikrx/VLC-Updater"

[Setup]
; Keep this GUID forever: it's how a newer installer recognises (and updates) an older install.
AppId={{B3F1C2A4-7D5E-4A9B-9C21-5E8F0A6D1B77}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppLabel}
AppPublisher=StrikerXR
AppPublisherURL={#MyAppUrl}
AppSupportURL={#MyAppUrl}/issues
AppUpdatesURL={#MyAppUrl}/releases
VersionInfoVersion={#MyAppVersion}
VersionInfoTextVersion={#MyAppVersion}
VersionInfoProductTextVersion={#MyAppVersion}
VersionInfoProductName={#MyAppName}
VersionInfoDescription={#MyAppName} Setup

; Per-user by default (no admin). The user can choose "all users" instead, which asks for admin rights.
DefaultDirName={autopf}\{#MyAppName}
UsePreviousAppDir=yes
; Folder page on first install only. See FolderProblem in [Code] for what's refused.
DisableDirPage=auto
AppendDefaultDirName=yes
DisableProgramGroupPage=yes
DisableReadyPage=no
; Remember the shortcut choices on updates, including silent self-updates
UsePreviousTasks=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
UsePreviousPrivileges=yes
; Per-user cleanup in an all-users uninstall is intentional (see [Code])
UsedUserAreasWarning=no
#if MyArch == "arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#define MyArchLabel "ARM64"
#else
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#define MyArchLabel "64-bit"
#endif
; Windows 10 1809 = build 17763
MinVersion=10.0.17763

; If the updater is open, close it for the user instead of failing
CloseApplications=yes
RestartApplications=no

OutputDir=..\dist
UninstallDisplayName={#MyAppName}
; The -x64/-arm64 suffix is how the in-app self-updater finds the right file in a GitHub Release.
OutputBaseFilename=VLCUpdater-Setup-{#MyAppLabel}-{#MyArch}
SetupIconFile=..\VLCUpdater\Assets\app.ico
UninstallDisplayIcon={app}\{#MyAppExe}
Compression=lzma2/ultra64
SolidCompression=yes

; Native 64-bit Windows 11 wizard that follows the system light/dark setting (needs Inno Setup 7.2+)
#if Ver < 0x07020000
  #error Inno Setup 7.2 or newer is required
#endif
SetupArchitecture=x64
WizardStyle=modern dynamic windows11 hidebevels
WizardBackImageFile=assets\wizard-back-light.png
WizardBackImageFileDynamicDark=assets\wizard-back.png
WizardImageFile=assets\wizard-side.png
WizardImageFileDynamicDark=assets\wizard-side.png
WizardSmallImageFile=assets\wizard-logo.png
WizardSmallImageFileDynamicDark=assets\wizard-logo.png
RedirectionGuard=yes
WizardSizePercent=120,120
ShowLanguageDialog=no
; No setup log: it would leave a "Setup Log ....txt" file in %TEMP% that the uninstaller can't know about.
SetupLogging=no
DisableWelcomePage=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Messages]
WindowsVersionNotSupported=VLC Updater needs Windows 10 version 1809 or newer.%n%nPlease update Windows and run this setup again.
ExitSetupTitle=Cancel setup
ExitSetupMessage=Setup isn't finished yet. Leave now?
WizardSelectTasks=Make it yours
SelectTasksDesc=Choose where you want to find {#MyAppName}.
SelectTasksLabel2=Pick your shortcuts, then select Next.
WizardReady=Ready when you are
ReadyLabel1=Here's what Setup will do.
ReadyLabel2a=Select the button below to start, or Back to change something.
ReadyLabel2b=Select the button below to start.

[Tasks]
Name: "startmenu"; Description: "Add to the Start menu"; GroupDescription: "Shortcuts:"
Name: "desktopicon"; Description: "Add a desktop icon"; GroupDescription: "Shortcuts:"; Flags: unchecked

[InstallDelete]
; Clean update: wipe the old program files first. Settings live in %LOCALAPPDATA%\VLCUpdater
; and VLC's config in %APPDATA%\vlc, so neither is touched by an update.
Type: filesandordirs; Name: "{app}\*"
; Remove a shortcut that was switched off this time
Type: files; Name: "{autoprograms}\{#MyAppName}.lnk"; Tasks: not startmenu
Type: files; Name: "{autodesktop}\{#MyAppName}.lnk"; Tasks: not desktopicon

[UninstallDelete]
; Uninstall removes everything: anything the app created next to itself, plus any Windows crash dumps it caused.
; (Settings, cache, temp files, the scheduled task and registry keys are removed in [Code] below.)
Type: filesandordirs; Name: "{app}"
Type: files; Name: "{localappdata}\CrashDumps\VLCUpdater.exe.*.dmp"

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
; No startup entry and no services. The desktop icon is opt-in. (The optional background check, off by default,
; creates one scheduled task from inside the app, and the uninstaller removes it.)
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"; Tasks: startmenu
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExe}"; Description: "Open {#MyAppName} now"; Flags: nowait postinstall skipifsilent
Filename: "{#MyAppUrl}/releases"; Description: "See what's new (opens your browser)"; Flags: shellexec nowait postinstall skipifsilent unchecked
; Self-update: the running updater starts this setup with /SILENT /relaunch=1 and exits, so bring it back up.
Filename: "{app}\{#MyAppExe}"; Flags: nowait runasoriginaluser; Check: ShouldRelaunch

[Code]
const
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{B3F1C2A4-7D5E-4A9B-9C21-5E8F0A6D1B77}_is1';
  NewVersion = '{#MyAppVersion}';

var
  Mode: Integer;      // 0 = fresh install, 1 = update, 2 = same version (reinstall), 3 = older than installed
  OldVersion: String;
  OptionsPage: TWizardPage;
  ResetCheck: TNewCheckBox;

function ShouldRelaunch(): Boolean;
begin
  Result := ExpandConstant('{param:relaunch|0}') = '1';
end;

function DetectMode(): Integer;
var
  PackedOld, PackedNew: Int64;
begin
  Result := 0;
  OldVersion := '';
  if not RegQueryStringValue(HKA, UninstallKey, 'DisplayVersion', OldVersion) then
    Exit;

  Result := 1;
  if StrToVersion(OldVersion, PackedOld) and StrToVersion(NewVersion, PackedNew) then
  begin
    if ComparePackedVersion(PackedOld, PackedNew) = 0 then
      Result := 2
    else if ComparePackedVersion(PackedOld, PackedNew) > 0 then
      Result := 3;
  end;
end;

const
  Accent = $0088FF;      // VLC orange (BGR)

// Windows 11 task dialog before going back to an older version. Silent installs carry on.
function InitializeSetup(): Boolean;
begin
  Mode := DetectMode();
  Result := True;
  if Mode = 3 then
    Result := SuppressibleTaskDialogMsgBox('Install an older version?',
      'Version ' + OldVersion + ' is installed. This setup contains ' + '{#MyAppLabel}' + '.',
      mbConfirmation, MB_YESNO, ['Install the older version', 'Keep the current version'], 0, IDYES) = IDYES;
end;

// ---------- layout helpers ----------
function AddText(Parent: TWinControl; const Text: String; X, Y, W: Integer): TNewStaticText;
begin
  Result := TNewStaticText.Create(WizardForm);
  Result.Parent := Parent;
  Result.AutoSize := False;
  Result.WordWrap := True;
  Result.Left := X;
  Result.Top := Y;
  Result.Width := W;
  Result.Font.Name := WizardForm.Font.Name;
  Result.Caption := Text;
  Result.AdjustHeight();
end;

// Accent icon + bold title + one line of detail. Returns the Y position for the next row.
function AddFeature(const Glyph, Title, Detail: String; Y: Integer): Integer;
var
  Icon, Head, Body: TNewStaticText;
  X, W: Integer;
begin
  X := WizardForm.WelcomeLabel1.Left;
  W := WizardForm.WelcomeLabel1.Width - ScaleX(34);

  Icon := AddText(WizardForm.WelcomePage, '', X, Y + ScaleY(3), ScaleX(28));
  Icon.Font.Name := 'Segoe MDL2 Assets';   // ships with Windows 10 and 11
  Icon.Font.Size := 14;
  Icon.Font.Color := Accent;
  Icon.Caption := Glyph;
  Icon.AdjustHeight();

  Head := AddText(WizardForm.WelcomePage, '', X + ScaleX(34), Y, W);
  Head.Font.Style := [fsBold];
  Head.Caption := Title;
  Head.AdjustHeight();

  Body := AddText(WizardForm.WelcomePage, Detail, Head.Left, Head.Top + Head.Height + ScaleY(1), W);
  Result := Body.Top + Body.Height + ScaleY(12);
end;

// Shown only when a version is already installed
procedure CreateOptionsPage();
var
  Note: TNewStaticText;
begin
  OptionsPage := CreateCustomPage(wpSelectTasks, 'Your settings',
    'Keep things as they are, or start over.');

  ResetCheck := TNewCheckBox.Create(WizardForm);
  ResetCheck.Parent := OptionsPage.Surface;
  ResetCheck.Width := OptionsPage.SurfaceWidth;
  ResetCheck.Height := ScaleY(22);
  ResetCheck.Caption := 'Reset VLC Updater to its default settings';
  ResetCheck.Checked := False;

  Note := AddText(OptionsPage.Surface,
    'Deletes the updater''s saved settings and cached VLC installers, and turns background checks off. ' +
    'Your VLC settings are not touched. Leave this unticked to keep everything.',
    ScaleX(20), ResetCheck.Top + ResetCheck.Height + ScaleY(6), OptionsPage.SurfaceWidth - ScaleX(20));
end;

procedure InitializeWizard();
var
  V: TWindowsVersion;
  Y: Integer;
begin
  // Segoe UI Variable is the Windows 11 font; Windows 10 keeps the default.
  GetWindowsVersionEx(V);
  if V.Build >= 22000 then
  begin
    WizardForm.Font.Name := 'Segoe UI Variable Text';
    WizardForm.WelcomeLabel1.Font.Name := 'Segoe UI Variable Display';
    WizardForm.WelcomeLabel2.Font.Name := 'Segoe UI Variable Text';
    WizardForm.FinishedHeadingLabel.Font.Name := 'Segoe UI Variable Display';
    WizardForm.PageNameLabel.Font.Name := 'Segoe UI Variable Display';
  end;
  WizardForm.WelcomeLabel1.Font.Size := 22;
  WizardForm.FinishedHeadingLabel.Font.Size := 20;
  WizardForm.PageNameLabel.Font.Color := Accent;

  case Mode of
    0: begin
         WizardForm.WelcomeLabel1.Caption := 'VLC Updater';
         WizardForm.WelcomeLabel2.Caption := 'Keeps your VLC nightly current.';
       end;
    1: begin
         WizardForm.Caption := 'Update {#MyAppName}';
         WizardForm.WelcomeLabel1.Caption := 'Update available';
         WizardForm.WelcomeLabel2.Caption := OldVersion + '  ' + #$2192 + '  ' + '{#MyAppLabel}';
       end;
    2: begin
         WizardForm.Caption := 'Reinstall {#MyAppName}';
         WizardForm.WelcomeLabel1.Caption := 'Reinstall';
         WizardForm.WelcomeLabel2.Caption := 'Version ' + OldVersion + ' is already installed.';
       end;
    3: begin
         WizardForm.Caption := 'Install an older version?';
         WizardForm.WelcomeLabel1.Caption := 'Older version';
         WizardForm.WelcomeLabel2.Caption :=
           'Version ' + OldVersion + ' is installed. This setup contains ' + '{#MyAppLabel}' + '.';
       end;
  end;

  WizardForm.WelcomeLabel1.AdjustHeight();
  WizardForm.WelcomeLabel2.Top :=
    WizardForm.WelcomeLabel1.Top + WizardForm.WelcomeLabel1.Height + ScaleY(6);
  WizardForm.WelcomeLabel2.AdjustHeight();
  Y := WizardForm.WelcomeLabel2.Top + WizardForm.WelcomeLabel2.Height + ScaleY(22);

  if Mode = 0 then
  begin
    if IsAdminInstallMode() then
      Y := AddFeature(#$E716, 'For everyone', 'Installs for all users of this PC.', Y)
    else
      Y := AddFeature(#$E77B, 'Just for you', 'No admin rights needed.', Y);
    Y := AddFeature(#$E72E, 'Your VLC stays yours', 'VLC settings are never touched.', Y);
    Y := AddFeature(#$E895, 'You''re in control', 'Background checks stay off until you turn them on.', Y);
    AddFeature(#$E7F4, 'Made for your PC', 'Built for {#MyArchLabel} Windows.', Y);
  end
  else
  begin
    Y := AddFeature(#$E713, 'Settings kept', 'Your updater preferences carry over.', Y);
    AddFeature(#$E72E, 'VLC untouched', 'Your VLC configuration stays as it is.', Y);
  end;

  CreateOptionsPage();
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  // All-users: the folder is fixed to Program Files, and a reset would hit the admin's profile
  Result := ((PageID = OptionsPage.ID) and ((Mode = 0) or IsAdminInstallMode()))
    or ((PageID = wpSelectDir) and IsAdminInstallMode());
end;

// ---------- folder guard ----------
// Setup and the uninstaller delete everything inside {app}, so only a folder of our own is acceptable.
function Norm(const Path: String): String;
begin
  Result := Lowercase(AddBackslash(ExpandFileName(Path)));
end;

function IsInside(const Dir, Parent: String): Boolean;
begin
  Result := Pos(Norm(Parent), Norm(Dir)) = 1;
end;

function IsSame(const A, B: String): Boolean;
begin
  Result := Norm(A) = Norm(B);
end;

function FolderIsEmpty(const Dir: String): Boolean;
var
  Rec: TFindRec;
begin
  Result := True;
  if FindFirst(AddBackslash(Dir) + '*', Rec) then
  try
    repeat
      if (Rec.Name <> '.') and (Rec.Name <> '..') then
        Result := False;
    until not FindNext(Rec);
  finally
    FindClose(Rec);
  end;
end;

// Returns '' if the folder is safe, otherwise the reason it isn't
function FolderProblem(const Dir: String): String;
var
  Previous, Profile: String;
begin
  Result := '';
  Profile := GetEnv('USERPROFILE');

  if Length(RemoveBackslashUnlessRoot(ExpandFileName(Dir))) <= 3 then
    Result := 'A whole drive can''t be used.'
  else if IsInside(Dir, ExpandConstant('{win}')) or
    IsInside(Dir, ExpandConstant('{localappdata}\VLCUpdater')) or
    IsInside(Dir, ExpandConstant('{userappdata}\vlc')) then
    Result := 'That folder is reserved.'
  else if IsSame(Dir, Profile) or IsSame(Dir, Profile + '\Downloads') or
    IsSame(Dir, ExpandConstant('{userdocs}')) or IsSame(Dir, ExpandConstant('{userdesktop}')) or
    IsSame(Dir, ExpandConstant('{commonpf}')) or IsSame(Dir, ExpandConstant('{commonpf32}')) or
    IsSame(Dir, ExpandConstant('{localappdata}')) or IsSame(Dir, ExpandConstant('{userappdata}')) then
    Result := 'That is a shared or personal folder.'
  // The elevated uninstaller must not sit where ordinary users can replace it
  else if IsAdminInstallMode() and not IsInside(Dir, ExpandConstant('{commonpf}')) then
    Result := 'An all-users install has to be inside Program Files.'
  else
  begin
    // Our default folder and the current install are fine; anything else must be new or empty
    Previous := '';
    RegQueryStringValue(HKA, UninstallKey, 'InstallLocation', Previous);
    if not IsSame(Dir, ExpandConstant('{autopf}\{#MyAppName}')) and
      not ((Previous <> '') and IsSame(Dir, Previous)) and
      not FolderIsEmpty(Dir) then
      Result := 'That folder already has files in it.';
  end;

  if Result <> '' then
    Result := Result + #13#10 + 'Choose a new or empty folder. Setup deletes everything in the install folder.';
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Problem: String;
begin
  Result := True;
  if CurPageID = wpSelectDir then
  begin
    Problem := FolderProblem(WizardDirValue());
    if Problem <> '' then
    begin
      SuppressibleMsgBox(Problem, mbError, MB_OK, IDOK);
      Result := False;
    end;
  end;
end;

// Also covers /DIR= and silent installs. Runs before anything is deleted.
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := FolderProblem(ExpandConstant('{app}'));
end;

function ActionName(): String;
begin
  case Mode of
    1: Result := 'Update';
    2: Result := 'Reinstall';
  else
    Result := 'Install';
  end;
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo,
  MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
begin
  Result := ActionName() + ':' + NewLine + Space + '{#MyAppName} {#MyAppLabel} ({#MyArchLabel})' + NewLine;
  if Mode <> 0 then
  begin
    Result := Result + NewLine + 'Settings:' + NewLine + Space;
    if ResetCheck.Checked then
      Result := Result + 'Reset to defaults' + NewLine
    else
      Result := Result + 'Keep my settings' + NewLine;
  end;
  if MemoTasksInfo <> '' then
    Result := Result + NewLine + MemoTasksInfo + NewLine;
  Result := Result + NewLine + MemoDirInfo;
  if MemoDirInfo = '' then
    Result := Result + 'Install location:' + NewLine + Space + ExpandConstant('{app}');
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  case CurPageID of
    wpWelcome:
      WizardForm.NextButton.Caption := 'Get started';

    wpReady:
      WizardForm.NextButton.Caption := ActionName();

    wpInstalling:
      begin
        if Mode = 0 then
        begin
          WizardForm.PageNameLabel.Caption := 'Installing';
          WizardForm.PageDescriptionLabel.Caption := 'Setting up {#MyAppName} {#MyAppLabel} for you.';
        end
        else
        begin
          WizardForm.PageNameLabel.Caption := 'Updating';
          WizardForm.PageDescriptionLabel.Caption := 'Swapping in {#MyAppName} {#MyAppLabel}.';
        end;
      end;

    wpFinished:
      begin
        if Mode = 0 then
        begin
          WizardForm.FinishedHeadingLabel.Caption := 'You''re all set';
          WizardForm.FinishedLabel.Caption := '{#MyAppName} is installed and ready to go.';
        end
        else
        begin
          WizardForm.FinishedHeadingLabel.Caption := 'All done';
          WizardForm.FinishedLabel.Caption := '{#MyAppName} ' + '{#MyAppLabel}' + ' is ready.';
        end;
      end;
  end;
end;

// ---------- icon cache ----------
// Explorer keeps the old icon in its icon cache. "ie4uinit -show" rebuilds that cache, and the shell change
// notification tells Explorer to redraw. Best effort: if an old icon still shows, restart Explorer or sign out.
const
  SHCNE_ASSOCCHANGED = $08000000;
  SHCNF_FLUSH = $1000;

procedure SHChangeNotify(EventId: Integer; Flags: Integer; Item1: UINT_PTR; Item2: UINT_PTR);
  external 'SHChangeNotify@shell32.dll stdcall';

procedure RefreshIconCache();
var
  Code: Integer;
begin
  Exec(ExpandConstant('{sys}\ie4uinit.exe'), '-show', '', SW_HIDE, ewWaitUntilTerminated, Code);
  SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_FLUSH, 0, 0);
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Code: Integer;
begin
  // Never reset during a silent self-update
  if (CurStep = ssInstall) and (not WizardSilent()) and (Mode <> 0) and ResetCheck.Checked then
  begin
    Exec(ExpandConstant('{sys}\schtasks.exe'), '/Delete /TN "VLCUpdater Background Check" /F', '',
      SW_HIDE, ewWaitUntilTerminated, Code);
    DelTree(ExpandConstant('{localappdata}\VLCUpdater'), True, True, True);
  end;
  if CurStep = ssPostInstall then RefreshIconCache();
end;

// ---------- uninstall: remove every trace ----------
// Names below must match Services/BackgroundCheck.cs. Your VLC settings (%APPDATA%\vlc) are never touched.
const
  BgTaskName = 'VLCUpdater Background Check';
  BgAumid    = 'StrikerXR.VlcUpdater';

procedure RunHidden(const Exe, Params: String);
var
  Code: Integer;
begin
  Exec(Exe, Params, '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

var
  KeepSettings: Boolean;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  // Runs after the user has confirmed the uninstall
  if CurUninstallStep = usUninstall then
  begin
    // Silent uninstalls remove everything
    KeepSettings := SuppressibleTaskDialogMsgBox('Keep your updater settings?',
      'They can be picked up again if you reinstall. Your VLC settings are kept either way.',
      mbConfirmation, MB_YESNO, ['Keep my settings', 'Remove everything'], 0, IDNO) = IDYES;

    // Remove the scheduled task first so nothing restarts the app, then close it so its files can be deleted.
    RunHidden(ExpandConstant('{sys}\schtasks.exe'), '/Delete /TN "' + BgTaskName + '" /F');
    RunHidden(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#MyAppExe}');
  end;

  if CurUninstallStep = usPostUninstall then
  begin
    RefreshIconCache();
    // Saved settings, cached VLC installers, state file
    if not KeepSettings then
      DelTree(ExpandConstant('{localappdata}\VLCUpdater'), True, True, True);
    // Leftover self-update downloads
    DelTree(AddBackslash(GetEnv('TEMP')) + 'VLCUpdater', True, True, True);

    // Notification + click-to-open registration (only exists if background checks were ever turned on)
    RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\AppUserModelId\' + BgAumid);
    RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\vlcupdater');
    RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Notifications\Settings\' + BgAumid);
  end;
end;
