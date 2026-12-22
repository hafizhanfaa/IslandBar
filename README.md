# IslandBar

Pemutar musik dan cuaca di taskbar Windows, tepat di sebelah jam.

IslandBar menampilkan dua pil kecil di taskbar. Satu berisi lagu yang sedang diputar beserta spektrum audionya, satu lagi berisi cuaca di tempatmu. Arahkan kursor ke salah satunya untuk membuka detailnya.

![Popup musik, popup cuaca, dan pil di taskbar](docs/pratinjau.png)

<sub>Ilustrasi tampilan. Lagu, artis, dan data cuacanya hanya contoh.</sub>

## Fitur

**Musik**
- Bekerja dengan Spotify, YouTube di browser, VLC, dan aplikasi lain yang muncul di kontrol media Windows.
- Spektrum audio mengikuti posisi suara dari kiri ke kanan, dengan warna dari cover album.
- Lirik berjalan sesuai lagu. Klik sebuah baris untuk melompat ke sana.
- Putar, jeda, ganti lagu, geser posisi, dan atur volume dari popup.

**Cuaca**
- Suhu, kondisi, prakiraan 24 jam dan 5 hari, serta peringatan cuaca buruk.
- Gulir ke bawah untuk kualitas udara, indeks UV, angin, hujan, fase bulan, dan saran untuk hari itu.
- Simpan beberapa wilayah dan geser untuk berpindah.
- Langitnya bergerak mengikuti cuaca: awan, hujan, salju, kabut, dan petir.

<img src="docs/detail-cuaca.png" alt="Halaman detail cuaca" width="380">

**Lainnya**
- Bersembunyi sendiri saat game atau video layar penuh.
- Mode hemat baterai untuk laptop.
- Tampil di monitor utama, monitor kedua, atau keduanya.
- Bahasa Indonesia dan Inggris.

## Pasang

1. Unduh [IslandBar-Setup.exe](https://github.com/hafizhanfaa/IslandBar/releases/latest/download/IslandBar-Setup.exe).
2. Klik dua kali, lalu ikuti petunjuknya.

Untuk Windows 10 versi 2004 atau lebih baru, 64-bit. Tidak perlu memasang .NET dan tidak perlu izin administrator. File setup ini belum ditandatangani secara digital, jadi Windows SmartScreen bisa menampilkan peringatan: pilih **Info selengkapnya > Tetap jalankan**.

Untuk memperbarui, jalankan file setup yang baru. Untuk menghapus IslandBar beserta pengaturannya, buka **Pengaturan Windows > Aplikasi**.

## Cara pakai

| Yang ingin dilakukan | Caranya |
|---|---|
| Membuka popup musik atau cuaca | Arahkan kursor ke pilnya |
| Mundur atau maju beberapa detik | `Ctrl` + `Alt` + `←` / `→` |
| Menampilkan lirik | Tombol **Lirik** di popup musik |
| Pindah wilayah cuaca | Geser ke samping dengan touchpad |
| Menambah atau menyegarkan wilayah | Klik nama wilayah di popup cuaca |
| Membuka pengaturan | Klik ikon IslandBar di dekat jam, lalu **Pengaturan** |

## Privasi

IslandBar tidak punya akun dan tidak mengumpulkan data pemakaian. Aplikasi hanya terhubung ke internet untuk cuaca, nama wilayah, dan lirik. Rinciannya ada di [PRIVACY.md](PRIVACY.md).

## Untuk pengembang

Dibuat dengan C#, .NET 10, dan WinForms. `build.bat` menghasilkan `dist\IslandBar.exe` tanpa memasangnya. `buat-setup.bat` membuat `dist\IslandBar-Setup.exe`. `install.bat` membangun dari kode sumber dan langsung memasangnya.

## Lisensi

[MIT](LICENSE) © 2026 HFA. Data cuaca dari [Open-Meteo](https://open-meteo.com/) dan lirik dari [LRCLIB](https://lrclib.net/). Daftar lengkapnya di [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
