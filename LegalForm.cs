using System.Diagnostics;

namespace IslandBar;

/// <summary>Jendela "Privasi dan lisensi": data yang dibaca / dikirim, sumber data, dan lisensi pihak ketiga. Isinya sejalan dengan PRIVACY.md dan THIRD_PARTY_NOTICES.md.</summary>
internal sealed class LegalForm : Form
{
    static LegalForm? _cur;

    public static void ShowSingle()
    {
        if (_cur is { IsDisposed: false }) { _cur.WindowState = FormWindowState.Normal; _cur.Activate(); return; }
        _cur = new LegalForm();
        _cur.Show();
    }

    readonly RichTextBox _rb = new();
    readonly Font _hf, _bf;

    LegalForm()
    {
        Text = Tr.T("IslandBar — Privasi dan lisensi", "IslandBar — Privacy and licenses");
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(680, 640);
        MinimumSize = new Size(480, 360);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Ui.Bg;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        _bf = new Font("Segoe UI", 10f);
        _hf = new Font("Segoe UI Semibold", 12f);
        _rb.Dock = DockStyle.Fill;
        _rb.ReadOnly = true;
        _rb.BorderStyle = BorderStyle.None;
        _rb.BackColor = Ui.Bg;
        _rb.ForeColor = Ui.Text;
        _rb.Font = _bf;
        _rb.DetectUrls = true;
        _rb.ScrollBars = RichTextBoxScrollBars.Vertical;
        _rb.LinkClicked += (_, e) =>
        {
            try { if (e.LinkText != null && e.LinkText.StartsWith("http", StringComparison.OrdinalIgnoreCase)) Process.Start(new ProcessStartInfo(e.LinkText) { UseShellExecute = true }); } catch { }
        };
        Padding = new Padding(22, 14, 10, 14);
        Controls.Add(_rb);
        Build();
        _rb.Select(0, 0);
        Ui.ThemeChanged += Retheme;
    }

    void Retheme()
    {
        BackColor = Ui.Bg;
        _rb.BackColor = Ui.Bg;
        _rb.ForeColor = Ui.Text;
        _rb.Clear();
        Build();
        _rb.Select(0, 0);
        if (IsHandleCreated) Ui.Dwm(Handle, 20, Ui.Light ? 0 : 1);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Ui.Dwm(Handle, 20, Ui.Light ? 0 : 1);           // bilah judul gelap / terang
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { Ui.ThemeChanged -= Retheme; _hf.Dispose(); _bf.Dispose(); _rb.Dispose(); if (_cur == this) _cur = null; }
        base.Dispose(disposing);
    }

    void Add(string t, Font f, Color c)
    {
        _rb.SelectionStart = _rb.TextLength; _rb.SelectionLength = 0;
        _rb.SelectionFont = f; _rb.SelectionColor = c;
        _rb.AppendText(t + "\n");
    }
    void H(string t) { Add("\n" + t, _hf, Ui.Text); }
    void P(string t) { Add(t, _bf, Ui.Mix(Ui.Text, Ui.Dim, 0.4f)); }

