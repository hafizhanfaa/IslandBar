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

Butuh Windows 10 versi 2004 atau lebih baru (64-bit) dan koneksi internet.

1. Unduh proyek ini: **Code > Download ZIP**, lalu ekstrak.
2. Klik dua kali `install.bat`.

Skrip itu memasang .NET 10 SDK bila belum ada, membangun aplikasi, lalu menjalankannya. Untuk memperbarui, jalankan lagi `install.bat` dari versi yang baru.

Untuk menghapus IslandBar beserta pengaturannya, jalankan `uninstall.bat`.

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

Dibuat dengan C#, .NET 10, dan WinForms. `build.bat` menghasilkan `dist\IslandBar.exe` tanpa memasangnya. Perubahan tiap versi ada di [CHANGELOG.md](CHANGELOG.md).

## Lisensi

[MIT](LICENSE) © 2026 HFA. Data cuaca dari [Open-Meteo](https://open-meteo.com/) dan lirik dari [LRCLIB](https://lrclib.net/). Daftar lengkapnya di [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
