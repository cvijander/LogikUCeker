// Logik → Čeker
// U Logiku (Dokumenti, filter: Status = Proknjižen + datumi) prolazi red po red, otvara rezervacije i uzima samo NAŠE:
// Real. status iz NasiStatusi (Spakovano Yandex = MP, Tura 2 = Jakov).
// Takve (proknjižene, aktivno "Štampaj") izvozi u PDF i šalje na Čeker. Veleprodaju i otknjižene preskače. Ništa ne knjiži i ne menja – samo štampa u PDF i zatvara sa "Otkaži".
//
// PAUSE = pauza/nastavak, SCROLL LOCK = prekid.

using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using FlaUI.UIA2;

namespace LogikUCeker;

internal sealed class Podesavanja
{
    public string Url { get; set; } = "https://ceker.jednostavanwebsajt.com/api.php";
    public string Kljuc { get; set; } = "";
    public string Ime { get; set; } = "Logik-PC";
    public string Folder { get; set; } = @"C:\Ceker\Posalji";
    public int PrviRedY { get; set; } = 35;       // koliko piksela od vrha grida je sredina prvog reda (isto kao u AutomationRezToInter)
    public int VisinaReda { get; set; } = 18;     // razmak između redova u gridu
    public int MaksRedova { get; set; } = 60;
    public int IntervalMinuta { get; set; } = 10;   // 0 = samo jedan prolaz pa izlaz (onda ni „▶ Pokreni sada“ ne radi)
    // Ako Logik nije upaljen: program ga sam pokrene i prijavi se (isto kao ProveriSlobodneKolicine).
    // Lozinka se čuva ŠIFROVANA preko Windowsa (DPAPI) – može da je pročita samo tvoj Windows nalog na ovom računaru.
    public bool PokreniLogik { get; set; } = true;
    public string LogikPutanja { get; set; } = @"C:\Program Files (x86)\Logik\FirmA1\firma.exe";
    public string KorisnickoIme { get; set; } = "";
    public string LozinkaZasticena { get; set; } = "";  // 0 = prođi jednom i stani; npr. 5 = ponavljaj na 5 min
    // Mirovanje: prolaz kreće tek kad nisi dirao miš/tastaturu ovoliko sekundi (0 = ne čekaj).
    public int MirovanjeSekundi { get; set; } = 120;
    // Radno vreme: van njega program samo čeka (ne dira Logik). Dani: 1 = ponedeljak … 7 = nedelja.
    public bool RadnoVreme { get; set; } = true;
    public string RadnoVremeOd { get; set; } = "09:00";
    public string RadnoVremeDo { get; set; } = "15:00";
    public List<int> RadniDani { get; set; } = new() { 1, 2, 3, 4, 5 };
    // Ako dirneš računar dok radi: stane i nastavi kad miruje ovoliko sekundi.
    public bool AutoPauza { get; set; } = true;
    public int NastaviPosleSekundi { get; set; } = 30;
    // Koje rezervacije su naše: po Real. statusu (MP = Spakovano Yandex, Jakov = Tura 2) ili po dodatku u broju (lično preuzimanje).
    public List<string> NasiStatusi { get; set; } = new() { "Spakovano Yandex", "Tura 02" };
    public List<string> NasiDodaciUBroju { get; set; } = new();
    // Veleprodaja (test): ako je uključeno, rezervacije sa ovim statusom šalje kao "VP-307979.pdf" – u Čekeru su narandžaste.
    public bool SaljiVeleprodaju { get; set; } = true;
    public int VeleprodajaSvakiProlaz { get; set; } = 1;  // 1 = svaki prolaz, 3 = svaki treći (VP se tokom dana puni)
    // Auto filter: program sam upisuje u filter Dokumenata Real. status (i datume) i klikne Pronađi – za svaki status posebno.
    public bool AutoFilter { get; set; } = true;
    public bool AutoDatum { get; set; } = true;
    public int DanaUnazad { get; set; } = 5;              // Od datuma = danas minus ovoliko dana
    public int RedOdDatuma { get; set; } = 2;             // redni broj reda u filteru (Tip = 0, Broj = 1, Od datuma = 2 …)
    public int RedDoDatuma { get; set; } = 3;
    public int RedTip { get; set; } = 0;
    public string Tip { get; set; } = "Rezervacija";       // u novom Logiku je Tip prazan = svi dokumenti (fakture…)!
    public int RedStatus { get; set; } = 4;
    public string Status { get; set; } = "Proknjižen";    // čekaju pakovanje samo proknjižene (gotove su otknjižene)
    public int RedRealStatus { get; set; } = 17;
    public List<string> VeleprodajaStatusi { get; set; } = new() { "Neverifikovan" };
    // Posle verifikacije VP kolege pakuju – pratimo i "Verifikovan", ali samo današnje (ponedeljkom od petka)
    public bool VpVerifikovanDanas { get; set; } = true;
    public string VpVerifikovanStatus { get; set; } = "Verifikovan";
    // VP rezervacije kojima u komentaru piše "Lično" se NE šalju
    public List<string> VpPreskociDodatke { get; set; } = new() { "licno", "lično" };  // prazno = ne preskače ništa
}

internal static class Program
{
    private static readonly string ConfigPutanja = Path.Combine(AppContext.BaseDirectory, "logik-u-ceker.json");
    private static readonly string LogPutanja = Path.Combine(AppContext.BaseDirectory, "logik-u-ceker.log");
    private static Podesavanja P = new();

    private static async Task Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.Title = "Logik → Čeker";
        IskljuciQuickEdit();   // klik mišem u konzolu inače "zamrzne" program (Select mod)
        P = UcitajPodesavanja();
        SkratiLog();
        Kontrola.AutoPauza = P.AutoPauza;
        Kontrola.NastaviPosleSekundi = Math.Max(3, P.NastaviPosleSekundi);
        Kontrola.Pokreni();
        Pisi("LogikUCeker verzija 11.12. 21:00 (▶ Moje / ▶ Sve sa Čekera; ako filter zapne – restart Logika)", ConsoleColor.White);
        Pisi("PAUSE = pauza/nastavak | SCROLL LOCK = prekid", ConsoleColor.Cyan);
        if (P.AutoPauza) Pisi("Ako dirneš miš/tastaturu dok radi, sam staje i nastavlja kad opet miruje " + Kontrola.NastaviPosleSekundi + " s.", ConsoleColor.Cyan);
        Pisi(P.AutoFilter ? $"Filter u Dokumentima podešavam sam: poslednjih {P.DanaUnazad} dana, Status = {P.Status}, Real. status: {string.Join(", ", P.NasiStatusi)}{(P.SaljiVeleprodaju ? ", " + string.Join(", ", P.VeleprodajaStatusi) + " (VP)" : "")}."
                          : "U Logiku podesi filter u Dokumentima: Status = Proknjižen, Od/Do datuma (Real. status i Partner prazno).", ConsoleColor.Cyan);

