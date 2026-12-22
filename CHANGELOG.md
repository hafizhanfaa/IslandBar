# Riwayat versi

## 2.32.1
- Teks privasi di aplikasi dan PRIVACY.md dilengkapi: wilayah tersimpan yang ikut dimuat, isi fullscreen.log, perkiraan lokasi dari IP, papan klip, tombol mouse, dan entri startup.

## 2.32.0
- Hemat baterai (Pengaturan > Umum, bawaan aktif): saat memakai baterai, spektrum, teks berjalan, dan latar cuaca berjalan ±30 fps. Transisi, geser, dan gulir tetap mengikuti refresh rate layar.
- Posisi taskbar kini diberitahukan oleh Windows; pengecekan berkala turun dari 20 menjadi 4 kali per detik, juga saat memakai listrik.
- Perbaikan: jam animasi bisa membeku bila timer terakhir berhenti tepat di antara dua pengecekan.

## 2.31.1
- Perbaikan kedipan saat mengetuk wilayah: selama kartu berubah menjadi halaman hanya ada satu lapisan langit, sama dengan halaman akhirnya.
- Setiap mengetuk wilayah (baru maupun yang sama), awan muncul dari tidak ada dan memudar masuk pelan.

## 2.31.0
- Transisi memilih wilayah dibuat ulang: kartu yang dipilih berubah menjadi halaman cuaca. Warnanya menyatu dengan langit, nama wilayah bergerak ke tempatnya, dan kartu lain menyingkir pelan. Awan sudah ada sejak awal gerakan.

## 2.30.0
- Semua animasi (spektrum, teks berjalan, awan, hujan, piringan, buka / tutup, pengaturan, menu tray) mengikuti refresh rate layar, termasuk di baterai. Kecepatan geraknya sama pada 60, 120, maupun 144 Hz. Bila PC tidak sanggup, hanya latar popup yang turun ke kelipatan refresh.
- Saat menyegarkan wilayah, awan memudar lalu muncul lagi, dan langit lama melebur ke yang baru.
- Tulisan "Memperbarui" / "Diperbarui" dihapus; hanya kegagalan yang diberi tahu.

## 2.29.0
- Mengetuk wilayah yang sedang aktif di layar "Kelola wilayah" menyegarkan cuacanya (lokasi otomatis sekaligus dideteksi ulang). Statusnya tampil sebentar di bawah halaman.
- Buka / tutup layar "Kelola wilayah" lebih halus: gerak lebih panjang, tepi kartu tidak bergerigi, dan ujungnya melebur ke halaman cuaca yang hidup.
- Data baru untuk wilayah yang sama masuk dengan melebur, tidak langsung berganti.

## 2.28.8
- Kartu di layar "Kelola wilayah" menampilkan ikon cuaca di kiri suhu, mengikuti kondisi dan siang / malam di wilayah itu.

## 2.28.7
- Tiga kartu (terasa, lembap, angin) tetap di posisinya walau tidak ada peringatan cuaca.

## 2.28.6
- Judul "Saran hari ini" tanpa ikon payung, sejajar dan seukuran dengan judul kartu lain.

## 2.28.5
- Panah di samping nama wilayah diberi jarak lebih lega.

## 2.28.4
- Kotak saran di kartu "Saran hari ini" tanpa garis tepi putih.

## 2.28.3
- Suhu di kanan atas saat menggulir halaman cuaca muncul dan hilang dengan pudar halus sambil sedikit naik, tidak lagi terpengaruh cepatnya guliran.
- Penanda gulir memudar halus saat halaman kembali ke paling atas.

## 2.28.2
- Kartu "Saran hari ini" kembali memakai kotak per saran seperti di 2.28.0. Kalimat tips tetap rata tengah.

## 2.28.1
- Kartu "Saran hari ini" memakai gaya kartu yang sama dengan kartu cuaca lain, tanpa kotak di dalam kotak.
- Kalimat tips rata tengah, dengan panjang baris yang seimbang.

## 2.28.0
- Kartu "Saran hari ini": paling banyak empat kotak berikon (payung, tabir surya, minum, masker, dan lain-lain) beserta angka cuacanya, yang paling mendesak lebih dulu.
- Kalimat tips diberi tanda kutip, rata kiri sejajar isi kartu, dan selalu setopik dengan kotak saran yang tampil. Jarak atas dan bawahnya tetap, berapa pun panjang kalimatnya.

## 2.27.1
- Tips cuaca tanpa judul, cukup satu kalimat. Semua kalimat ditulis ulang supaya lebih pendek dan memakai angka cuaca saat itu.

## 2.27.0
- Saat halaman cuaca digulir ke bawah, awan ikut terangkat sedikit; awan dekat terangkat lebih jauh daripada awan jauh.
- Kartu "Saran hari ini" diganti satu tips singkat bergaya layar muat game: acak tiap popup dibuka, sesuai cuaca, dan tidak sama dengan yang terakhir tampil.

## 2.26.0
- Halaman cuaca bisa digulir ke bawah (`WeatherDetail.cs`): kualitas udara (PM2.5, PM10, O₃, NO₂), indeks UV, matahari terbit / terbenam, angin dengan kompas, hujan, kelembapan, jarak pandang, tekanan udara, fase bulan, dan saran hari ini (payung, jemur pakaian, olahraga). Nama wilayah tetap di atas, dan posisi gulir dipertahankan saat geser wilayah.
- Gulir atas-bawah tidak lagi menggeser grafik 24 jam ke samping. Grafik digeser dengan gulir mendatar, seret, atau Shift + roda mouse. Satu gerakan touchpad hanya dihitung ke satu arah.
- Data tambahan dari Open-Meteo; bila tidak tersedia, cuaca utama tetap tampil dan kartunya berisi "–".

