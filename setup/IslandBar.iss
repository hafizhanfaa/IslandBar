; Pemasang IslandBar. Dijalankan lewat buat-setup.bat, hasilnya dist\IslandBar-Setup.exe
#if VER < EncodeVer(6,6,0)
  #error Butuh Inno Setup 6.6 atau lebih baru
#endif
#define Exe AddBackslash(SourcePath) + "..\dist\IslandBar.exe"
#define Versi RemoveFileExt(GetVersionNumbersString(Exe))

[Setup]
; AppId jangan diubah: dipakai Windows untuk mengenali versi yang sudah terpasang
AppId={{7E0B5C1D-3A4F-4C86-9B1E-51A7D2F0C6B3}
AppName=IslandBar
AppVersion={#Versi}
AppVerName=IslandBar {#Versi}
AppPublisher=HFA
AppPublisherURL=https://github.com/hafizhanfaa/IslandBar
AppSupportURL=https://github.com/hafizhanfaa/IslandBar/issues
AppCopyright=Copyright (c) 2026 HFA
VersionInfoVersion={#Versi}
; Dipasang untuk akun ini saja, jadi tidak perlu izin administrator. Foldernya sama dengan install.bat
PrivilegesRequired=lowest
DefaultDirName={localappdata}\IslandBar
DisableDirPage=yes
UsePreviousAppDir=no
DisableProgramGroupPage=yes
DisableWelcomePage=no
DisableReadyPage=yes
ShowLanguageDialog=no
CloseApplications=no
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
Compression=lzma2/max
SolidCompression=yes
OutputDir=..\dist
OutputBaseFilename=IslandBar-Setup
SetupIconFile=..\Assets\icon.ico
UninstallDisplayIcon={app}\IslandBar.exe
UninstallDisplayName=IslandBar
WizardStyle=modern dynamic
WizardImageFile=sisi.png
WizardSmallImageFile=logo.png

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "id"; MessagesFile: "Indonesian.isl"

[Messages]
en.WelcomeLabel1=Install IslandBar
en.WelcomeLabel2=Your music and the weather, right next to the Windows clock.%n%nVersion {#Versi}. Installed for your account only, no administrator access needed.
en.FinishedHeadingLabel=IslandBar is installed
en.FinishedLabelNoIcons=Look for the two pills next to the clock. Settings are in the IslandBar icon in the tray.
en.FinishedLabel=Look for the two pills next to the clock. Settings are in the IslandBar icon in the tray.
id.SetupAppTitle=Pasang
id.SetupWindowTitle=Pasang %1
id.WelcomeLabel1=Pasang IslandBar
id.WelcomeLabel2=Lagu dan cuaca, tepat di sebelah jam Windows.%n%nVersi {#Versi}. Dipasang untuk akun ini saja, tanpa izin administrator.
id.ClickNext=Klik Lanjut untuk meneruskan, atau Batal untuk keluar.
id.ButtonNext=&Lanjut
id.WizardSelectTasks=Pilihan
id.SelectTasksDesc=Atur cara IslandBar berjalan.
id.SelectTasksLabel2=Pilihan ini bisa diubah lagi nanti dari menu IslandBar di dekat jam.
id.WizardInstalling=Memasang
id.InstallingLabel=IslandBar sedang dipasang. Tunggu sebentar.
id.StatusExtractFiles=Menyalin aplikasi...
id.FinishedHeadingLabel=IslandBar sudah terpasang
id.FinishedLabelNoIcons=Lihat dua pil di sebelah jam. Pengaturannya ada di ikon IslandBar di dekat jam.
id.FinishedLabel=Lihat dua pil di sebelah jam. Pengaturannya ada di ikon IslandBar di dekat jam.
id.ClickFinish=Klik Selesai untuk menutup jendela ini.
id.ConfirmUninstall=Hapus %1 beserta pengaturannya dari komputer ini?
id.UninstalledAll=%1 sudah dihapus dari komputer ini.

[CustomMessages]
en.Mulai=Start IslandBar when I sign in to Windows
id.Mulai=Jalankan IslandBar saat masuk ke Windows
en.Buka=Open IslandBar now
id.Buka=Buka IslandBar sekarang

[Tasks]
; Hanya ditanyakan pada pemasangan pertama. Saat memperbarui, pilihan yang sudah diatur di aplikasi tidak diubah
Name: "mulai"; Description: "{cm:Mulai}"; Check: PasangBaru

[Files]
Source: "..\dist\IslandBar.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\IslandBar"; Filename: "{app}\IslandBar.exe"

[Registry]
; Bentuk nilainya sama dengan yang ditulis menu "Mulai bersama Windows" di aplikasi
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "IslandBar"; ValueData: """{app}\IslandBar.exe"""; Tasks: mulai

[Run]
Filename: "{app}\IslandBar.exe"; Description: "{cm:Buka}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; Cuaca terakhir dan catatan galat yang dibuat aplikasi
Type: files; Name: "{app}\weather.json"
Type: files; Name: "{app}\*.log"
Type: dirifempty; Name: "{app}"

[Code]
const
  Jeda = 'Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize';
  Milik = 'Software\IslandBar';

var
  Baru: Boolean;

function PasangBaru: Boolean;
begin
  Result := Baru;
end;

procedure Tutup;
var
  Kode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/im IslandBar.exe /f', '', SW_HIDE, ewWaitUntilTerminated, Kode);
  if Kode = 0 then
    Sleep(700);
end;

function InitializeSetup: Boolean;
begin
  Baru := not FileExists(ExpandConstant('{localappdata}\IslandBar\IslandBar.exe'));
  Result := True;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if (CurPageID = wpSelectTasks) or ((CurPageID = wpWelcome) and not Baru) then
    WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall)
  else if CurPageID = wpFinished then
    WizardForm.NextButton.Caption := SetupMessage(msgButtonFinish)
  else
    WizardForm.NextButton.Caption := SetupMessage(msgButtonNext);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Tutup;
  Result := '';
end;

{ Kembalikan jeda startup Windows bila IslandBar pernah mengubahnya, sama seperti uninstall.bat }
procedure KembalikanJeda;
var
  Lama: String;
  Kini: Cardinal;
begin
  if not RegQueryStringValue(HKEY_CURRENT_USER, Milik, 'StartupDelayPrev', Lama) then
    Exit;
  if not RegQueryDWordValue(HKEY_CURRENT_USER, Jeda, 'StartupDelayInMSec', Kini) then
    Exit;
  if Kini <> 0 then
    Exit;
  if Lama = 'none' then
    RegDeleteValue(HKEY_CURRENT_USER, Jeda, 'StartupDelayInMSec')
  else
    RegWriteDWordValue(HKEY_CURRENT_USER, Jeda, 'StartupDelayInMSec', StrToIntDef(Lama, 0));
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    Tutup;
    KembalikanJeda;
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'IslandBar');
    RegDeleteKeyIncludingSubkeys(HKEY_CURRENT_USER, Milik);
  end;
end;