        try
        {
            bool prvi = true;
            long zad = 0;   // ▶ zadatak sa Čekera ("Pokreni Logik sada"): 0 = običan prolaz po rasporedu
            do
            {
                if (zad == 0) zad = CekajRadnoVreme();
                // prvi put kreće brzo (ti si ga upravo pokrenuo), posle čeka da računar miruje
                // zadatak sa sajta: i dalje čeka mirovanje (da ti ne otme miš), ali kraće
                int mir = prvi ? Math.Min(10, P.MirovanjeSekundi) : zad > 0 ? Math.Min(P.MirovanjeSekundi, Kontrola.NastaviPosleSekundi) : P.MirovanjeSekundi;
                if (zad > 0)
                {
                    long zid = zad;   // odbrojavanje vidiš u Čekeru: „čekam da niko ne dira računar: 25 s“
                    Kontrola.Odbrojavanje = ost => _ = Ceker.ZadatakJavi(P, zid, "radi", $"čekam da niko ne dira računar: još {ost} s");
                }
                try { Kontrola.CekajMirovanje(mir, zad > 0 ? "▶ Zadatak sa Čekera" : prvi ? "Prvi prolaz" : "Sledeći prolaz"); }
                finally { Kontrola.Odbrojavanje = null; }
                prvi = false;
                SamoMoje = zad > 0 && Ceker.ZadatakTip == "moje";
                Pisi($"=== Prolaz {DateTime.Now:HH:mm}{(zad > 0 ? (SamoMoje ? " (▶ sa Čekera: samo MP + Jakov)" : " (▶ pokrenuto sa Čekera)") : "")} ===", ConsoleColor.Cyan);
                Greska = null; Uspeh = null; VpStatus.Clear(); NeverPun = false;
                if (zad > 0) await Ceker.ZadatakJavi(P, zad, "radi", "radi od " + DateTime.Now.ToString("HH:mm"));
                // dok traje prolaz: na 60 s javi Čekeru „⚙️ radi prolaz“ (inače bi pisalo „nije na vezi“ jer tada ne pita za zadatke)
                string odKad = DateTime.Now.ToString("HH:mm");
                _ = Ceker.Srce(P, null, "⚙️ radi prolaz od " + odKad);
                var otkucaj = new System.Threading.Timer(_ => { _ = Ceker.Srce(P, null, "⚙️ radi prolaz od " + odKad); }, null, 60_000, 60_000);
                try { Kontrola.Radi(true); await Prolaz(); }
                catch (Exception ex) when (ex is not OperationCanceledException && (P.IntervalMinuta > 0 || zad > 0))
                { Greska ??= ex.Message; Pisi("[GREŠKA u prolazu] " + ex.Message + " — probam opet sledeći put.", ConsoleColor.Red); }
                finally { Kontrola.Radi(false); otkucaj.Dispose(); }
                if (zad > 0)
                {
                    await Ceker.ZadatakJavi(P, zad, Greska != null ? "greska" : "gotovo", (Greska ?? Uspeh ?? "gotovo") + " · " + DateTime.Now.ToString("HH:mm"));
                    zad = 0;
                }
                // srce → Čeker na PDA prikaže 🟢 poslednji prolaz / sledeći
                var sledeci = P.IntervalMinuta > 0 ? SledeciRadni(DateTime.Now.AddMinutes(P.IntervalMinuta)) : (DateTime?)null;
                await Ceker.Srce(P, sledeci, Greska != null ? "⚠ " + Greska : (Uspeh ?? ""));
                if (VpStatus.Count > 0) await Ceker.Statusi(P, VpStatus, NeverPun);
                if (Stanje.Neusnimljeno) { Stanje.Sacuvaj(); if (Stanje.Neusnimljeno) Pisi("[PAŽNJA] stanje.json ne mogu da upišem (da li je otvoren u nekom programu?) – čuvam u memoriji, probam opet.", ConsoleColor.Yellow); }
                if (P.IntervalMinuta <= 0) break;
                Pisi($"Sledeći prolaz za {P.IntervalMinuta} min (pa kad računar miruje {P.MirovanjeSekundi} s)… ▶ ili odmah, ako klikneš „Pokreni Logik sada“ na Čekeru.", ConsoleColor.DarkGray);
                Console.Title = $"Logik → Čeker · sledeći u {DateTime.Now.AddMinutes(P.IntervalMinuta):HH:mm}";
                zad = CekajIliZadatak(P.IntervalMinuta * 60_000, "čeka sledeći prolaz");
            } while (true);
        }
        catch (OperationCanceledException) { Pisi("[STOP] Prekinuto (SCROLL LOCK).", ConsoleColor.Yellow); }
        catch (Exception ex) { Pisi("[CRASH] " + ex, ConsoleColor.Red); }