## 2.25.0
- Perbaikan: awan tidak lagi melompat di awal dan akhir geser wilayah. Posisinya kini selalu dihitung dalam ukuran kartu sebenarnya, dan latar bergerak serempak dengan isi halaman.
- Efek cuaca semi-3D baru (`SkyFx.cs`), ditulis langsung ke piksel:
  - Petir bercabang keluar dari dasar awan, berkedip seperti sambaran asli, menerangi awan di belakangnya, dan awan di depannya jadi siluet. Sebagian sambaran hanya kilat di dalam awan.
  - Hujan dan salju berkedalaman: yang jauh kecil dan rapat, yang dekat besar dan di luar fokus. Hujan memercik dan beruap di dekat tanah.
  - Kabut bervolume tiga lapis; bulan bertekstur dengan fase hari ini; matahari berhalo; bintang berwarna dan pita Bima Sakti saat malam cerah.
- Bila "Efek animasi" Windows dimatikan, petir tidak ditampilkan.

## 2.24.0 (lebih ringan)
- Awan ditulis langsung ke piksel dalam satu lintasan (`Composite` di `WeatherArt.cs`), bukan lagi DrawImage dengan ColorMatrix per awan. Gambar awan per warna tidak disimpan lagi, jadi memori juga berkurang.
- Langit cuaca disimpan sebagai lapisan: matahari dan langit diperbarui beberapa kali per detik, awan ±22x/dtk, hujan / salju tetap ±60x/dtk.
- Bila hanya latar yang bergerak, popup tidak lagi digambar di setiap refresh layar; geseran dan transisi tetap mengikuti refresh rate. Di baterai lajunya separuh.
- Piringan vinyl disimpan sebagai gambar jadi; tiap frame hanya label cover yang diputar.

## 2.23.1
- Satu geseran touchpad = paling banyak satu wilayah, sekuat atau sepanjang apa pun. Angkat jari lalu geser lagi untuk pindah lagi, tanpa menunggu. Batasnya dibaca dari sentuhan jari (`Touchpad.cs`), bukan ditebak dari pola inersia.
- Roda miring mouse: satu klik = satu wilayah.

## 2.23.0
- Wilayah cuaca bisa digeser berturut-turut: geseran baru langsung dilayani walau luncur sebelumnya belum selesai, dan gerak diteruskan dari posisi yang sedang terlihat. Ekor inersia touchpad tetap tidak dihitung sebagai geseran baru.
- Gerak mengikuti refresh rate layar: jam animasi kini teliti sampai 1 ms (sebelumnya hanya maju tiap ±16 ms, sehingga layar 120 / 144 Hz mendapat frame kembar).
- Lebih ringan saat meluncur: latar digambar di resolusi lebih rendah, dan halaman wilayah tetangga disiapkan di waktu senggang.

## 2.22.0
- Awan dibuat ulang secara volumetrik: tiap bentuk dihitung sebagai benda 3D dengan cahaya dan bayangan sendiri. Sisi terang mengikuti sisi matahari / bulan, dan awan dekat selalu digambar di depan awan jauh.
- Hanya 12 bentuk awan yang dihitung saat aplikasi mulai; gambar per warna dibuat saat dibutuhkan.
- Ganti wilayah lebih mulus: isi lama dan baru bergerak bersama, awan bergeser berlapis mengikuti jari, dan geraknya sub-piksel.
- Perbaikan: awan sempat hilang selama luncur lalu muncul lagi, dan grafik 24 jam lenyap sampai luncur selesai.
- Saat awan putih tampil di siang hari, sisi kiri kartu diredupkan halus supaya suhu tetap terbaca.

## 2.21.0
- Spektrum posisi stereo dibuat ulang: kanal kiri dan kanan ditangkap terpisah, tiap frekuensi ditaruh di batang sesuai posisinya. `StereoSpread` di `AudioVisualizer.cs` mengatur pelebaran.
- Warna aksen cerdas: sakelar di panel ⋯ musik, langsung berlaku; warna gelap seperti biru pekat dicerahkan supaya spektrum terbaca.
- Panel ⋯ musik memuat 8 baris; saat lirik disembunyikan panel naik supaya semua baris muat.

## 2.20.1
- Sumber media: semua sesi kini benar-benar dipantau. Sesi yang tampil dipertahankan selama memutar; pindah hanya ke sesi lain yang sedang memutar.
- Warna aksen diambil dari warna dominan cover, bukan rata-rata; cover monokrom memberi aksen netral. Setelan `SmartAccent` yang tidak terpakai dihapus.
- Jeda startup Windows dikembalikan ke nilai semula saat "Mulai bersama Windows" dimatikan atau aplikasi dihapus.
- Mematikan pil cuaca kini benar-benar menghentikan permintaan cuaca dan lokasi; dimuat lagi saat dinyalakan.
- Kebijakan privasi menyebut `weather.json`, `apps.log`, dan `fullscreen.log`. File `LICENSE` dan `.gitignore` ditambahkan.
- Perubahan antara 1.91.0 dan 2.20.0 tidak tercatat di sini.

## 1.91.0
- Pengaturan tray > Pil: daftar pil dengan pratinjau tampilan masing-masing dan tombol Tambah / Hapus. Pil lagu dan pil cuaca bisa dihapus / ditambah; bila pil lagu dihapus, musik tidak lagi ditampilkan di bar. Pil cuaca memakai data cuaca sungguhan untuk pratinjau.

## 1.90.0
- Mode compact bar lagu kini bertransisi: spektrum mengecil / membesar halus bersama lebar bar (easing yang sama), bukan melompat.
- Panel ⋯ cuaca dan musik punya tombol tutup (X) di kanan atas.

## 1.89.7
- Mode compact bar lagu: spektrum ikut mengecil (lebar 70 -> 50, tinggi 18 -> 15) dan bar menyempit mengikutinya.

## 1.89.6
- Mode compact dipisah: panel ⋯ cuaca mengatur pil cuaca (CompactWeather), panel ⋯ musik mengatur bar lagu (CompactBar). Sebelumnya satu saklar memengaruhi keduanya.

## 1.89.5
- Gulir mendatar cepat tidak lagi "macet": kunci inersia kini berbasis jeda gulir (120 ms) bukan diperpanjang terus, jadi gulir berikutnya langsung berfungsi begitu gulir sebelumnya berhenti.
- Pil cuaca mode compact dipersempit: hanya ikon, ruang kiri dan kanan sama (sebelumnya ada ruang kosong untuk spektrum yang tidak ada di cuaca).

