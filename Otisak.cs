using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;

namespace LogikUCeker;

// "Otisak" rezervacije = SHA-256 teksta iz PDF-a (artikli, količine, mesta…).
// Bajtovi PDF-a se menjaju pri svakom izvozu (vreme nastanka), zato poredimo tekst.
internal static class Otisak
{
    public static string Izracunaj(string pdf) => Hash(Tekst(pdf));

    // Poredimo bez razmaka: PdfPig zna da isto vreme ("12:48" / "13:18") podeli na reči različito,
    // pa ga regex sa \b ne uhvati. Ovako je svejedno kako su reči podeljene. (Jedina razlika između dva izvoza
    // iste rezervacije je vreme štampe u podnožju + CreationDate u metapodacima.)
    // bezKomentara: za veleprodaju komentar nije izmena (tu se pri verifikaciji upisuje broj kutija)
    public static string Hash(string tekst, bool bezKomentara = false)
    {
        var kompakt = Regex.Replace(tekst, @"\s+", "");
        if (bezKomentara) kompakt = Regex.Replace(kompakt, @"(Trebovanje/Porud[žz]benica:).*?(Slovima:)", "$1$2");
        kompakt = Regex.Replace(kompakt, @"\d{1,2}:\d{2}(:\d{2})?", "");
        // podnožje "Strana 1 od 1 7.12.2026." – datum štampe se menja svaki dan, a nije izmena rezervacije
        kompakt = Regex.Replace(kompakt, @"Strana\d+od\d+\d{1,2}\.\d{1,2}\.\d{4}\.?", "Strana");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(kompakt)));
    }

    // Tekst PDF-a bez stvari koje se menjaju bez stvarne izmene (vreme štampe).
    public static string Tekst(string pdf)
    {
        var sb = new StringBuilder();
        using (var doc = PdfDocument.Open(pdf))
            foreach (var strana in doc.GetPages())
                sb.AppendLine(strana.Text);   // slova REDOM kako su upisana u PDF (GetWords sortira po poziciji i
                                              // umeša datum i vreme iz podnožja: "6.12.2026"+"14:38" → "124.2:3082")

        // izbaci ono što se menja bez stvarne izmene: vreme (12:34 / 12:34:56)
        var tekst = Regex.Replace(sb.ToString(), @"\b\d{1,2}:\d{2}(:\d{2})?\b", "");
        tekst = Regex.Replace(tekst, @"\s+", " ").Trim();
        return tekst;
    }

    // Prvih nekoliko razlika (reč po reč) – da se u konzoli vidi ŠTA se promenilo.
    public static string Razlika(string stari, string novi, int max = 4)
    {
        var a = stari.Split(' '); var b = novi.Split(' ');
        int i = 0; while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
        int ja = a.Length - 1, jb = b.Length - 1;
        while (ja >= i && jb >= i && a[ja] == b[jb]) { ja--; jb--; }
        string Isecak(string[] x, int od, int doo) => doo < od ? "∅" : string.Join(" ", x.Skip(od).Take(Math.Min(doo - od + 1, 12)));
        var kontekst = string.Join(" ", a.Skip(Math.Max(0, i - 4)).Take(Math.Min(4, i)));
        return $"…{kontekst} [{Isecak(a, i, ja)}] → [{Isecak(b, i, jb)}]";
    }
}

// Pamti za svaku rezervaciju otisak poslednje poslate verzije (Poslato\stanje.json).
internal static class Stanje
{
    public sealed class Zapis { public string Otisak { get; set; } = ""; public DateTime Vreme { get; set; } public string Tekst { get; set; } = ""; }
    private static Dictionary<string, Zapis> _mapa = new();
    private static string _putanja = "";
    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };

    public static void Ucitaj(string putanja)
    {
        _putanja = putanja;
        Directory.CreateDirectory(Path.GetDirectoryName(putanja)!);
        if (File.Exists(putanja))
        {
            for (int k = 0; k < 10; k++)
            {
                try { _mapa = JsonSerializer.Deserialize<Dictionary<string, Zapis>>(File.ReadAllText(putanja)) ?? new(); break; }
                catch (IOException) { Thread.Sleep(500); }                  // fajl trenutno drži drugi program – sačekaj
                catch (JsonException)                                        // pokvaren fajl: sačuvaj kopiju, kreni iz početka
                { try { File.Copy(putanja, putanja + $".pokvaren-{DateTime.Now:yyyyMMdd-HHmmss}", true); } catch { } _mapa = new(); break; }
            }
        }
        // stare zapise (starije od 30 dana) brišemo da fajl ne raste
        foreach (var k in _mapa.Where(x => x.Value.Vreme < DateTime.Now.AddDays(-30)).Select(x => x.Key).ToList()) _mapa.Remove(k);
    }

    public static Zapis? Daj(string broj) => _mapa.TryGetValue(broj, out var z) ? z : null;

    public static void Upamti(string broj, string otisak, string tekst)
    {
        _mapa[broj] = new Zapis { Otisak = otisak, Vreme = DateTime.Now, Tekst = tekst };
        Sacuvaj();
    }

    public static bool Neusnimljeno { get; private set; }

    // Upis preko privremenog fajla + više pokušaja. Ako stanje.json drži drugi program (editor, antivirus),
    // NE rušimo prolaz: stanje ostaje u memoriji i upisuje se pri sledećoj prilici.
    public static void Sacuvaj()
    {
        var json = JsonSerializer.Serialize(_mapa, Opt);
        var tmp = _putanja + ".tmp";
        for (int k = 0; k < 10; k++)
        {
            try
            {
                File.WriteAllText(tmp, json);
                File.Move(tmp, _putanja, true);
                Neusnimljeno = false; return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Thread.Sleep(500); }
        }
        Neusnimljeno = true;
    }
}
}