        Console.WriteLine("Pritisni taster za izlaz…");
        Console.ReadKey();
    }

    private static async Task Prolaz(bool restartovan = false)
    {
        var logik = Win.NadjiLogik();
        if (logik == IntPtr.Zero && P.PokreniLogik)
        {
            Pisi("Logik nije upaljen – pokrećem ga i prijavljujem se…", ConsoleColor.Cyan);
            try { PokreniIPrijavi(); } catch (Exception ex) { Pisi("[ERROR] Pokretanje Logika: " + ex.Message, ConsoleColor.Red); }
            logik = Win.NadjiLogik();
        }
        if (logik == IntPtr.Zero)
        {
            Pisi("[ERROR] Ne nalazim Logik prozor. Prozori koje vidim:", ConsoleColor.Red);
            foreach (var w in Win.SviLogikProzori()) Pisi("   " + w, ConsoleColor.Red);
            return;
        }
        Kontrola.Logik = logik;
        Pisi($"Logik: \"{Win.Naslov(logik)}\"", ConsoleColor.Gray);
        var pid = Win.Pid(logik);

        // 1. Dokumenti: ako se već vide navigator+tabela – ne diramo ništa (F5 možda zatvara/otvara).
        //    Ako ne – F5 (= Dokumenti). Da nismo u Sigurnosti (iste vrste prozora) proverava se kasnije:
        //    Tip u filteru Dokumenata mora biti padajući spisak.
        Win.UPrviPlan(logik);
        Kontrola.Sleep(300);
        Win.Polje? nav = Win.Deca(logik).FirstOrDefault(p => p.Klasa == "TInvoiceNavigatorForm" && p.Vidljivo);
        Win.Polje? viewer = Win.Deca(logik).FirstOrDefault(p => p.Klasa == "TInvoiceViewerForm" && p.Vidljivo);
        if (nav == null || viewer == null)
        {
            if (!Win.JeNapred(logik)) { Pisi("[STOP] Logik nije ispred – ne pritiskam F5.", ConsoleColor.Red); return; }
            Pisi("Dokumenti se ne vide – F5…", ConsoleColor.Gray);
            Keyboard.Press(VirtualKeyShort.F5);
            for (int t = 0; t < 15 && (nav == null || viewer == null); t++)
            {
                Kontrola.Sleep(300);
                nav = Win.Deca(logik).FirstOrDefault(p => p.Klasa == "TInvoiceNavigatorForm" && p.Vidljivo);
                viewer = Win.Deca(logik).FirstOrDefault(p => p.Klasa == "TInvoiceViewerForm" && p.Vidljivo);
            }
        }
        if (nav == null || viewer == null)
        {
            var klase = Win.Deca(logik).Where(p => p.Vidljivo && p.Klasa.EndsWith("Form")).Select(p => p.Klasa).Distinct();
            Pisi("  vidljive forme u Logiku: " + string.Join(", ", klase), ConsoleColor.DarkGray);
        }
        if (nav == null || viewer == null) { Pisi("[ERROR] Ne vidim modul Dokumenti. Otvori ih ručno u Logiku (Dokumenti levo) i pokreni ponovo.", ConsoleColor.Red); return; }

        var danas = DateTime.Now.ToString("yyyy-MM-dd");
        var poslatoDanas = Path.Combine(P.Folder, "Poslato", danas);
        var radni = Path.Combine(P.Folder, "Izvoz");
        Directory.CreateDirectory(poslatoDanas);
        Directory.CreateDirectory(radni);
        Stanje.Ucitaj(Path.Combine(P.Folder, "Poslato", "stanje.json"));
        var c = new Brojac();
        brojProlaza++;

        if (!P.AutoFilter)
            await Spisak(pid, logik, nav, viewer, null, poslatoDanas, radni, c);
        else
        {
            // na početku isto kao između statusa: zatvori zaostalu rezervaciju/poruku, Esc, nađi filter iznova
            var filter = SpremiFilter(pid, logik, nav) ?? Win.Deca(nav.H).FirstOrDefault(p => p.Klasa == "TValueListEditor" && p.Vidljivo);
            if (filter == null) { Pisi("[ERROR] Ne vidim filter (TValueListEditor) u Dokumentima.", ConsoleColor.Red); return; }
            if (!string.IsNullOrWhiteSpace(P.Tip) && !Upisi(logik, filter, P.RedTip, P.Tip, "Tip", "TInplaceEditList"))
            {
                Pisi("  … probam ponovo 'Tip' (Esc, ponovo nađi filter)", ConsoleColor.Yellow);
                Kontrola.Sleep(1000);
                filter = SpremiFilter(pid, logik, nav) ?? filter;
                if (!Upisi(logik, filter, P.RedTip, P.Tip, "Tip", "TInplaceEditList"))
                {
                    // Logik je ostao u čudnom stanju (dešava se kad je upaljen od ranije). Sveže pokrenut radi → ugasi ga i pokreni ponovo (jednom).
                    if (!restartovan && P.PokreniLogik && !string.IsNullOrWhiteSpace(P.KorisnickoIme) && !string.IsNullOrWhiteSpace(P.LozinkaZasticena))
                    {
                        Pisi("  … filter ne reaguje – gasim Logik i pokrećem ga ponovo (jednom).", ConsoleColor.Yellow);
                        UgasiLogik((int)pid);
                        await Prolaz(true);
                        return;
                    }
                    Pisi("[ERROR] Ne mogu da postavim Tip = " + P.Tip + " – prekidam prolaz.", ConsoleColor.Red); return;
                }
            }
            if (P.AutoDatum)
            {
                var od = DateTime.Today.AddDays(-Math.Max(0, P.DanaUnazad)).ToString("yyyy-MM-dd");
                Upisi(logik, filter, P.RedOdDatuma, od, "Od datuma");
                Upisi(logik, filter, P.RedDoDatuma, danas, "Do datuma");
            }
            if (!string.IsNullOrWhiteSpace(P.Status) && !Upisi(logik, filter, P.RedStatus, P.Status, "Status"))
            { Pisi("[ERROR] Ne mogu da postavim Status = " + P.Status + " – prekidam prolaz.", ConsoleColor.Red); return; }
            var redom = P.NasiStatusi.ToList();
            bool vpSad = P.SaljiVeleprodaju && !SamoMoje && (brojProlaza - 1) % Math.Max(1, P.VeleprodajaSvakiProlaz) == 0;
            if (SamoMoje) Pisi("(▶ sa Čekera: samo moje – MP i Jakov, veleprodaja preskočena)", ConsoleColor.DarkGray);
            if (vpSad) redom.AddRange(P.VeleprodajaStatusi);
            else if (P.SaljiVeleprodaju) Pisi($"(veleprodaja ovaj put preskočena – proverava se svaki {P.VeleprodajaSvakiProlaz}. prolaz)", ConsoleColor.DarkGray);
            try
            {
                bool prvi = true;
                foreach (var st in redom)
                {
                    Kontrola.Checkpoint();
                    if (!prvi) filter = SpremiFilter(pid, logik, nav) ?? filter;
                    prvi = false;
                    if (!UpisiOpet(logik, filter, P.RedRealStatus, st, "Real. status"))
                    { Pisi($"[ERROR] Ne mogu da upišem Real. status = {st} – preskačem ga (da ne bih prolazio kroz sve rezervacije).", ConsoleColor.Red); continue; }
                    Pisi($"--- Real. status: {st} ---", ConsoleColor.Cyan);
                    await Spisak(pid, logik, nav, viewer, st, poslatoDanas, radni, c);
                    if (P.VeleprodajaStatusi.Any(v => IstiStatus(v, st)) && IstiStatus(st, "Neverifikovan")) NeverPun = PunSpisak;
                }
                if (vpSad && P.VpVerifikovanDanas && P.AutoDatum && !string.IsNullOrWhiteSpace(P.VpVerifikovanStatus))
                {
                    Kontrola.Checkpoint();
                    filter = SpremiFilter(pid, logik, nav) ?? filter;
                    var dan = DateTime.Today;
                    var odV = dan.DayOfWeek == DayOfWeek.Monday ? dan.AddDays(-3) : dan.DayOfWeek == DayOfWeek.Sunday ? dan.AddDays(-2) : dan;
                    if (UpisiOpet(logik, filter, P.RedOdDatuma, odV.ToString("yyyy-MM-dd"), "Od datuma")
                        && UpisiOpet(logik, filter, P.RedRealStatus, P.VpVerifikovanStatus, "Real. status"))
                    {
                        Pisi($"--- Real. status: {P.VpVerifikovanStatus} (VP, od {odV:dd.MM.}) ---", ConsoleColor.Cyan);
                        await Spisak(pid, logik, nav, viewer, P.VpVerifikovanStatus, poslatoDanas, radni, c);
                    }
                    else Pisi($"[ERROR] Ne mogu da podesim filter za {P.VpVerifikovanStatus} – preskačem.", ConsoleColor.Red);
                }
            }
            finally
            {
                try { filter = SpremiFilter(pid, logik, nav) ?? filter; Upisi(logik, filter, P.RedRealStatus, "", "Real. status"); } catch { }   // vrati filter kako je bio (prazan Real. status)
            }
        }

        Pisi($"Gotovo: otvoreno {c.Otvoreno}, novih {c.Poslato}, izmenjenih {c.Izmenjeno}, bez izmena {c.BezIzmena}, nije naše {c.Preskoceno}.", ConsoleColor.Cyan);
        Uspeh = $"novih {c.Poslato} · izmenjenih {c.Izmenjeno} · bez izmena {c.BezIzmena}";
        if (c.Poslato > 0) Console.Beep(900, 200);
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern IntPtr GetStdHandle(int h);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern bool GetConsoleMode(IntPtr h, out uint m);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern bool SetConsoleMode(IntPtr h, uint m);
    private static void IskljuciQuickEdit()
    {
        try
        {
            var h = GetStdHandle(-10);                                   // STD_INPUT_HANDLE
            if (GetConsoleMode(h, out var m)) SetConsoleMode(h, (m & ~0x0040u) | 0x0080u);   // bez QUICK_EDIT, uz EXTENDED_FLAGS
        }
        catch { }
    }

    private static bool URadnomVremenu(DateTime t)
    {
        if (!P.RadnoVreme) return true;
        int dan = t.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)t.DayOfWeek;
        if (!P.RadniDani.Contains(dan)) return false;
        var od = TimeSpan.TryParse(P.RadnoVremeOd, out var a) ? a : new TimeSpan(9, 0, 0);
        var @do = TimeSpan.TryParse(P.RadnoVremeDo, out var b) ? b : new TimeSpan(15, 0, 0);
        return t.TimeOfDay >= od && t.TimeOfDay < @do;
    }

    // Vraća id zadatka ako je za vreme čekanja stiglo „▶ Pokreni Logik sada“ sa Čekera (onda radi i van radnog vremena), inače 0.
    private static long CekajRadnoVreme()
    {
        if (URadnomVremenu(DateTime.Now)) return 0;
        Pisi($"[VAN RADNOG VREMENA] Radim {P.RadnoVremeOd}–{P.RadnoVremeDo} (dani {string.Join(",", P.RadniDani)}; 1 = pon). Čekam… (\"RadnoVreme\": false = radi uvek; ▶ sa Čekera radi odmah)", ConsoleColor.DarkGray);
        while (!URadnomVremenu(DateTime.Now))
        {
            Console.Title = $"Logik → Čeker · van radnog vremena (radi od {P.RadnoVremeOd})";
            long z = CekajIliZadatak(30_000, "van radnog vremena");
            if (z > 0) return z;
        }
        Pisi("[RADNO VREME] Krećem.", ConsoleColor.Cyan);
        return 0;
    }

    // Čeka ms, a na svakih ~20 s pita Čeker ima li „▶ Pokreni sada“. Vraća id zadatka (i prekida čekanje) ili 0.
    private static DateTime zadnjePitanje = DateTime.MinValue;
    private static long CekajIliZadatak(int ms, string stanje)
    {
        var kraj = DateTime.Now.AddMilliseconds(ms);
        while (true)
        {
            if (string.IsNullOrWhiteSpace(P.Kljuc)) { Kontrola.Sleep(Math.Max(0, (int)(kraj - DateTime.Now).TotalMilliseconds)); return 0; }
            if ((DateTime.Now - zadnjePitanje).TotalSeconds >= 20)
            {
                zadnjePitanje = DateTime.Now;
                long z = Ceker.ZadatakUzmi(P, stanje);
                if (z > 0) { Pisi("[▶ ČEKER] Stigao zahtev „Pokreni Logik sada“ — krećem.", ConsoleColor.Green); try { Console.Beep(1000, 120); } catch { } return z; }
            }
            var ostalo = (kraj - DateTime.Now).TotalMilliseconds;
            if (ostalo <= 0) return 0;
            Kontrola.Sleep((int)Math.Min(ostalo, 1000));
        }
    }

    private static int brojProlaza;
    private sealed class Brojac { public int Otvoreno, Poslato, Preskoceno, BezIzmena, Izmenjeno; }

    // Navigator/Viewer klase su ISTE u svim modulima (Sigurnost, Partneri, Dokumenti…)!
    // Zato prihvatamo samo ako je na ekranu naslov "Dokumenti - Upravljanje dokumentima".
    private static (Win.Polje? nav, Win.Polje? viewer) NadjiDokumente(IntPtr logik)
    {
        var deca = Win.Deca(logik);
        bool dokumenti = deca.Any(p => p.Vidljivo && p.Tekst.Contains("Upravljanje dokumentima", StringComparison.OrdinalIgnoreCase));
        if (!dokumenti)
        {
            // naslov modula možda nije Win32 tekst – probaj preko UIA
            try
            {
                using var uia = new UIA2Automation();
                dokumenti = uia.FromHandle(logik).FindFirstDescendant(cf => cf.ByName("Dokumenti - Upravljanje dokumentima")) != null;
            }
            catch { }
        }
        if (!dokumenti) return (null, null);
        return (deca.FirstOrDefault(p => p.Klasa == "TInvoiceNavigatorForm" && p.Vidljivo),
                deca.FirstOrDefault(p => p.Klasa == "TInvoiceViewerForm" && p.Vidljivo));
    }

    // Levo u Logiku: "Dokumenti" (ne Ctrl+F5 – kod nas ta prečica otvara nešto drugo).
    private static bool KlikniDokumenti(IntPtr logik)
    {
        try
        {
            using var uia = new UIA2Automation();
            var w = uia.FromHandle(logik);
            var el = w.FindAllDescendants(cf => cf.ByName("Dokumenti")).FirstOrDefault(e => !e.IsOffscreen && e.BoundingRectangle.Width > 0);
            if (el == null)
            {
                // rezerva: Win32 kontrola sa tekstom "Dokumenti"
                var p = Win.Deca(logik).FirstOrDefault(x => x.Vidljivo && x.Tekst.Replace("&", "") == "Dokumenti");
                if (p == null) return false;
                var tc = new Point((p.R.Left + p.R.Right) / 2, (p.R.Top + p.R.Bottom) / 2);
                Mouse.MoveTo(tc); Mouse.Click(tc);
                return true;
            }
            var r = el.BoundingRectangle;
            var t = new Point(r.Left + r.Width / 2, r.Top + r.Height / 2);
            Mouse.MoveTo(t); Mouse.Click(t);
            return true;
        }
        catch { return false; }
    }

    // Upisuje vrednost u red filtera (TValueListEditor) – SAMO MIŠEM + direktan upis u polje (bez strelica i F-tastera).
    // Delphi tabela: prvi klik izabere ćeliju, drugi klik (na već izabranu) otvori polje za izmenu.
    // Visinu reda merimo jednom (iz polja za izmenu u prvom redu) i pamtimo.
    private static readonly Dictionary<IntPtr, (int t0, int korak)> Mera = new();

    private static Win.Polje? Editor(Win.Polje filter) =>
        Win.Deca(filter.H).FirstOrDefault(p => p.Klasa.StartsWith("TInplaceEdit") && p.Vidljivo);

    // Klikne ćeliju; ako se polje za izmenu ne pojavi na očekivanoj visini (yOd..yDo), sačeka i klikne još jednom.
    private static Win.Polje? OtvoriPolje(IntPtr logik, Win.Polje filter, Point t, int? yOcekivano)
    {
        for (int pokusaj = 0; pokusaj < 3; pokusaj++)
        {
            Win.UPrviPlan(logik);
            Mouse.MoveTo(t); Mouse.Click(t);
            Kontrola.Sleep(400);
            var ed = Editor(filter);
            if (ed != null && (yOcekivano == null || Math.Abs(ed.R.Top - yOcekivano.Value) <= 3)) return ed;
            Kontrola.Sleep(500);   // da drugi klik ne bude dupli klik
        }
        return null;
    }

    // Ako je Logik izbacio poruku (npr. "Broj stavki … veći od 150000"), klikni U redu.
    private static void ZatvoriUpozorenja(IntPtr logik)
    {
        var pid = Win.Pid(logik);
        for (int i = 0; i < 3; i++)
        {
            var d = Win.NadjiProzor(pid, "#32770");
            if (d == IntPtr.Zero || !Win.IsWindowVisible(d)) return;
            var tekst = string.Join(" ", Win.Deca(d).Select(p => p.Tekst).Where(t => t.Length > 0));
            if (tekst.Contains("Save", StringComparison.OrdinalIgnoreCase) || tekst.Contains("Sačuvaj", StringComparison.OrdinalIgnoreCase)) return;   // Save As nije poruka
            Pisi($"  (Logik poruka: \"{tekst}\" → U redu)", ConsoleColor.DarkGray);
            if (!Win.Klikni(d, "U redu") && !Win.Klikni(d, "OK")) Win.Zatvori(d);
            Kontrola.Sleep(400);
        }
    }

    // Posle spiska: ako je zakasnela rezervacija ostala otvorena ili je fokus u tabeli – očisti, pa ponovo nađi filter i izmeri ga
    private static Win.Polje? SpremiFilter(uint pid, IntPtr logik, Win.Polje nav)
    {
        for (int k = 0; k < 3; k++)
        {
            var kasni = Win.Cekaj(pid, "TReservationDetailForm", null, 1200);
            if (kasni == IntPtr.Zero) break;
            Pisi("  (ostala otvorena rezervacija posle spiska – zatvaram)", ConsoleColor.DarkGray);
            ZatvoriRez(kasni); Kontrola.Sleep(600);
        }
        Win.UPrviPlan(logik); Kontrola.Sleep(300);
        if (Win.JeNapred(logik)) { Keyboard.Type(VirtualKeyShort.ESCAPE); Kontrola.Sleep(300); }
        ZatvoriUpozorenja(logik); Kontrola.Sleep(500);
        var f = Win.Deca(nav.H).FirstOrDefault(p => p.Klasa == "TValueListEditor" && p.Vidljivo);
        if (f != null) Mera.Remove(f.H);
        else Pisi("  [PAŽNJA] posle spiska ne vidim filter (TValueListEditor).", ConsoleColor.Yellow);
        return f;
    }

    // Ako upis ne uspe (npr. ostao otvoren neki prozor/editor): Esc, zatvori poruke, sačekaj i probaj još jednom
    private static bool UpisiOpet(IntPtr logik, Win.Polje filter, int red, string tekst, string naziv)
    {
        if (Upisi(logik, filter, red, tekst, naziv)) return true;
        Pisi($"  … probam ponovo '{naziv}' (Esc i ispočetka)", ConsoleColor.Yellow);
        Win.UPrviPlan(logik); Kontrola.Sleep(300);
        if (Win.JeNapred(logik)) { Keyboard.Type(VirtualKeyShort.ESCAPE); Kontrola.Sleep(400); }
        ZatvoriUpozorenja(logik); Kontrola.Sleep(800);
        Mera.Remove(filter.H);                                   // izmeri red ponovo
        return Upisi(logik, filter, red, tekst, naziv);
    }

    // Fajl ponekad još drži Logik/antivirus ("user-mapped section open") – pokušaj više puta, ne ruši prolaz
    private static bool Probaj(Action a, string sta)
    {
        for (int k = 0; k < 12; k++)
        {
            try { a(); return true; }
            catch (IOException) when (k < 11) { Thread.Sleep(500); }
            catch (IOException ex) { Pisi($"  [PAŽNJA] {sta}: {ex.Message}", ConsoleColor.Yellow); return false; }
            catch (UnauthorizedAccessException) when (k < 11) { Thread.Sleep(500); }
            catch (UnauthorizedAccessException ex) { Pisi($"  [PAŽNJA] {sta}: {ex.Message}", ConsoleColor.Yellow); return false; }
        }
        return false;
    }

    private static bool Upisi(IntPtr logik, Win.Polje filter, int red, string tekst, string naziv, string? mora = null)
    {
        ZatvoriUpozorenja(logik);
        Win.UPrviPlan(logik);
        Kontrola.Sleep(150);
        var r = filter.R;
        int x = r.Left + (r.Right - r.Left) * 3 / 4;

        if (!Mera.TryGetValue(filter.H, out var m))
        {
            var ed0 = OtvoriPolje(logik, filter, new Point(x, r.Top + 7), null);   // prvi red (Tip)
            if (ed0 == null) { Pisi($"  [STOP] ne mogu da otvorim polje u filteru ({naziv}) – ne kucam ništa.", ConsoleColor.Red); return false; }
            m = (ed0.R.Top, ed0.R.Bottom - ed0.R.Top + 1);
            Mera[filter.H] = m;
            Pisi($"  (filter: prvi red y={m.t0}, visina reda {m.korak})", ConsoleColor.DarkGray);
        }

        int ocekivano = m.t0 + red * m.korak;
        var ed = OtvoriPolje(logik, filter, new Point(x, ocekivano + m.korak / 2), ocekivano);
        if (ed == null)
        {
            var e = Editor(filter);
            Pisi($"  [STOP] nisam na pravom redu za '{naziv}' (polje y={e?.R.Top.ToString() ?? "nema"}, očekivano {ocekivano}) – ne kucam ništa.", ConsoleColor.Red);
            return false;
        }
        if (mora != null && ed.Klasa != mora)
        {   // Tip u Dokumentima je padajući spisak; ako nije – nismo u Dokumentima
            Pisi($"  [STOP] polje '{naziv}' nije {mora} (već {ed.Klasa}) – ovo verovatno nisu Dokumenti. Ne kucam ništa.", ConsoleColor.Red);
            return false;
        }
        if (!Win.FokusU(logik, filter.H))
        { Pisi($"  [STOP] fokus nije u filteru ({naziv}) – ne kucam ništa.", ConsoleColor.Red); return false; }

        Win.UpisiTekst(ed.H, tekst);                               // tekst direktno u polje
        Kontrola.Sleep(150);
        var procitano = Win.Deca(filter.H).FirstOrDefault(p => p.H == ed.H)?.Tekst ?? "?";
        // NE Enter – Enter u filteru Logika = Pronađi (sa pola popunjenim filterom → "više od 150000 stavki").
        // Tab samo prebaci fokus dalje; polje se zatvori i vrednost se upiše u filter.
        Keyboard.Press(VirtualKeyShort.TAB);
        Kontrola.Sleep(400);
        ZatvoriUpozorenja(logik);
        bool ok = procitano.Equals(tekst, StringComparison.OrdinalIgnoreCase);
        Pisi($"filter {naziv} (red {red}) = \"{tekst}\" → polje: \"{procitano}\" {(ok ? "OK" : "NE SLAŽE SE")}", ok ? ConsoleColor.DarkGray : ConsoleColor.Yellow);
        return ok;
    }

    // Pronađi + red po red za trenutni filter.
    private static async Task Spisak(uint pid, IntPtr logik, Win.Polje nav, Win.Polje viewer, string? status, string poslatoDanas, string radni, Brojac c)
    {
        Win.SetForegroundWindow(logik);
        if (!Win.Klikni(nav.H, "Pronađi")) { Pisi("[ERROR] Ne mogu da kliknem 'Pronađi'.", ConsoleColor.Red); return; }
        Pisi("Pronađi – čekam spisak…", ConsoleColor.Gray);
        Kontrola.Sleep(2500);

        var grid = Win.Deca(viewer.H).FirstOrDefault(p => p.Klasa == "TDBGrid" && p.Vidljivo);
        if (grid == null) { Pisi("[ERROR] Ne vidim tabelu u Dokumentima.", ConsoleColor.Red); return; }

        var vidjeni = new HashSet<string>();

        // 2. Red po red: dvoklik → rezervacija
        PunSpisak = false;
        // Koliko redova staje na ekran; posle toga tabela se "pomera": klik na poslednji vidljivi red → strelica dole → dvoklik na isto mesto
        int vidljivih = Math.Max(1, (grid.R.Bottom - 10 - (grid.R.Top + P.PrviRedY)) / P.VisinaReda + 1);
        int maks = Math.Max(P.MaksRedova, 400);
        for (int i = 0; i < maks; i++)
        {
            Kontrola.Checkpoint();
            var tacka = new Point(grid.R.Left + 50, grid.R.Top + P.PrviRedY + Math.Min(i, vidljivih - 1) * P.VisinaReda);

            Win.SetForegroundWindow(logik);
            Kontrola.Sleep(150);
            if (i >= vidljivih)
            {
                if (i == vidljivih) Pisi($"(tabela ima više od {vidljivih} redova – idem dalje strelicom dole)", ConsoleColor.DarkGray);
                Mouse.MoveTo(tacka); Mouse.Click(tacka);            // izaberi poslednji vidljivi red (prethodna rezervacija)
                Kontrola.Sleep(200);
                if (!Win.JeNapred(logik)) { Kontrola.Checkpoint(); Win.SetForegroundWindow(logik); Kontrola.Sleep(300); }
                Keyboard.Type(VirtualKeyShort.DOWN);                // sledeći red; tabela se pomeri, izabrani ostaje dole
                Kontrola.Sleep(300);
            }
            Mouse.MoveTo(tacka);
            Mouse.DoubleClick(tacka);

            var rez = Win.Cekaj(pid, "TReservationDetailForm", null, 4000);
            if (rez == IntPtr.Zero) { Pisi($"Red {i + 1}: nema rezervacije – kraj spiska.", ConsoleColor.Gray); PunSpisak = true; break; }
            c.Otvoreno++;
            Kontrola.Sleep(400);

            var broj = ProcitajBroj(rez);
            if (broj == null) { Pisi($"Red {i + 1}: ne mogu da pročitam broj – zatvaram.", ConsoleColor.Yellow); ZatvoriRez(rez); continue; }
            if (!vidjeni.Add(broj)) { Pisi($"{broj} se ponovio – kraj spiska.", ConsoleColor.Gray); ZatvoriRez(rez); PunSpisak = true; break; }

            var ime = broj.Split('/')[0] + ".pdf";          // 307966/26/1 → 307966.pdf
            var (nasa, zasto) = DaLiJeNasa(rez);
            if (!nasa && P.SaljiVeleprodaju && (P.VeleprodajaStatusi.Any(v => IstiStatus(zasto, v)) || (P.VpVerifikovanDanas && IstiStatus(zasto, P.VpVerifikovanStatus))))
            {
                // "Lično" piše u komentaru (ili broju) – gledamo sva tekst polja na formi rezervacije
                var licno = Win.Deca(rez).Where(p => p.Klasa is "TDBEdit" or "TDBMemo" or "TMemo" or "TDBRichEdit")
                    .Select(p => p.Tekst).FirstOrDefault(t => P.VpPreskociDodatke.Any(d =>
                        Regex.IsMatch(t, @"(?<!\p{L})" + Regex.Escape(d) + @"(?!\p{L})", RegexOptions.IgnoreCase)));
                if (licno != null)
                {
                    Pisi($"{broj}: VP lično preuzimanje (\"{licno.Trim()}\") – preskačem.", ConsoleColor.DarkGray);
                    c.Preskoceno++; ZatvoriRez(rez); continue;
                }
                ime = "VP-" + ime;                              // veleprodaja → u Čekeru narandžasto
                VpStatus[ime] = zasto;                          // Neverifikovan / Verifikovan → Čeker zna šta je već spakovano
                nasa = true;
            }
            if (!nasa)
            {
                Pisi($"{broj}: {zasto} – nije naša, preskačem.", ConsoleColor.DarkGray);
                c.Preskoceno++; ZatvoriRez(rez); continue;
            }
            var stampaj = Win.Dugme(rez, "Štampaj");
            if (stampaj == null || !stampaj.Aktivno)
            {
                Pisi($"{broj}: otknjižena (već obrađena) – preskačem.", ConsoleColor.DarkGray);
                c.Preskoceno++; ZatvoriRez(rez); continue;
            }
            // 3. Štampaj → U redu → Prikaz za štampu → Datoteka → Izvezi... → Save As
            var pdf = Path.Combine(radni, ime);
            if (IzveziPdf(pid, rez, pdf))
            {
                // Da li se sadržaj promenio od poslednjeg slanja? (poredimo tekst PDF-a, ne bajtove – PDF ima i vreme izvoza)
                var tekst = Otisak.Tekst(pdf);
                var vp = ime.StartsWith("VP-");
                var otisak = Otisak.Hash(tekst, vp);
                var ranije = Stanje.Daj(broj);
                // Hash(ranije.Tekst): stari zapis preračunat po novim pravilima (npr. bez datuma štampe) – da promena pravila ne napravi lažne izmene
                if (ranije != null && (ranije.Otisak == otisak || (!string.IsNullOrEmpty(ranije.Tekst) && Otisak.Hash(ranije.Tekst, vp) == otisak)))
                {
                    if (ranije.Otisak != otisak) Stanje.Upamti(broj, otisak, tekst);
                    Probaj(() => File.Delete(pdf), "brisanje PDF-a");
                    c.BezIzmena++;
                    Pisi($"= {broj}: bez izmena od {ranije.Vreme:dd.MM. HH:mm}", ConsoleColor.DarkGray);
                }
                else
                {
                    var (ok, poruka) = await Ceker.Posalji(P, pdf);
                    if (ok)
                    {
                        var cilj = Path.Combine(poslatoDanas, ime);
                        if (File.Exists(cilj)) cilj = Path.Combine(poslatoDanas, $"{Path.GetFileNameWithoutExtension(ime)}_{DateTime.Now:HHmmss}.pdf");
                        Probaj(() => File.Move(pdf, cilj), "premeštanje PDF-a u Poslato");
                        Stanje.Upamti(broj, otisak, tekst);
                        if (ranije == null) { c.Poslato++; Pisi($"✓ {broj} → Čeker ({poruka})", ConsoleColor.Green); }
                        else
                        {
                            c.Izmenjeno++;
                            Pisi($"⚠ {broj}: IZMENJENA u Logiku (od {ranije.Vreme:dd.MM. HH:mm}) → nova verzija na Čekeru ({poruka})", ConsoleColor.Yellow);
                            if (ranije.Tekst.Length > 0) Pisi("   razlika: " + Otisak.Razlika(ranije.Tekst, tekst), ConsoleColor.Yellow);
                            Console.Beep(700, 300);
                        }
                    }
                    else Pisi($"✗ {broj}: {poruka} – PDF ostaje u {radni}", ConsoleColor.Red);
                }
            }
            ZatvoriRez(rez);
        }

    }

    // "Tura 2" = "Tura 02" = "tura  2" (Logik piše Tura 02)
    private static string NormStatus(string s) => Regex.Replace(Regex.Replace(s.Trim(), @"\s+", " "), @"\b0+(\d)", "$1").ToLowerInvariant();
    internal static bool IstiStatus(string a, string b) => NormStatus(a) == NormStatus(b);

    // Naša je ako Real. status (TDBComboBox) odgovara NasiStatusi, ili ako polje broja ima dodatak tipa "Licno".
    private static (bool nasa, string zasto) DaLiJeNasa(IntPtr rez)
    {
        var deca = Win.Deca(rez);
        var statusi = deca.Where(p => p.Klasa == "TDBComboBox").Select(p => p.Tekst).ToList();
        var status = statusi.FirstOrDefault(t => P.NasiStatusi.Any(n => IstiStatus(t, n)));
        if (status != null) return (true, status);

        var brojPolje = deca.Where(p => p.Klasa == "TDBEdit").Select(p => p.Tekst)
                            .FirstOrDefault(t => Regex.IsMatch(t, @"^\d+/\d{2}/\d+"));
        if (brojPolje != null && P.NasiDodaciUBroju.Any(d => brojPolje.Contains(d, StringComparison.OrdinalIgnoreCase)))
            return (true, "lično preuzimanje");

        var realStatus = statusi.FirstOrDefault(t => t.Length > 0 && !t.Contains("Prevoz", StringComparison.OrdinalIgnoreCase)) ?? "?";
        return (false, realStatus);
    }

    // Broj može imati dodatak, npr. "307975/26/1 Licno" – uzimamo samo "307975/26/1".
    private static string? ProcitajBroj(IntPtr rez) =>
        Win.Deca(rez).Where(p => p.Klasa == "TDBEdit")
           .Select(p => Regex.Match(p.Tekst, @"^(\d+/\d{2}/\d+)"))
           .Where(m => m.Success).Select(m => m.Groups[1].Value).FirstOrDefault();

    private static bool IzveziPdf(uint pid, IntPtr rez, string pdf)
    {
        if (File.Exists(pdf) && !Probaj(() => File.Delete(pdf), "brisanje starog PDF-a")) return false;

        if (!Win.Klikni(rez, "Štampaj")) { Pisi("  ne mogu da kliknem 'Štampaj'", ConsoleColor.Red); return false; }
        var stampanje = Win.Cekaj(pid, "TDocumentReportForm", null, 5000);
        if (stampanje == IntPtr.Zero) { Pisi("  nije se otvorilo 'Štampanje dokumenta'", ConsoleColor.Red); return false; }
        Kontrola.Sleep(300);
        Win.Klikni(stampanje, "U redu");

        var prikaz = Win.Cekaj(pid, "TPrintPreviewForm", null, 15000);
        if (prikaz == IntPtr.Zero) { Pisi("  nije se otvorio 'Prikaz za štampu'", ConsoleColor.Red); return false; }
        Kontrola.Sleep(800);

        try
        {
            if (!OtvoriIzvezi(prikaz)) { Pisi("  ne mogu da otvorim Datoteka → Izvezi...", ConsoleColor.Red); return false; }

            var saveAs = Win.Cekaj(pid, "#32770", null, 5000);
            if (saveAs == IntPtr.Zero) { Pisi("  nije se otvorio Save As", ConsoleColor.Red); return false; }
            Kontrola.Sleep(300);

            var tip = Win.Deca(saveAs).FirstOrDefault(p => p.Klasa == "ComboBox" && p.Tekst.Contains("PDF", StringComparison.OrdinalIgnoreCase));
            if (tip == null) Pisi("  upozorenje: 'Save as type' nije PDF", ConsoleColor.Yellow);

            var polje = Win.Deca(saveAs).FirstOrDefault(p => p.Klasa == "Edit" && p.Vidljivo);
            if (polje == null) { Pisi("  ne vidim polje 'File name'", ConsoleColor.Red); Win.Klikni(saveAs, "Cancel"); return false; }
            Win.UpisiTekst(polje.H, pdf);
            Kontrola.Sleep(200);
            Win.Klikni(saveAs, "Save");

            // čekamo da PDF stvarno nastane i da prestane da raste
            var sw = Stopwatch.StartNew(); long pre = -1;
            while (sw.ElapsedMilliseconds < 20000)
            {
                Kontrola.Sleep(400);
                if (!File.Exists(pdf)) continue;
                var vel = new FileInfo(pdf).Length;
                if (vel > 0 && vel == pre) return true;
                pre = vel;
            }
            Pisi("  PDF se nije pojavio", ConsoleColor.Red);
            return false;
        }
        finally
        {
            Win.Zatvori(prikaz);
            Win.CekajZatvaranje(prikaz, 3000);
        }
    }

    // Meni u prikazu za štampu: Datoteka → Izvezi... (prvo preko FlaUI, a ako ne uspe – tastatura: Alt, ↓, ↓, Enter)
    private static bool OtvoriIzvezi(IntPtr prikaz)
    {
        Win.SetForegroundWindow(prikaz);
        Kontrola.Sleep(200);
        try
        {
            using var uia = new UIA2Automation();
            var w = uia.FromHandle(prikaz).AsWindow();
            var datoteka = w.FindFirstDescendant(cf => cf.ByName("Datoteka"))?.AsMenuItem();
            if (datoteka != null)
            {
                datoteka.Click();
                Kontrola.Sleep(300);
                var izvezi = uia.GetDesktop().FindFirstDescendant(cf => cf.ByName("Izvezi..."))?.AsMenuItem();
                if (izvezi != null) { izvezi.Click(); return true; }
                Keyboard.Press(VirtualKeyShort.ESCAPE);
            }
        }
        catch { /* pada na tastaturu */ }

        Win.SetForegroundWindow(prikaz);
        Kontrola.Sleep(150);
        Keyboard.Press(VirtualKeyShort.ALT); Kontrola.Sleep(150);
        Keyboard.Press(VirtualKeyShort.DOWN); Kontrola.Sleep(150);   // otvara Datoteka, označeno "Štampaj..."
        Keyboard.Press(VirtualKeyShort.DOWN); Kontrola.Sleep(150);   // "Izvezi..."
        Keyboard.Press(VirtualKeyShort.RETURN);
        return true;
    }

    private static void ZatvoriRez(IntPtr rez)
    {
        if (!Win.IsWindow(rez)) return;
        Win.Klikni(rez, "Otkaži");
        if (!Win.CekajZatvaranje(rez, 3000))
        {
            Pisi("[STOP] Rezervacija se nije zatvorila – proveri ekran (možda je iskočio neki dijalog).", ConsoleColor.Red);
            throw new OperationCanceledException();
        }
        Kontrola.Sleep(300);
    }

    // Pokretanje + prijava – isti postupak kao u ProveriSlobodneKolicine (koji već radi mesecima):
    // firma.exe → glavni prozor → Ctrl+F5 → prozor "Prijava" → Edit[0] = lozinka, Edit[1] = korisnik, Button[1] = potvrda.
    // Zatvori Logik: prvo lepo (kao X), pa ako posle 8 s još radi – ugasi proces. Program samo čita i snima PDF-ove, ništa ne menja u Logiku.
    private static void UgasiLogik(int pid)
    {
        try
        {
            using var pr = System.Diagnostics.Process.GetProcessById(pid);
            pr.CloseMainWindow();
            if (!pr.WaitForExit(8000)) { pr.Kill(); pr.WaitForExit(5000); }
            Pisi($"  Logik ugašen (PID {pid}).", ConsoleColor.Gray);
        }
        catch (Exception ex) { Pisi("  [PAŽNJA] gašenje Logika: " + ex.Message, ConsoleColor.Yellow); }
        Kontrola.Sleep(3000);
    }

    private static void PokreniIPrijavi()
    {
        if (!File.Exists(P.LogikPutanja)) throw new Exception("nema " + P.LogikPutanja + " (LogikPutanja u json-u)");
        if (string.IsNullOrWhiteSpace(P.KorisnickoIme) || string.IsNullOrWhiteSpace(P.LozinkaZasticena))
            throw new Exception("nisu podešeni korisnik/lozinka (pokreni program ručno jednom da ih unese)");
        var lozinka = Tajna.Otkljucaj(P.LozinkaZasticena);

        var pr = Process.Start(new ProcessStartInfo(P.LogikPutanja) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(P.LogikPutanja)! });
        Pisi($"Pokrenut Logik, PID {pr?.Id}", ConsoleColor.Gray);
        IntPtr glavni = IntPtr.Zero;
        for (int i = 0; i < 60 && glavni == IntPtr.Zero; i++) { Kontrola.Sleep(500); glavni = Win.NadjiLogik(); }
        if (glavni == IntPtr.Zero) throw new Exception("glavni prozor Logika se nije pojavio za 30 s");
        Kontrola.Sleep(1500);
        Win.UPrviPlan(glavni);
        Kontrola.Sleep(300);
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.F5);   // u NEPRIJAVLJENOM Logiku ovo otvara "Prijava"

        using var uia = new UIA2Automation();
        AutomationElement? dlg = null;
        for (int i = 0; i < 20 && dlg == null; i++)
        {
            Kontrola.Sleep(500);
            dlg = uia.GetDesktop().FindAllChildren().FirstOrDefault(w => (w.Name ?? "").Contains("Prijava"));
        }
        if (dlg == null) throw new Exception("prozor 'Prijava' se nije pojavio");
        var polja = dlg.FindAllDescendants(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Edit));
        var dugmad = dlg.FindAllDescendants(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Button));
        if (polja.Length < 2 || dugmad.Length < 2) throw new Exception($"Prijava: očekivao 2 polja i 2 dugmeta, ima {polja.Length}/{dugmad.Length}");
        polja[0].AsTextBox().Text = lozinka;
        polja[1].AsTextBox().Text = P.KorisnickoIme;
        dugmad[1].Click(false);
        Pisi("Prijava kao " + P.KorisnickoIme, ConsoleColor.Gray);
        for (int i = 0; i < 10; i++)
        {
            Kontrola.Sleep(500);
            if (!uia.GetDesktop().FindAllChildren().Any(w => (w.Name ?? "").Contains("Prijava"))) break;
        }
        Kontrola.Sleep(1000);
        Pisi("Ulogovan.", ConsoleColor.Gray);
    }

    private static Podesavanja UcitajPodesavanja()
    {
        var opt = new JsonSerializerOptions { WriteIndented = true, PropertyNameCaseInsensitive = true };
        var p = File.Exists(ConfigPutanja)
            ? JsonSerializer.Deserialize<Podesavanja>(File.ReadAllText(ConfigPutanja), opt) ?? new Podesavanja()
            : new Podesavanja();
        if (string.IsNullOrWhiteSpace(p.Kljuc))
        {
            Console.Write("Unesi ključ za Čeker server (isti kao na PDA): ");
            p.Kljuc = (Console.ReadLine() ?? "").Trim();
        }
        if (p.PokreniLogik && (string.IsNullOrWhiteSpace(p.KorisnickoIme) || string.IsNullOrWhiteSpace(p.LozinkaZasticena)))
        {
            Console.WriteLine("Da bi program sam pokretao Logik, treba mu prijava (čuva se šifrovano, samo za tvoj Windows nalog).");
            Console.Write("Korisničko ime za Logik (Enter = preskoči): ");
            var k = (Console.ReadLine() ?? "").Trim();
            if (k.Length > 0)
            {
                Console.Write("Lozinka za Logik: ");
                var l = Tajna.CitajSkriveno();
                p.KorisnickoIme = k;
                p.LozinkaZasticena = Tajna.Zakljucaj(l);
            }
            else p.PokreniLogik = false;
        }
        File.WriteAllText(ConfigPutanja, JsonSerializer.Serialize(p, opt));
        return p;
    }

    private static bool SamoMoje;   // ▶ „Moje“ sa Čekera: bez veleprodaje
    private static string? Greska, Uspeh;   // za "srce" na Čekeru
    private static readonly Dictionary<string, string> VpStatus = new();   // VP-307949.pdf → "Verifikovan"
    private static bool PunSpisak;          // poslednji Spisak je stigao do pravog kraja (nije prekinut ekranom/limitom)
    private static bool NeverPun;           // ceo Neverifikovan spisak je pregledan → koje VP više nisu tu, više nisu neverifikovane

    // Prvi trenutak >= t koji je u radnom vremenu (da Čeker preko noći ne prikazuje 🔴)
    private static DateTime SledeciRadni(DateTime t)
    {
        if (URadnomVremenu(t)) return t;
        var od = TimeSpan.TryParse(P.RadnoVremeOd, out var a) ? a : new TimeSpan(9, 0, 0);
        for (int i = 0; i < 8; i++)
        {
            var kand = t.Date.AddDays(i) + od;
            if (kand > t && URadnomVremenu(kand)) return kand;
        }
        return t;
    }

    // Log čuva samo poslednjih 14 dana
    private static void SkratiLog()
    {
        try
        {
            if (!File.Exists(LogPutanja) || new FileInfo(LogPutanja).Length < 512 * 1024) return;
            var granica = DateTime.Today.AddDays(-14).ToString("yyyy-MM-dd");
            var redovi = File.ReadAllLines(LogPutanja).Where(r => r.Length < 10 || string.CompareOrdinal(r.Substring(0, 10), granica) >= 0);
            File.WriteAllLines(LogPutanja, redovi);
        }
        catch { }
    }

    private static readonly object LogLock = new();
    private static void Pisi(string poruka, ConsoleColor boja)
    {
        if (boja == ConsoleColor.Red && (poruka.StartsWith("[ERROR]") || poruka.StartsWith("[STOP]") || poruka.StartsWith("[GREŠKA")))
            Greska ??= poruka.Replace("[ERROR] ", "").Replace("[STOP] ", "");
        var red = $"[{DateTime.Now:HH:mm:ss}] {poruka}";
        lock (LogLock)
        {
            var stara = Console.ForegroundColor;
            Console.ForegroundColor = boja; Console.WriteLine(red); Console.ForegroundColor = stara;
            try { File.AppendAllText(LogPutanja, $"{DateTime.Now:yyyy-MM-dd} {red}{Environment.NewLine}"); } catch { }
        }
    }
}