## 1.89.4
- Saklar di panel ⋯ musik memakai warna aksen / latar album (jatuh ke warna langit cuaca bila aksen nyaris putih); panel cuaca tetap memakai warna langit.

## 1.89.3
- Judul dan artis di halaman musik turun 12 px agar lega dari tombol ⋯ / X.
- Mode compact kini ada di panel ⋯ cuaca dan musik (dihapus dari halaman Pil di tray).

## 1.89.2
- Peringatan build CS0649 (InputRow.Which tidak pernah diisi) dihilangkan: field dihapus karena isian wilayah cuaca sudah tidak ada.

## 1.89.1
- "Cuaca di taskbar" pindah ke pengaturan tray, halaman baru "Pil" (bersama Urutan bar manual dan Mode compact); dihapus dari panel ⋯ cuaca.
- Tombol ⋯ di halaman musik digeser sedikit dan kolom judul dipersempit agar tidak mepet dengan judul.
- Warna saklar di panel ⋯ kini mengikuti warna langit cuaca (diangkat agar jelas di atas panel gelap), tidak lagi putih di atas putih.
- Tersendat: DIB pil kini dipakai ulang saat lebarnya berubah per frame animasi (dengan cadangan lebar), tidak lagi membuat DIB + DC GDI baru tiap frame.

## 1.89.0
- Pengaturan dipindah ke tempatnya: tombol ⋯ (titik tiga) di pojok kanan atas halaman cuaca dan halaman musik membuka panel pengaturan halaman itu. Cuaca: kelola wilayah, cuaca di taskbar, peringatan cuaca buruk, satuan suhu. Musik: spektrum stereo, latar blur, transisi lagu, warna aksen, klik baris lirik, seek keyboard, kepekaan gulir, langkah seek.
- Pengaturan tray kini hanya yang umum: Umum (sisi kiri, urutan bar, mode compact, bahasa), Otomatis (sembunyi layar penuh, aplikasi tambahan), Tentang. Isian "Wilayah cuaca" dihapus karena sudah ada di Kelola wilayah.
- Indikator AQI di halaman cuaca bergeser sedikit ke kiri memberi tempat tombol ⋯.

## 1.88.1
- Wilayah tersimpan naik dari 4 menjadi 10; daftar di Kelola wilayah digulir ke bawah bila melebihi layar.

## 1.88.0
- Animasi gerak (popup, teks berjalan, fade / luncur bar) kini berdetak tiap refresh layar (Interval 16 -> 1 pada FrameTimer) sehingga di layar 90 / 120 / 144 Hz gerak ikut refresh rate, tidak lagi dibatasi ±60 fps. Gelombang audio tetap ±60 fps agar hemat.

## 1.87.9
- Gulir mendatar: ekor inersia touchpad yang lebih lama dari kunci tidak lagi dihitung sebagai gulir baru (sebelumnya bisa pindah wilayah / lagu 2 kali dari satu gulir). Kunci diperpanjang selama peristiwa masih datang.

## 1.87.8
- Seret mouse di halaman cuaca tidak lagi mengganti wilayah; ganti wilayah hanya lewat gulir mendatar (touchpad / roda miring) atau titik.

## 1.87.7
- Bar tidak lagi lenyap saat kursor berhenti di pratinjau jendela di taskbar: bar dan popup dikeluarkan dari Aero Peek (DWMWA_EXCLUDED_FROM_PEEK), jadi Windows tidak menyembunyikannya bersama jendela lain selama pratinjau.

## 1.87.6
- Bar tidak lagi hilang saat jendela lain diklik: masuk "layar penuh" harus bertahan 350 ms sebelum bar disembunyikan (jendela yang sesaat menutupi layar tidak memicunya), deteksi jendela penutup layar kini memakai FsProbe.cs (jendela yang hanya dimaksimalkan tidak dihitung), dan tiap perpindahan jendela aktif mengecek ulang urutan z bar beberapa kali setelah taskbar selesai bergerak.
- Teks berjalan tidak lagi berhenti tiba-tiba: timernya dihidupkan lagi setiap kali teks berjalan digambar, dan gambar ulang penuh dilakukan saat bar muncul kembali.
- File baru: FsProbe.cs.

## 1.87.5
- Perbaikan: tab "24 jam" / "N hari" di halaman cuaca tidak bisa dibuka. Tekanan id 18 / 19 tertelan cabang menu wilayah (rentang id kartu 13-29 ikut mencakup id tab). Tab kini dicek lebih dulu, dan hanya bila menu kelola tidak terbuka.

## 1.87.4
- Teks berjalan: gerak kembali sub-piksel (ease in / out mulus, tidak bertahap per piksel) tanpa blur. Teks digambar langsung pada posisi pecahan tiap frame, bukan strip gambar yang diresample. Strip bitmap teks dihapus (lebih hemat memori).

## 1.87.3
- Teks berjalan tidak lagi buram: digeser pada piksel utuh (sebelumnya diinterpolasi sub-piksel, yang melembutkan huruf saat bergerak).
- Fade tepi teks berjalan dibuat ulang: alfa teks sendiri diredam di tepi (lebih lebar, 24 px) lalu ditimpa ke latar, sehingga memudar langsung ke warna latar apa pun, bukan menimpa potongan latar.

## 1.87.2
- Teks berjalan: panjang putaran dibulatkan ke piksel penuh sehingga posisi judul dan penyanyi saat berhenti identik dengan posisi awal (sebelumnya selisih sub-piksel membuat keduanya tampak bergeser / ada gap kecil saat berhenti).

## 1.87.1
- Teks berjalan: mulai bergerak dan berhenti dengan ease in / out (dipercepat halus, kecepatan tetap di tengah, diperlambat halus di akhir); kecepatan rata-rata tetap.

## 1.87.0
- Halaman cuaca: bayangan gelap di bagian bawah dihapus total.
- Teks berjalan: pudar kiri kini mengikuti posisi teks, bukan lompat. Memudar masuk saat mulai bergeser dan melemah halus saat awal teks tiba di kiri, jadi tidak ada pudar yang tiba-tiba hilang di akhir putaran.

