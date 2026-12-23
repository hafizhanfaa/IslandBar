; Pemasang IslandBar. Dijalankan lewat buat-setup.bat, hasilnya dist\IslandBar-Setup.exe
#if VER < EncodeVer(6,7,0)
  #error Butuh Inno Setup 6.7 atau lebih baru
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
; Satu halaman sederhana yang disusun di [Code]. Warnanya netral, gelap atau terang mengikuti Windows
WizardStyle=modern dynamic windows11 hidebevels
WizardBackColor=#f6f6f6
WizardBackColorDynamicDark=#181818
WizardImageFile=
WizardSmallImageFile=logo.png
WizardSmallImageBackColor=none
WizardSmallImageBackColorDynamicDark=none

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "id"; MessagesFile: "Indonesian.isl"

[Messages]
id.SetupAppTitle=Pasang
id.SetupWindowTitle=Pasang %1
id.ConfirmUninstall=Hapus %1 beserta pengaturannya dari komputer ini?
id.UninstalledAll=%1 sudah dihapus dari komputer ini.

[CustomMessages]
en.JudulPasang=Install IslandBar
id.JudulPasang=Pasang IslandBar
en.JudulPerbarui=Update IslandBar
id.JudulPerbarui=Perbarui IslandBar
en.Versi=Version {#Versi}
id.Versi=Versi {#Versi}
en.KeVersi=Update to version {#Versi}
id.KeVersi=Perbarui ke versi {#Versi}
en.Tersimpan=Your settings are kept.
id.Tersimpan=Pengaturanmu tetap tersimpan.
en.Mulai=Start when I sign in to Windows
id.Mulai=Jalankan saat masuk ke Windows
en.Setuju=I agree to the license and privacy policy
id.Setuju=Saya menyetujui lisensi dan kebijakan privasi
en.Baca=Read the <a id="lisensi">license</a> and <a id="privasi">privacy policy</a>
id.Baca=Baca <a id="lisensi">lisensi</a> dan <a id="privasi">kebijakan privasi</a>
en.BacaPolos=Read the license and privacy policy
id.BacaPolos=Baca lisensi dan kebijakan privasi
en.Pasang=&Install
id.Pasang=&Pasang
en.Perbarui=&Update
id.Perbarui=&Perbarui
en.Memasang=Installing
id.Memasang=Memasang
en.Memperbarui=Updating
id.Memperbarui=Memperbarui
en.Terpasang=Installed. Look for the two pills next to the clock.
id.Terpasang=Sudah terpasang. Lihat dua pil di sebelah jam.
en.Buka=Open IslandBar now
id.Buka=Buka IslandBar sekarang
en.Selesai=&Finish
id.Selesai=&Selesai

[Files]
Source: "..\dist\IslandBar.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\IslandBar"; Filename: "{app}\IslandBar.exe"

[Registry]
; Bentuk nilainya sama dengan yang ditulis menu "Mulai bersama Windows" di aplikasi.
; Hanya pada pemasangan pertama. Saat memperbarui, pilihan yang sudah diatur di aplikasi tidak diubah
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "IslandBar"; ValueData: """{app}\IslandBar.exe"""; Check: PakaiMulai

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
  Halaman = 'https://github.com/hafizhanfaa/IslandBar/blob/main/';

var
  Baru: Boolean;
  Keterangan, Status, Persen, Tersimpan: TNewStaticText;
  KotakMulai, KotakSetuju, KotakBuka: TNewCheckBox;
  Tautan: TNewLinkLabel;
  Jalur, Isi: TBitmapImage;

function PakaiMulai: Boolean;
begin
  Result := Baru and KotakMulai.Checked;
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

{ Piksel pada skala layar 100%, disesuaikan dengan skala layar yang dipakai }
function Px(N: Integer): Integer;
begin
  Result := MulDiv(N, WizardForm.Font.PixelsPerInch, 96);
end;

function BuatTeks(const Isinya: String; X, Y, W, H: Integer; Rata: TAlignment; Redup: Boolean): TNewStaticText;
begin
  Result := TNewStaticText.Create(WizardForm);
  Result.Parent := WizardForm;
  Result.AutoSize := False;
  Result.WordWrap := True;
  Result.ShowAccelChar := False;
  Result.Alignment := Rata;
  Result.Font.Size := 10;
  Result.Caption := Isinya;
  Result.SetBounds(Px(X), Px(Y), Px(W), Px(H));
  if Redup and not HighContrastActive then begin
    Result.StyleElements := Result.StyleElements - [seFont];
    if IsDarkInstallMode then
      Result.Font.Color := $A0A0A0
    else
      Result.Font.Color := $636363;
  end;
end;

{ Lebar satu baris teks dengan huruf ukuran 10 }
function LebarTeks(const Isinya: String): Integer;
var
  Ukur: TNewStaticText;
begin
  Ukur := TNewStaticText.Create(WizardForm);
  Ukur.Visible := False;
  Ukur.Parent := WizardForm;
  Ukur.Font.Size := 10;
  Ukur.Caption := Isinya;
  Result := Ukur.Width;
  Ukur.Free;
end;

{ Kotak centang di tengah jendela }
function BuatKotak(const Isinya: String; Y: Integer; Nyala: Boolean): TNewCheckBox;
var
  W: Integer;
begin
  W := LebarTeks(Isinya) + Px(28);
  Result := TNewCheckBox.Create(WizardForm);
  Result.Parent := WizardForm;
  Result.Font.Size := 10;
  Result.Caption := Isinya;
  Result.Checked := Nyala;
  Result.SetBounds((WizardForm.ClientWidth - W) div 2, Px(Y), W, Px(24));
end;

{ Tombol Pasang baru aktif setelah lisensi dan kebijakan privasi disetujui. Hanya diminta pada pemasangan pertama }
procedure PeriksaSetuju(Sender: TObject);
begin
  if Baru and (WizardForm.CurPageID = wpWelcome) then
    WizardForm.NextButton.Enabled := KotakSetuju.Checked;
end;

procedure BukaTautan(Sender: TObject; const Link: string; LinkType: TSysLinkType);
var
  Kode: Integer;
  Berkas: String;
begin
  if Link = 'lisensi' then
    Berkas := 'LICENSE'
  else
    Berkas := 'PRIVACY.md';
  ShellExec('open', Halaman + Berkas, '', '', SW_SHOWNORMAL, ewNoWait, Kode);
end;

{ Persegi satu warna untuk bilah proses }
function BuatBidang(Warna: TColor): TBitmapImage;
begin
  Result := TBitmapImage.Create(WizardForm);
  Result.Parent := WizardForm;
  Result.BackColor := Warna;
  Result.SetBounds(Px(40), Px(346), Px(400), Px(6));
end;

procedure InitializeWizard;
var
  Nama: TNewStaticText;
begin
  WizardForm.OuterNotebook.Visible := False;
  WizardForm.ClientWidth := Px(480);
  WizardForm.ClientHeight := Px(404);

  WizardForm.WizardSmallBitmapImage.Parent := WizardForm;
  WizardForm.WizardSmallBitmapImage.Anchors := [akLeft, akTop];
  WizardForm.WizardSmallBitmapImage.Stretch := True;
  WizardForm.WizardSmallBitmapImage.SetBounds(Px(202), Px(40), Px(76), Px(76));

  Nama := BuatTeks('IslandBar', 40, 132, 400, 38, taCenter, False);
  Nama.Font.Name := 'Segoe UI Semibold';
  Nama.Font.Size := 20;
  Keterangan := BuatTeks('', 40, 172, 400, 44, taCenter, True);
  Tersimpan := BuatTeks(CustomMessage('Tersimpan'), 40, 276, 400, 22, taCenter, True);
  Status := BuatTeks('', 40, 314, 300, 22, taLeftJustify, False);
  Persen := BuatTeks('0%', 340, 314, 100, 22, taRightJustify, True);
  KotakMulai := BuatKotak(CustomMessage('Mulai'), 238, True);
  KotakSetuju := BuatKotak(CustomMessage('Setuju'), 270, WizardSilent);
  KotakSetuju.OnClick := @PeriksaSetuju;
  KotakBuka := BuatKotak(CustomMessage('Buka'), 270, True);
  { Kedua kotak rata kiri satu sama lain }
  KotakMulai.Left := KotakSetuju.Left;

  Tautan := TNewLinkLabel.Create(WizardForm);
  Tautan.Parent := WizardForm;
  Tautan.AutoSize := False;
  Tautan.Font.Size := 10;
  Tautan.Caption := CustomMessage('Baca');
  Tautan.OnLinkClick := @BukaTautan;
  Tautan.Width := LebarTeks(CustomMessage('BacaPolos')) + Px(6);
  Tautan.SetBounds((WizardForm.ClientWidth - Tautan.Width) div 2, Px(366), Tautan.Width, Px(22));

  if IsDarkInstallMode then begin
    Jalur := BuatBidang($373737);
    Isi := BuatBidang($ECECEC);
  end else begin
    Jalur := BuatBidang($D9D9D9);
    Isi := BuatBidang($2B2B2B);
  end;
  Isi.Width := 0;

  WizardForm.NextButton.Anchors := [akLeft, akTop];
  WizardForm.NextButton.Font.Size := 10;
  WizardForm.NextButton.SetBounds(Px(40), Px(310), Px(400), Px(44));

  { Tombol Batal digeser ke luar jendela, bukan disembunyikan: tombol X di bilah judul hanya aktif selama tombol ini ada }
  WizardForm.BackButton.TabStop := False;
  WizardForm.BackButton.Left := 0 - Px(1000);
  WizardForm.CancelButton.TabStop := False;
  WizardForm.CancelButton.Left := 0 - Px(1000);
end;

procedure CurPageChanged(CurPageID: Integer);
var
  Awal, Akhir: Boolean;
begin
  Awal := CurPageID = wpWelcome;
  Akhir := CurPageID = wpFinished;

  KotakMulai.Visible := Awal and Baru;
  Tersimpan.Visible := Awal and not Baru;
  KotakSetuju.Visible := Awal and Baru;
  Tautan.Visible := Awal;
  KotakBuka.Visible := Akhir;
  Status.Visible := CurPageID = wpInstalling;
  Persen.Visible := CurPageID = wpInstalling;
  Isi.Visible := CurPageID = wpInstalling;
  Jalur.Visible := CurPageID = wpInstalling;
  WizardForm.BackButton.Visible := False;
  WizardForm.NextButton.Visible := Awal or Akhir;

  if Baru then begin
    WizardForm.Caption := CustomMessage('JudulPasang');
    Status.Caption := CustomMessage('Memasang');
  end else begin
    WizardForm.Caption := CustomMessage('JudulPerbarui');
    Status.Caption := CustomMessage('Memperbarui');
  end;

  if Akhir then begin
    Keterangan.Caption := CustomMessage('Terpasang');
    WizardForm.NextButton.Caption := CustomMessage('Selesai');
  end else if CurPageID = wpPreparing then begin
    { Hanya tampil bila setup tidak bisa dilanjutkan, misalnya Windows perlu dimulai ulang dulu. Setup tidak ikut memulai ulang }
    Keterangan.Height := Px(130);
    Keterangan.Caption := WizardForm.PreparingLabel.Caption;
    WizardForm.PreparingNoRadio.Checked := True;
    WizardForm.NextButton.Caption := CustomMessage('Selesai');
    WizardForm.NextButton.Visible := WizardForm.NextButton.Enabled;
  end else if Baru then begin
    Keterangan.Caption := CustomMessage('Versi');
    WizardForm.NextButton.Caption := CustomMessage('Pasang');
  end else begin
    Keterangan.Caption := CustomMessage('KeVersi');
    WizardForm.NextButton.Caption := CustomMessage('Perbarui');
  end;
  PeriksaSetuju(nil);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  if (CurPageID = wpFinished) and (WizardForm.RunList.Items.Count > 0) then
    WizardForm.RunList.Checked[0] := KotakBuka.Checked;
  Result := True;
end;

procedure CurInstallProgressChanged(CurProgress, MaxProgress: Integer);
var
  Kini: String;
begin
  if MaxProgress <= 0 then
    Exit;
  Isi.Width := MulDiv(Jalur.Width, CurProgress, MaxProgress);
  Kini := IntToStr(MulDiv(100, CurProgress, MaxProgress)) + '%';
  if Persen.Caption <> Kini then
    Persen.Caption := Kini;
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
