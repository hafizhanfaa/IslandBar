# Kebijakan Privasi IslandBar / Privacy Policy

Terakhir diperbarui / Last updated: 2026-12-22

## Bahasa Indonesia

IslandBar tidak punya akun, tidak memakai analitik atau telemetri, dan tidak menjual atau membagikan data Anda.
Pengaturan disimpan hanya di komputer Anda. Aplikasi menghubungi layanan luar hanya untuk cuaca, nama wilayah, dan lirik.

### Disimpan di komputer
- Pengaturan, termasuk daftar wilayah cuaca: registri `HKCU\Software\IslandBar` (dihapus saat IslandBar dihapus).
- Bila "Mulai bersama Windows" dinyalakan: entri startup dan jeda startup Windows (`Explorer\Serialize`) di registri akun ini. Dikembalikan saat opsi dimatikan atau saat IslandBar dihapus.
- Cuaca terakhir, termasuk nama wilayahnya: `%LOCALAPPDATA%\IslandBar\weather.json`, supaya cuaca langsung tampil saat aplikasi mulai.
- Catatan galat dan catatan deteksi layar penuh: `apps.log` (maks. ±200 KB) dan `fullscreen.log` (maks. ±60 KB) di folder yang sama. `fullscreen.log` berisi jam, nama aplikasi yang sedang di depan, dan nama aplikasi di bawah kursor saat pil diklik. Tidak dikirim ke mana pun.
- Folder itu dihapus saat IslandBar dihapus.

### Dikirim ke layanan luar
Setiap layanan otomatis melihat alamat IP Anda, seperti pada permintaan internet biasa.

| Layanan | Data yang dikirim | Kapan |
|---|---|---|
| Open-Meteo | Koordinat semua wilayah tersimpan dan "lokasi saya"; nama atau teks pencarian wilayah | Saat pil cuaca aktif: saat aplikasi mulai, lalu wilayah terpilih sekitar tiap 15 menit (30 menit di baterai) atau saat disegarkan; juga saat mencari wilayah |
| BigDataCloud | Koordinat lokasi Windows komputer ini | Saat pil cuaca aktif, untuk "lokasi saya" (juga dimuat di latar bila Anda memilih wilayah lain) |
| ipwho.is, lalu ipapi.co | Hanya alamat IP (sebagai bagian permintaan) | Saat pil cuaca aktif dan lokasi Windows tidak tersedia atau ditolak |
| LRCLIB | Judul, artis, album, dan durasi lagu yang diputar | Hanya saat Lirik aktif |

### Dibaca di komputer, tidak dikirim
- Lagu yang diputar (judul, artis, sampul) dari sesi media Windows.
- Level audio keluaran untuk spektrum: dianalisis langsung, tidak direkam dan tidak disimpan.
- Kapan touchpad disentuh, hanya selama popup terbuka, untuk membedakan geseran dari inersianya. Posisi jari tidak dibaca dan tidak ada yang disimpan.
- Aplikasi dan jendela yang sedang di depan, untuk menyembunyikan bar saat layar penuh dan membuka aplikasi pemutar musik.
- Tombol kiri mouse, hanya untuk mencatat klik di atas pil. Ketikan Anda tidak dipantau; aplikasi hanya mendaftarkan pintasan panah untuk memajukan / memundurkan lagu.
- Papan klip, hanya saat Anda menempel (Ctrl+V) di kolom pencarian wilayah.
- Status baterai (dicas atau tidak), untuk mode hemat baterai.
- Lokasi Windows: izinnya dapat ditolak; aplikasi lalu memakai perkiraan dari IP untuk "lokasi saya".

### Kendali Anda
Matikan pil cuaca di Pengaturan atau lirik lewat tombol Lirik di popup untuk menghentikan permintaan terkait. Tolak izin lokasi Windows untuk tidak memakai lokasi perangkat (perkiraan dari IP tetap dipakai selama pil cuaca aktif). Menghapus IslandBar dari Pengaturan Windows (atau dengan `uninstall.bat`) ikut menghapus pengaturannya.

## English

IslandBar has no account, uses no analytics or telemetry, and never sells or shares your data.
Settings are stored on your computer only. The app contacts outside services only for weather, place names and lyrics.

### Stored on this computer
- Settings, including saved weather regions: registry `HKCU\Software\IslandBar` (removed when IslandBar is uninstalled).
- If "Start with Windows" is on: a startup entry and the Windows startup delay (`Explorer\Serialize`) in this account's registry. Restored when the option is turned off or when IslandBar is uninstalled.
- Last weather, including its place name: `%LOCALAPPDATA%\IslandBar\weather.json`, so weather shows immediately when the app starts.
- Error log and fullscreen-detection log: `apps.log` (max. about 200 KB) and `fullscreen.log` (max. about 60 KB) in the same folder. `fullscreen.log` holds times, the name of the foreground app, and the name of the app under the cursor when a pill is clicked. Never sent anywhere.
- That folder is removed when IslandBar is uninstalled.

### Sent to outside services
Every service automatically sees your IP address, as with any internet request.

| Service | Data sent | When |
|---|---|---|
| Open-Meteo | Coordinates of all saved regions and "my location"; region names or search text | While the weather pill is on: when the app starts, then the selected region about every 15 minutes (30 on battery) or when refreshed; also when searching for a region |
| BigDataCloud | This computer's Windows location coordinates | While the weather pill is on, for "my location" (also loaded in the background when another region is selected) |
| ipwho.is, then ipapi.co | Only the IP address (as part of the request) | While the weather pill is on and Windows location is unavailable or denied |
| LRCLIB | Title, artist, album and duration of the playing song | Only while Lyrics is on |

### Read locally, never sent
- The playing song (title, artist, cover) from the Windows media session.
- Output audio level for the spectrum: analysed live, never recorded or stored.
- When the touchpad is touched, only while the popup is open, to tell a swipe from its inertia. Finger position is not read and nothing is stored.
- The foreground app and window, to hide the bar in fullscreen and to open the music player.
- The left mouse button, only to log clicks on a pill. Your typing is not monitored; the app only registers arrow shortcuts for seeking.
- The clipboard, only when you paste (Ctrl+V) into the region search box.
- Battery status (plugged in or not), for battery saver.
- Windows location: permission may be denied; the app then uses an IP-based estimate for "my location".

### Your controls
Turn off the weather pill in Settings, or lyrics with the Lyrics button in the popup, to stop the related requests. Deny Windows location permission to avoid using the device location (the IP-based estimate is still used while the weather pill is on). Uninstalling IslandBar from Windows Settings (or with `uninstall.bat`) also removes its settings.