## 1.86.6
- Pil musik: teks berjalan memudar di tepi kanan dan kiri (kiri baru muncul setelah teks mulai bergeser) alih-alih terpotong tajam.
- Halaman cuaca: bayangan bawah kini mengikuti lengkung sudut kartu dan sedikit lebih tipis, sehingga tidak ada sudut persegi gelap di bagian bawah.

## 1.86.5
- Hujan / awan wilayah lama tidak lagi berhenti saat geser wilayah: latar lama digambar hidup selama memudar (bukan gambar beku). Satu bitmap layar penuh lebih hemat memori.
- Komentar dekoratif (garis pemisah `====` / `----`) dirapikan jadi satu baris biasa; kode tidak diubah.

## 1.86.4
- Teks berjalan di pil musik tidak lagi kembali ke awal setiap pil digambar ulang (mis. saat lebar beranimasi); jam hanya diulang bila judul / artis berganti.
- Pembersihan kode mati.

## 1.86.3
- Titik hijau / kuning "diperbarui" di halaman cuaca dihapus (teks "Diperbarui HH:mm" tetap).
- Langit cuaca dinamis menurut waktu: matahari terbit di kiri (06:00), naik ke puncak tengah hari, terbenam di kanan (18:00); bulan menempuh busur yang sama 18:00-06:00. Posisi mengikuti jam komputer dan dijepit ke tepi busur bila tidak cocok dengan siang / malam dari data cuaca.
- Semburat hangat tipis saat fajar / senja, dan cahaya samar matahari / bulan di balik awan saat berawan / mendung.

## 1.86.2
- Geser wilayah cuaca tanpa kedip: data yang tampil dikunci ke wilayah baru selama luncur (dan sesudahnya sampai layanan menyerahkan data), jadi layanan yang sesaat mengosongkan / mengganti objek datanya (Switch, penyegaran) tidak lagi membuat halaman kosong atau "Memuat cuaca" sekejap.
- Popup langsung menganggap wilayah baru sudah tampil: status Switching / penyegaran dari layanan tidak lagi memicu transisi blur kedua setelah luncur selesai.
- Isi halaman baru tidak lagi bergantung pada kesamaan objek data (sebelumnya bisa hilang di tengah luncur kalau objek data berganti).
- Awan wilayah baru tidak direset ulang saat geser (sebelumnya memudar dari nol di tengah luncur).
- Tidak ada perubahan pada BarForm (dikembalikan seperti patch 154).

## 1.86.1
- Anti-kedip popup cuaca: (1) hover ulang ke bar saat popup sudah terbuka tidak lagi "membuka ulang" (sebelumnya mereset awan ke nol, menggambar ulang latar, dan mengubah ukuran jendela); (2) penyegaran data wilayah yang sama tidak lagi memicu blur "ganti wilayah"; (3) SetBounds hanya dipanggil bila posisi / ukuran berubah.

## 1.86.0
- Gulir mendatar (touchpad dua jari / roda miring) di halaman lagu = lagu berikutnya / sebelumnya (gulir kanan = berikutnya); satu gulir = satu lagu.
- Teks berjalan di bar lagu: judul dan artis kini satu wadah. Bila salah satu terlalu panjang, keduanya berjalan serempak dengan panjang putaran dan jeda yang sama (sebelumnya masing-masing punya putaran sendiri sehingga tidak sinkron).

## 1.85.7
- Panjang pil / bar kini berubah dengan transisi halus (easing berbasis waktu, ±0,4 dtk) saat isi teks berganti (cuaca, lagu, mode compact), bukan melompat; pil di sebelahnya ikut bergeser mulus.
- Perbaikan kedipan: jendela bar berlapis sekarang diubah ukuran / posisinya sekali lewat UpdateLayeredWindow bersama gambarnya, bukan SetBounds dulu lalu menggambar (ada frame kosong di antaranya).

## 1.85.6
- Titik wilayah di atas halaman cuaca tanpa alas / bayangan di belakangnya.
- Lebar pil cuaca mengikuti panjang isinya (sampai 230 dip, lewat itu dipotong "…", tidak berjalan).
- Bar lagu: judul dan artis yang terlalu panjang kembali berjalan (marquee) bersamaan; yang muat tetap diam. Jarak teks ke spektrum tetap rapat.

## 1.85.5
- Perbaikan kedipan tiap ganti wilayah: (1) luncur kini dimulai sebelum data wilayah berganti, jadi tidak ada frame yang sempat menampilkan halaman baru penuh sebelum animasi; (2) frame terakhir luncur menggambar halaman biasa (sebelumnya satu frame tanpa isi); (3) status "memuat" singkat saat pindah tidak lagi memicu blur.

## 1.85.4
- Perbaikan transisi ganti wilayah: isi tidak lagi bergeser mendatar (teks terpotong di tepi popup dan tampak aneh). Isi lama memudar keluar sambil naik 7 dip, isi baru memudar masuk dari bawah; tumpang tindih lebih singkat sehingga tidak tampak ganda / pucat.

## 1.85.3
- Ganti wilayah (geser / gulir / titik) kini memperbarui elemen di tempat, bukan menggeser halaman: latar langit saling memudar, isi lama memudar keluar sambil bergeser tipis (18 dip) lalu isi baru memudar masuk dari sisi sebaliknya (menyusul 0,22 dtk), total 520 ms dengan easing lembut. Efek latar baru (hujan, awan) tetap hidup selama transisi.
- Lebih ringan: foto isi lama memakai cache halaman yang sudah ada dan isi baru memakai cache wilayah baru; hanya latar lama yang dirender sekali.

## 1.85.2
- Gulir mendatar (touchpad dua jari / roda miring) di halaman cuaca = ganti wilayah; delta kecil dikumpulkan dan inersia diabaikan sejenak agar tidak melompat beberapa wilayah.
- Transisi ganti wilayah lebih halus: 420 ms melambat di ujung, halaman lama bergeser pelan dan meredup (paralaks), halaman baru masuk dengan bayangan tepi.
- Perbaikan warning CS0649 (`Marq.Loop`).