    void Build()
    {
        string ver = typeof(LegalForm).Assembly.GetName().Version?.ToString(3) ?? "";
        Add("IslandBar " + ver, _hf, Ui.Accent);
        P("© 2026 HFA");

        H(Tr.T("Ringkasan privasi", "Privacy summary"));
        P(Tr.T("IslandBar tidak punya akun, tidak memakai analitik atau telemetri, dan tidak menjual atau membagikan data Anda. Pengaturan disimpan hanya di komputer ini. Aplikasi menghubungi layanan luar hanya untuk cuaca, nama wilayah, dan lirik, seperti dijelaskan di bawah.",
               "IslandBar has no account, uses no analytics or telemetry, and never sells or shares your data. Settings are stored on this computer only. The app contacts outside services only for weather, place names and lyrics, as described below."));

        H(Tr.T("Disimpan di komputer ini", "Stored on this computer"));
        P(Tr.T("• Pengaturan, termasuk daftar wilayah cuaca: registri HKCU\\Software\\IslandBar (dihapus saat IslandBar dihapus).\n• Bila \"Mulai bersama Windows\" dinyalakan: entri startup dan jeda startup Windows di registri akun ini, dikembalikan saat opsi dimatikan atau saat IslandBar dihapus.\n• Cuaca terakhir beserta nama wilayahnya (weather.json), catatan galat (apps.log), dan catatan deteksi layar penuh (fullscreen.log, berisi jam, nama aplikasi yang sedang di depan, dan nama aplikasi di bawah kursor saat pil diklik): folder %LOCALAPPDATA%\\IslandBar, tidak dikirim ke mana pun dan dihapus saat IslandBar dihapus.",
               "• Settings, including the saved weather regions: registry HKCU\\Software\\IslandBar (removed when IslandBar is uninstalled).\n• If \"Start with Windows\" is on: a startup entry and the Windows startup delay in this account's registry, restored when the option is turned off or when IslandBar is uninstalled.\n• Last weather with its place name (weather.json), error log (apps.log) and fullscreen-detection log (fullscreen.log, with times, the name of the foreground app, and the name of the app under the cursor when a pill is clicked): folder %LOCALAPPDATA%\\IslandBar, never sent anywhere and removed when IslandBar is uninstalled."));

        H(Tr.T("Dikirim ke layanan luar", "Sent to outside services"));
        P(Tr.T("Setiap layanan otomatis melihat alamat IP Anda, seperti pada permintaan internet biasa.\n• Cuaca dan kualitas udara (Open-Meteo): koordinat semua wilayah tersimpan dan \"lokasi saya\", selama pil cuaca aktif. Pencarian wilayah: nama atau teks yang Anda ketik.\n• Nama wilayah (BigDataCloud): koordinat lokasi Windows komputer ini, untuk \"lokasi saya\" selama pil cuaca aktif, juga dimuat di latar bila wilayah lain dipilih.\n• Perkiraan lokasi dari IP (ipwho.is, lalu ipapi.co): dipakai selama pil cuaca aktif bila lokasi Windows tidak tersedia atau ditolak.\n• Lirik (LRCLIB): judul, artis, album, dan durasi lagu yang diputar, hanya bila Lirik aktif.",
               "Every service automatically sees your IP address, as with any internet request.\n• Weather and air quality (Open-Meteo): the coordinates of all saved regions and \"my location\", while the weather pill is on. Region search: the name or text you type.\n• Place name (BigDataCloud): this computer's Windows location, for \"my location\" while the weather pill is on, also loaded in the background when another region is selected.\n• Location estimate from IP (ipwho.is, then ipapi.co): used while the weather pill is on if Windows location is unavailable or denied.\n• Lyrics (LRCLIB): title, artist, album and duration of the playing song, only while Lyrics is on."));

        H(Tr.T("Dibaca di komputer ini, tidak dikirim", "Read on this computer, never sent"));
        P(Tr.T("• Lagu yang diputar (judul, artis, sampul) dari sesi media Windows.\n• Level audio keluaran untuk spektrum: dianalisis langsung, tidak direkam dan tidak disimpan.\n• Kapan touchpad disentuh, hanya selama popup terbuka, untuk membedakan geseran dari inersianya; posisi jari tidak dibaca dan tidak ada yang disimpan.\n• Aplikasi dan jendela yang sedang di depan, untuk menyembunyikan bar saat layar penuh dan membuka aplikasi pemutar musik.\n• Tombol kiri mouse, hanya untuk mencatat klik di atas pil. Ketikan Anda tidak dipantau; aplikasi hanya mendaftarkan pintasan panah untuk memajukan / memundurkan lagu.\n• Papan klip, hanya saat Anda menempel (Ctrl+V) di kolom pencarian wilayah.\n• Status baterai (dicas atau tidak), untuk mode hemat baterai.\n• Lokasi Windows: izinnya bisa Anda tolak; aplikasi lalu memakai perkiraan dari IP untuk \"lokasi saya\".",
               "• The playing song (title, artist, cover) from the Windows media session.\n• Output audio level for the spectrum: analysed live, never recorded or stored.\n• When the touchpad is touched, only while the popup is open, to tell a swipe from its inertia; finger position is not read and nothing is stored.\n• The foreground app and window, to hide the bar in fullscreen and to open the music player.\n• The left mouse button, only to log clicks on a pill. Your typing is not monitored; the app only registers arrow shortcuts for seeking.\n• The clipboard, only when you paste (Ctrl+V) into the region search box.\n• Battery status (plugged in or not), for battery saver.\n• Windows location: you may deny permission; the app then uses an IP-based estimate for \"my location\"."));

        H(Tr.T("Kendali Anda", "Your controls"));
        P(Tr.T("Matikan pil cuaca di Pengaturan atau lirik lewat tombol Lirik di popup untuk menghentikan permintaan terkait. Tolak izin lokasi Windows untuk tidak memakai lokasi perangkat (perkiraan dari IP tetap dipakai selama pil cuaca aktif). Menghapus IslandBar dari Pengaturan Windows (atau dengan uninstall.bat) ikut menghapus pengaturannya.",
               "Turn off the weather pill in Settings, or lyrics with the Lyrics button in the popup, to stop the related requests. Deny Windows location permission to avoid using the device location (the IP-based estimate is still used while the weather pill is on). Uninstalling IslandBar from Windows Settings (or with uninstall.bat) also removes its settings."));

        H(Tr.T("Sumber data dan lisensi pihak ketiga", "Data sources and third-party licenses"));
        P(Tr.T("• Open-Meteo (cuaca, kualitas udara, pencarian wilayah): data berlisensi CC BY 4.0. Gratis untuk pemakaian non-komersial. https://open-meteo.com/ , lisensi: https://creativecommons.org/licenses/by/4.0/\n• BigDataCloud (nama wilayah dari koordinat): API gratis sisi klien dengan kebijakan pemakaian wajar. https://www.bigdatacloud.com/\n• ipwho.is dan ipapi.co: perkiraan lokasi dari IP (cadangan). https://ipwho.is/ , https://ipapi.co/\n• LRCLIB (lirik tersinkron): layanan komunitas. https://lrclib.net/ . Lirik adalah milik pemegang haknya masing-masing dan hanya ditampilkan untuk pemakaian pribadi.\n• NAudio (spektrum audio, volume): Lisensi MIT, © Mark Heath dan kontributor. https://github.com/naudio/NAudio\n• .NET dan Windows Forms: Lisensi MIT, © .NET Foundation dan kontributor. https://github.com/dotnet/runtime",
               "• Open-Meteo (weather, air quality, region search): data licensed CC BY 4.0. Free for non-commercial use. https://open-meteo.com/ , licence: https://creativecommons.org/licenses/by/4.0/\n• BigDataCloud (place name from coordinates): free client-side API under a fair-use policy. https://www.bigdatacloud.com/\n• ipwho.is and ipapi.co: location estimate from IP (fallback). https://ipwho.is/ , https://ipapi.co/\n• LRCLIB (synced lyrics): community service. https://lrclib.net/ . Lyrics belong to their respective rights holders and are shown for personal use only.\n• NAudio (audio spectrum, volume): MIT License, © Mark Heath and contributors. https://github.com/naudio/NAudio\n• .NET and Windows Forms: MIT License, © .NET Foundation and contributors. https://github.com/dotnet/runtime"));

        H(Tr.T("Merek dagang dan penafian", "Trademarks and disclaimer"));
        P(Tr.T("Spotify, Windows, dan nama produk lain adalah merek dagang pemiliknya masing-masing. IslandBar tidak berafiliasi dengan, disponsori, atau didukung oleh mereka.\n\nPerangkat lunak ini disediakan \"apa adanya\", tanpa jaminan apa pun. Pembuat tidak bertanggung jawab atas kerugian yang timbul dari pemakaiannya. Data cuaca bersifat perkiraan; jangan dijadikan satu-satunya dasar keputusan penting.",
               "Spotify, Windows and other product names are trademarks of their respective owners. IslandBar is not affiliated with, sponsored by or endorsed by them.\n\nThis software is provided \"as is\", without warranty of any kind. The author is not liable for any loss arising from its use. Weather data is an estimate; do not rely on it alone for important decisions."));
    }
}