## 1.85.1
- Ganti wilayah di halaman cuaca kini meluncur seamless: halaman lama keluar, halaman baru masuk dari sisi geseran (tanpa blur, awan tetap penuh).
- Titik kecil di atas halaman cuaca = satu titik per wilayah; titik aktif memanjang dan bergeser halus, ketuk titik untuk pindah.
- Teks berjalan di taskbar dihapus (bar lagu dan cuaca): teks yang terlalu panjang dipotong dengan "…".
- Perbaikan: wilayah ke-5 dst. kini bisa dipilih / dihapus dari layar Kelola wilayah.

## 1.85.0
- Daftar wilayah (Kelola wilayah) bisa digulir ke bawah dengan roda mouse atau diseret; kepala (judul + kolom cari) tetap, ada penanda gulir tipis, dan gulir dihaluskan.
- Di halaman cuaca, geser kiri / kanan mengganti wilayah (berurutan dan berputar: lokasi saya, wilayah 1, 2, ...).

## 1.84.5
- Bar / pil cuaca tidak pernah memakai teks berjalan: lebar teks menyesuaikan (sampai batas bar), dan bila masih terlalu panjang dipotong dengan "…".

## 1.84.4
- Baris kedua bar / pil cuaca selalu jenis cuaca (Cerah, Mendung, ...), tidak lagi teks peringatan yang berjalan; peringatan tetap tampil di popup.

## 1.84.3
- Bar lagu juga berlatar pil: gradasi gelap dari warna aksen cover, berubah mengikuti lagu; spektrum dan judul berjalan tetap bersih di atasnya.

## 1.84.2
- Latar bar / pil cuaca kini gradasi langit sesuai kondisi dan siang / malam (cerah biru, hujan abu-biru, malam gelap, dst.), pil membulat dengan tepi tipis.

## 1.84.1
- Seretan dibatasi pada rentang kelompok: bar / pil terluar tidak bisa digeser lebih jauh dari tepi kelompok, jadi tidak pernah menimpa ikon Start, pencarian, atau aplikasi di kiri maupun tray di kanan; seret hanya menukar urutan.

## 1.84.0
- Jarak dirapatkan: antara judul/artis dan spektrum kini hanya ±10 dip.
- Angka suhu (bar dan popup) memakai font bawaan Windows (Segoe UI), bukan Bahnschrift.
- Bar cuaca dirombak: ikon cuaca di kiri, baris 1 suhu dengan satuan ("26°C"), baris 2 kondisi ("Cerah") atau peringatan cuaca buruk; tanpa area suhu terpisah di kanan sehingga bar lebih ringkas.
- Jendela Pengaturan kembali ke tampilan IslandBar sebelumnya (tema kustom).

## 1.83.1
- Pil cuaca (lebih sempit dari bar lagu) kini bisa ditukar: bertukar saat tepi depan bar yang dipegang melewati titik tengah bar lain (sebelumnya harus melewati titik tengahnya sendiri, hampir mustahil dicapai).
- Kursor tetap kursor biasa saat hover maupun menyeret bar.

## 1.83.0
- Seret bar: rentang gerak tidak lagi mentok di ujung kelompok; bar yang dipegang bebas bergerak sepanjang taskbar (sampai tepi tray) dan meluncur kembali ke slot saat dilepas.
- Saat bar yang dipegang menimpa bar lain, bar yang di bawah diburamkan (halus masuk / keluar sesuai luas tumpang tindih) dan tidak lagi bertumpuk teksnya; yang dipegang selalu di atas.

## 1.82.0
- Urutan bar seperti ikon di taskbar: bar lagu dan pil cuaca selalu rapat berurutan. Seret salah satunya (Pengaturan > "Urutan bar manual"); bar yang dipegang menempel di kursor, dan bar satunya langsung meluncur ke slot yang ditinggalkan begitu titik tengahnya dilewati. Dilepas = masuk slot terdekat, urutan disimpan. Klik dua kali = urutan bawaan.
- Posisi bebas (geser dengan celah) dihapus; kelompok tetap menempel ke tray (atau sisi kiri) dan tidak menembus area tray.

## 1.81.0
- Menyeret bar kini seperti menggeser aplikasi di taskbar: bar yang dipegang menempel persis di kursor (tanpa kelembaman); bar satunya menyingkir dan meluncur ke slot asal saat titik tengahnya dilewati (bertukar tempat); saat dilepas, bar merapat otomatis bila dekat bar lain dan posisi keduanya disimpan.
- Bar yang tidak dipegang tidak bisa ditimpa, dan keduanya tetap tidak bisa menembus area tray.

## 1.80.0
- Tab 24 jam / N hari tidak lagi terasa hang: halaman tab lawan dirender lebih dulu di waktu senggang (setelah popup terbuka), sehingga saat tab ditekan tinggal ditukar tanpa render berat. Sorotan hover tab dihilangkan agar halaman tidak digambar ulang saat kursor lewat.
- Hapus sisa kode animasi geser halaman (warning build).

## 1.79.0
- Popup hover tidak lagi punya geser halaman: bar lagu membuka popup musik, pil cuaca membuka popup cuaca. Titik halaman dihapus.

## 1.78.0
- Menyeret bar lebih dinamis: bar meluncur halus mengikuti kursor (sedikit kelembaman), melambat mulus saat dilepas, dan bar lain meluncur ke sisinya saat bertukar tempat. Tidak ada gambar ulang saat bergeser (lebih ringan).
- Batas kanan = tepi kiri area tray (Wi-Fi, baterai, jam): bar dan pil tidak bisa diseret menembusnya.

## 1.77.0
- Posisi manual kini per bar, seperti ikon aplikasi di taskbar: bar lagu dan pil cuaca masing-masing diseret sendiri, bebas ditaruh di mana saja di taskbar tanpa saling menimpa (melewati yang lain = bertukar sisi).
- Klik dua kali pada bar lagu = kembali ke posisi otomatis; klik dua kali pada pil = menempel lagi di samping bar lagu.

## 1.76.0
- Posisi bar manual (Pengaturan > "Posisi bar manual"): seret bar lagu atau pil cuaca ke kiri / kanan sepanjang taskbar; keduanya bergeser bersama dan posisinya tersimpan. Klik dua kali pada bar untuk kembali ke posisi otomatis.
- Titik halaman di atas popup lebih besar dan jelas (alas gelap tipis, sorotan saat hover), area klik lebih lebar, dan berpindah saat ditekan.

## 1.75.0
- Saat ada musik, taskbar menampilkan dua bar: bar lagu dan pil cuaca di sampingnya (ikon, kondisi, suhu). Arahkan kursor ke pil untuk membuka popup cuaca; ke bar lagu untuk popup musik.
- Tanpa musik, bar cuaca penuh seperti sebelumnya. Saklar di Pengaturan: "Cuaca di taskbar".
- Tab 24 jam / N hari berpindah saat ditekan (tidak menunggu tombol dilepas) dan tidak lagi menggambar ulang halaman berkali-kali saat disorot.

## 1.74.0
- Animasi cuaca (awan, hujan, salju) kini mengikuti jam frame vsync (±60 fps), tidak lagi timer 30 fps; satu gambar per frame.
- Easing hover / slider / wilayah tidak bergantung pada fps: gerak tetap halus walau ada frame yang terlewat.
- Geser halaman musik <-> cuaca tidak lagi menggambar ulang halaman cuaca tiap frame (dipakai ulang dari lapisan tersimpan).
- Awan dibangun di latar saat aplikasi mulai (paralel) dan ada 8 bentuk per nada; susunan awan berbeda tiap wilayah. Muncul lebih cepat.

## 1.73.0
- Sistem wilayah dirombak: ketuk nama wilayah membuka layar "Kelola wilayah" berisi kartu per wilayah (warna langit, kondisi, suhu, tinggi/rendah). Halaman cuaca mengecil menjadi kartu; memilih kartu membesar menjadi halaman wilayah itu.
- Kolom "Masukkan lokasi" untuk menambah wilayah; arahkan kursor ke kartu untuk menghapus.
- Titik indikator di bawah nama wilayah menunjukkan wilayah aktif dan bisa diklik untuk berpindah cepat (dengan transisi blur).
- Wilayah baru yang belum pernah dimuat: kartu menampilkan "Memuat…" lalu membesar begitu datanya tiba.

## 1.72.0
- Halaman cuaca dirombak: tanpa kartu, keping, dan pil; hanya garis rambut dan tipografi, rata kiri dengan margin 20.
- Angka suhu memakai Bahnschrift Light Condensed (cadangan Segoe UI Semilight); Terasa / Lembap / Angin jadi tiga baris di kanan angka suhu.
- Prakiraan 24 jam kini meteogram: kurva suhu per jam, pita malam, batang peluang hujan, ikon dan suhu tiap 3 jam. Tombol geser dihapus karena seluruh 24 jam muat.
- Prakiraan harian tanpa kartu, batang rentang putih dengan titik suhu sekarang.
- Teks peringatan ditulis sebagai kalimat biasa; pita peringatan bersudut hampir lancip.

## 1.71.0
- Hujan / salju / awan lebih halus: fase gerak dihitung presisi ganda (float kehilangan ketelitian pada TickCount besar sehingga hujan patah-patah); 30 fps.
- Peringatan: warna & ikon per jenis (badai ungu, hujan biru, angin teal, panas oranye/merah, dingin biru tua, UV oranye/ungu, kabut abu, udara buruk ungu), level 2 lebih pekat dengan tepi tebal. Isi lebih akurat: rentang waktu (15:00-18:00), peluang, intensitas mm/jam, gating peluang (hujan lebat butuh peluang >= 40%, badai >= 30%).
- Prakiraan 24 jam kini dihitung tiap jam (24 kolom) dan digeser dengan tombol atau roda mouse.

## 1.70.1
- Awan dibuat ulang secara prosedural (derau fBm + pencahayaan dari kanan-atas): cumulus berbulu dengan dasar datar, dan awan mendung / hujan / badai berlapis-lapis dengan tepi compang-camping dan dasar gelap. Sprite digambar sekali (256x116) lalu hanya digeser tiap frame.

## 1.70.0 (hasil review UI)
- Peringatan tidak lagi menyala terus: UV memakai nilai jam ini / 3 jam ke depan (bukan maksimum harian); AQI hanya jadi spanduk bila >= 201 (tingkat lain cukup di pil AQI). Saklar baru "Peringatan cuaca buruk" di Pengaturan.
- Status galat: bila gagal memuat tampil "Tidak bisa memuat cuaca" + info coba ulang; data usang ditandai titik kuning.
- Tab "Per jam" diganti "24 jam" (kolom tiap 3 jam, sesuai kenyataan).
- Titik berdenyut diganti titik kesegaran statis (hijau = baru, kuning = usang / gagal).
- Permukaan lebih solid (pil AQI, keping, spanduk), teks kecil lebih besar & lebih terang. Kilau lensa & bintang jatuh dihapus.
- Area klik tab diperbesar; wilayah & tab dibuka ke pembaca layar; baris Pengaturan cuaca ikut bahasa.

## 1.69.0
- Latar cuaca bergaya realistis: awan volumetrik (sprite digambar sekali: puncak terang, dasar gelap, sorot tepi) 3 lapis paralaks; jumlah awan mengikuti tutupan awan sebenarnya, kerapatan hujan mengikuti curah hujan. Tetap ringan (hanya DrawImage per frame).
- Peringatan cuaca buruk lebih akurat: jam lokal wilayah, intensitas hujan per jam (>= 7,6 mm/j) + total 24 jam (20/50/100 mm), petir dari kode cuaca / CAPE, angin dari embusan, suhu terasa, UV, kabut tebal (jarak pandang), AQI; menyebut waktu ("sekitar 15:00").
- Data tambahan: tutupan awan, curah hujan, embusan, UV, zona waktu wilayah.
- Layout diseragamkan: margin tepi 20, isi kartu 26, jarak antar-elemen 8, tinggi keping & spanduk 24, angka maksimum rata kanan.

## 1.68.1
- Keping Terasa / Lembap / Angin tetap tampil walau ada peringatan: spanduk peringatan kini ditaruh di bawahnya (popup cuaca sedikit lebih tinggi). Bila ruang kurang, spanduk tetap diutamakan.

## 1.68.0
- Opsi bahasa (Indonesia / English) untuk tampilan cuaca di Pengaturan ("Bahasa / Language"); nama wilayah dari geokode ikut berbahasa.
- Peringatan cuaca buruk: badai petir, hujan lebat / hujan akan datang, angin kencang, panas ekstrem / nyaris beku, udara tidak sehat. Muncul sebagai spanduk kuning / merah di popup dan menggantikan baris kedua di bar.
- Prakiraan 24 jam: tab "Per jam" di kartu prakiraan (8 kolom tiap 3 jam: jam, ikon, peluang hujan, suhu) berdampingan dengan tab "N hari".

## 1.67.2
- Warna suhu dihapus (angka & batang prakiraan kembali netral/oranye).
- Halaman cuaca lebih lega: ikon kondisi besar dihapus (bentrok dengan bulan/AQI), jarak suhu-kondisi-keping diperlebar.

## 1.67.1
- Font suhu: Segoe UI Semilight (tidak terlalu tebal).
- Ganti wilayah instan: data tiap wilayah di-cache & dimuat di latar (prefetch); pilihan wilayah langsung menampilkan data tersimpan lalu diperbarui diam-diam. Prakiraan + AQI kini diminta bersamaan. Crossfade 0,38 dtk.
- Perbaikan: titik hijau "langsung" tidak lagi tembus ke menu wilayah / editor.

## 1.67.0
- Satuan suhu hanya lewat Pengaturan (klik angka suhu di popup dihapus).
- Ganti wilayah: crossfade halus dari tampilan lama ke baru.
- Lebih ringan: cahaya/awan memakai sprite ter-cache (bukan membuat brush tiap frame), pena hujan dipakai bersama, dan halaman cuaca statis dirender sekali (cache) sehingga tiap frame hanya efek latar + titik langsung yang digambar.

## 1.66.1
- Font angka suhu (popup & bar) diganti Segoe UI Semibold agar lebih tebal.

## 1.66.0
- Suhu berwarna: biru bila dingin, hijau/kuning sejuk, oranye hangat, merah panas (batang prakiraan, angka suhu popup & bar).
- Satuan suhu Celsius / Fahrenheit / Kelvin: di Pengaturan ("Satuan suhu") atau klik angka suhu besar di popup cuaca.

## 1.65.0
- Efek cuaca lebih nyata: awan bergumpal berlapis, berkas sinar & kilau lensa matahari, bintang jatuh, hujan 3 lapis kedalaman miring searah angin, salju 3 lapis, kilat bercabang, kabut berlapis.

## 1.64.1
- Klik area kosong di popup saat menu wilayah terbuka kini menutup menu.

## 1.64.0
- Langit cuaca lebih gelap + bayangan lembut ke bawah (kontras teks & kartu lebih baik).
- Halaman cuaca dirombak: ikon kondisi besar di kanan suhu, info Terasa / Lembap / Angin berupa keping, penanda "langsung" (titik hijau berdenyut) di samping waktu pembaruan.

## 1.63.5
- Popup tidak lagi menutup sendiri saat pemilih wilayah terbuka dan kursor keluar (ke layar kosong); pemilih menutup otomatis setelah 4 dtk kursor di luar. Klik di luar saat mengetik wilayah membatalkan ketikan dan menutup popup.

## 1.63.4
- Keterbacaan halaman cuaca: bayangan tipis di belakang teks, teks sekunder lebih terang, langit siang sedikit lebih gelap (cerah / berawan / salju / kabut), kartu prakiraan bertinta gelap, batang suhu & pemisah lebih jelas, suhu maks. dibuat tebal, font sedikit lebih besar.

## 1.63.3
- Memilih saran wilayah kini hanya mengisi kolom; wilayah disimpan lewat tombol Simpan (atau Enter).
- Panel pemilih / tambah wilayah mengikuti tema langit cuaca (warna panel diturunkan dari warna langit, aksen putih).

## 1.63.2
- Tambah wilayah: saran nama yang mirip muncul saat mengetik (maks. 3, dengan provinsi / negara). Klik, atau panah atas/bawah + Enter, untuk memilih.

## 1.63.1
- "Tambah wilayah" kini langsung di dalam popup hover (tanpa jendela terpisah): kolom teks berkursor kedip, Enter = simpan, Esc = batal, Ctrl+V tempel, tombol Simpan / Batal. RegionForm.cs dihapus.

## 1.63.0
- Wilayah cuaca ganda: klik nama lokasi di halaman cuaca membuka panel pemilih (lokasi otomatis, wilayah tersimpan dengan centang aktif dan tombol x hapus, "Tambah wilayah"). Maks. 4 wilayah tersimpan.
- Dialog "Tambah wilayah" baru (RegionForm.cs): kotak input bersudut bulat, nama divalidasi ke geokode sebelum disimpan.

## 1.62.2
- Ganti wilayah dari popup hover: klik nama lokasi di halaman cuaca, ketik kota / daerah (atau Otomatis).

## 1.62.1
- Pengaturan > Otomatis: kolom "Wilayah cuaca" (nama kota/daerah; kosong = otomatis). Perubahan dimuat otomatis ~1 dtk setelah mengetik.

## 1.62.0
- Fitur timer/stopwatch/fokus dihapus total (TimerService, WinTheme, halaman jam tangan). Diganti cuaca.
- Tanpa musik: bar menampilkan cuaca (ikon kondisi, "kondisi + lokasi · terendah/tertinggi", suhu besar tipis). Hover membuka popup cuaca. Bisa dimatikan di Pengaturan: "Cuaca saat tanpa musik".
- Halaman kedua popup (geser / titik halaman) = cuaca: lokasi + AQI, suhu besar, kondisi, kartu prakiraan 5 hari (3 hari bila lirik disembunyikan) dengan batang suhu dan titik suhu sekarang. Saat popup di halaman cuaca, bar ikut menampilkan cuaca.
- Tampilan adaptif: langit bergradasi menurut kondisi (cerah, berawan, mendung, kabut, gerimis, hujan, salju, badai) dan siang/malam, dengan efek bergerak (cahaya matahari, bintang, awan hanyut, hujan, salju, kilat lembut, kabut). Ikon cuaca vektor.
- Data: Open-Meteo (tanpa API key), diperbarui tiap 20 menit. Lokasi: lokasi Windows bila diizinkan (Pengaturan Windows > Privasi > Lokasi, termasuk untuk aplikasi desktop); jika tidak, perkiraan dari alamat IP. Kota manual (opsional): nilai string `WeatherCity` di HKCU\Software\IslandBar.
- File baru: Services/WeatherService.cs, WeatherArt.cs. File lama yang boleh dihapus: Services/TimerService.cs, WinTheme.cs.

## 1.61.2
- Layout halaman timer dirapikan: blok isi 168 DIP dipusatkan vertikal; jam, daftar mode, pusher -/+ dan pusher aksi berbagi satu grid (atas jam = atas daftar mode, bawah jam = bawah pusher aksi); jarak antarbaris konsisten.

## 1.61.1
- Fix build CS0136 (nama variabel big/small bentrok di DrawTimerPage).

## 1.61
- Halaman timer bergaya jam tangan analog-digital (tanpa merek): casing persegi membulat dengan baut sudut, indeks lume, sub-dial progres, jarum jam/menit/detik, jendela LCD hitam (jam:menit + detik) dan tombol dorong huruf kapital. Belum mulai = jam nyata; berjalan = jarum menunjukkan sisa/lewat. Bidang LCD Timer bisa diklik lalu diatur dengan - / + atau roda mouse. Bar: ubin mini jam + jendela LCD.

## 1.60
- Halaman timer dirombak bergaya iOS: segmented control dengan jempol meluncur, angka tipis (Segoe UI Light) besar, pemilih jam:menit:detik ala roda (klik angka atas/bawah atau putar roda mouse), cincin tipis, tombol bulat berbingkai cincin (hijau/oranye/merah), putaran stopwatch dengan terbaik/terburuk berwarna. Tombol "Buka aplikasi Jam Windows" dihapus.

## 1.59.1
- Fix build: potongan besar LyricsPopup.cs (OnAnim, Draw, dll.) ikut terhapus oleh patch 68; dipulihkan.

## 1.59
- Halaman timer bergaya aplikasi Jam Windows: tab Timer | Stopwatch | Fokus (ketiganya bisa jalan bersamaan), pemilih jam:menit:detik, cincin progres, stopwatch dengan putaran, sesi Fokus + istirahat, tombol pil, dan tautan "Buka aplikasi Jam Windows" (ms-clock:).
- Catatan: aplikasi Jam Windows tidak punya API publik, jadi timernya tidak dapat disinkronkan dua arah; IslandBar punya timer sendiri.

## 1.58
- Transisi halaman timer dirombak: lapisan musik memudar & bergeser halus sementara halaman timer memudar masuk (in-out sinus 380 ms, jendela fade saling tumpang agar tidak redup di tengah). Bar memakai kurva yang sama (400 ms).
- Latar halaman timer = abu-abu Windows (gelap #2D2D2D / terang #F7F7F7) mengikuti tema Windows, tanpa gambar album; tombol, teks, dan titik halaman ikut tema; aksen = warna aksen sistem Windows (WinTheme.cs).

## 1.57.3
- Halaman timer: latar popup ikut berganti (gradasi warna aksen, hijau saat istirahat) dan bar taskbar berganti ke tampilan Timer (ubin + cincin progres, waktu besar) dengan geser + crossfade; ukuran bar tetap agar transisi bersih.

## 1.57.2
- Timer kini halaman kedua popup hover (Musik | Timer): geser kiri/kanan, klik titik halaman di atas tengah, atau seret mouse horizontal. Tombol jam & panel di area lirik dihapus.

## 1.57
- Fitur baru: Timer hitung mundur (5/10/15/25/45 menit), Stopwatch, dan Pomodoro 25/5 (jeda panjang 15 menit tiap 4 sesi). Dibuka dari menu hover (tombol jam di sebelah tombol Lirik; memakai area lirik); waktu + cincin progres tampil di kanan spektrum bar, kedip + bunyi saat selesai / ganti fase.
- Catatan: bar hanya tampil bila ada musik, jadi timer ikut tampil saat musik aktif.

## 1.56.2
- Animasi buka popup tanpa overshoot (ease-out kuartik, skala 0.90->1) agar fase akhir tidak bergetar.

## 1.56.1
- Batang spectrum meredup/menyala halus saat masuk/keluar idle (tidak tiba-tiba).

## 1.56
- Aksesibilitas popup (AccessibleObject untuk tombol), target klik 44 px tanpa celah mati.
- Lapisan gelap latar popup menyesuaikan luminans cover (teks tetap terbaca di cover terang).
- Label vinyl 52% diameter; arah transisi mengikuti tombol sebelumnya/berikutnya; batang spectrum redup saat dijeda; teks header AntiAliasGridFit.
- Catatan: popup tidak pernah mengambil fokus (NOACTIVATE), jadi cincin fokus keyboard tidak berlaku; kontrol keyboard lewat hotkey global.

## 1.55.5
- Crossfade cover pada label vinyl saat ganti lagu (cover lama memudar ke cover baru).

## 1.55.4
- Fix: latar area judul/artis tidak lagi ikut bergoyang saat transisi; teks header kini lapisan terpisah.

## 1.55.3
- Transisi ganti lagu kini bergeser ke samping (bar: seluruh isi; popup: judul/artis), tetap tergantung opsi Transisi Lagu.

## 1.55.2
- Spectrum: kontras tinggi-rendah lebih besar (RangeDb 34, Contrast 1.5, release lebih cepat).
- Vinyl: label/cover lebih besar (0.46R) dan tanpa lapisan transparan di atas gambar.

## 1.55.1
- Batang spectrum kembali 0.70; vinyl lebih realistis (alur rapat, celah trek, kilau kerucut, label lebih kecil).

## 1.55
- Cover di menu hover kini berupa piringan vinyl yang berputar saat lagu diputar (melambat halus saat dijeda).
- Posisi stereo spectrum lebih sensitif (StereoSpread di AudioVisualizer.cs).
- Batang spectrum sedikit lebih tebal; highlight tombol play/pause memakai CenterColor 36.
