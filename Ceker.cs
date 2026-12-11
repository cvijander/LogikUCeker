using System.Text;
using System.Text.Json;

namespace LogikUCeker;

// Slanje PDF-a na Čeker server (isto što radi dugme "Pošalji na server" na PDA).
internal static class Ceker
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

    // Real. status VP rezervacija (Neverifikovan / Verifikovan) → Čeker prikaže šta je već spakovano u Logiku
    public static async Task Statusi(Podesavanja p, Dictionary<string, string> st, bool neverPun)
    {
        try
        {
            var polja = new Dictionary<string, string> { ["s"] = System.Text.Json.JsonSerializer.Serialize(st), ["pun"] = neverPun ? "1" : "0" };
            using var zahtev = new HttpRequestMessage(HttpMethod.Post, p.Url + "?a=status") { Content = new FormUrlEncodedContent(polja) };
            zahtev.Headers.Add("X-Kljuc", p.Kljuc);
            using var odg = await Http.SendAsync(zahtev);
        }
        catch { }
    }

    // "Srce": javi Čekeru da program radi (prikazuje se na PDA). Greške se ignorišu.
    public static async Task Srce(Podesavanja p, DateTime? sledeci, string poruka)
    {
        try
        {
            var polja = new Dictionary<string, string> { ["ko"] = p.Ime, ["poruka"] = poruka,
                ["sledeci"] = sledeci.HasValue ? new DateTimeOffset(sledeci.Value).ToUnixTimeSeconds().ToString() : "0" };
            using var zahtev = new HttpRequestMessage(HttpMethod.Post, p.Url + "?a=srce") { Content = new FormUrlEncodedContent(polja) };
            zahtev.Headers.Add("X-Kljuc", p.Kljuc);
            using var odg = await Http.SendAsync(zahtev);
        }
        catch { }
    }

    // ▶ Pokreni sada (sa Čekera): pitaj server ima li zadatak. Vraća id zadatka ili 0. Greške = 0 (probaće opet za 20 s).
    public static long ZadatakUzmi(Podesavanja p, string stanje)
    {
        try
        {
            var polja = new Dictionary<string, string> { ["op"] = "uzmi", ["ko"] = p.Ime, ["st"] = stanje };
            using var zahtev = new HttpRequestMessage(HttpMethod.Post, p.Url + "?a=zadatak") { Content = new FormUrlEncodedContent(polja) };
            zahtev.Headers.Add("X-Kljuc", p.Kljuc);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var odg = Http.Send(zahtev, cts.Token);
            using var citac = new StreamReader(odg.Content.ReadAsStream());
            var telo = citac.ReadToEnd();
            if (!odg.IsSuccessStatusCode) { Javi("HTTP " + (int)odg.StatusCode + " " + Skrati(telo)); return 0; }
            using var doc = JsonDocument.Parse(telo);
            if (zadnjaGreska != "") { zadnjaGreska = ""; Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [▶ ČEKER] veza sa serverom ponovo radi."); }
            ZadatakTip = doc.RootElement.TryGetProperty("tip", out var tp) && tp.ValueKind == JsonValueKind.String ? tp.GetString() ?? "sve" : "sve";
            return doc.RootElement.TryGetProperty("uzmi", out var u) && u.ValueKind == JsonValueKind.Number ? u.GetInt64() : 0;
        }
        catch (Exception ex) { Javi(ex.GetType().Name + ": " + ex.Message); return 0; }
    }
    // greška pri pitanju za zadatak: ispiši je (najviše jednom u 5 min ista), da se vidi zašto „💻 nije na vezi“
    private static string zadnjaGreska = ""; private static DateTime zadnjeJavljenaGreska = DateTime.MinValue;
    private static void Javi(string g)
    {
        if (g == zadnjaGreska && (DateTime.Now - zadnjeJavljenaGreska).TotalMinutes < 5) return;
        zadnjaGreska = g; zadnjeJavljenaGreska = DateTime.Now;
        var c = Console.ForegroundColor; Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [▶ ČEKER] ne mogu da pitam za zadatak: {g}");
        Console.ForegroundColor = c;
    }
    private static string Skrati(string t) => t.Length > 160 ? t[..160] : t;

    // „moje“ = samo MP + Jakov (bez veleprodaje), „sve“ = ceo prolaz
    public static string ZadatakTip = "sve";

    // Javi napredak zadatka: st = "radi" | "gotovo" | "greska"
    public static async Task ZadatakJavi(Podesavanja p, long id, string st, string poruka)
    {
        if (id <= 0) return;
        try
        {
            var polja = new Dictionary<string, string> { ["op"] = "javi", ["id"] = id.ToString(), ["st"] = st, ["poruka"] = poruka, ["ko"] = p.Ime };
            using var zahtev = new HttpRequestMessage(HttpMethod.Post, p.Url + "?a=zadatak") { Content = new FormUrlEncodedContent(polja) };
            zahtev.Headers.Add("X-Kljuc", p.Kljuc);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var odg = await Http.SendAsync(zahtev, cts.Token);
        }
        catch { }
    }

    public static async Task<(bool ok, string poruka)> Posalji(Podesavanja p, string putanja)
    {
        var bajtovi = await File.ReadAllBytesAsync(putanja);
        using var forma = new MultipartFormDataContent();
        var sadrzaj = new ByteArrayContent(bajtovi);
        sadrzaj.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
        forma.Add(sadrzaj, "f[]", Path.GetFileName(putanja));
        forma.Add(new StringContent(p.Ime), "ko");

        using var zahtev = new HttpRequestMessage(HttpMethod.Post, p.Url + "?a=upload") { Content = forma };
        zahtev.Headers.Add("X-Kljuc", p.Kljuc);

        try
        {
            using var odg = await Http.SendAsync(zahtev);
            var telo = await odg.Content.ReadAsStringAsync();
            if ((int)odg.StatusCode == 403) return (false, "pogrešan ključ");
            if (!odg.IsSuccessStatusCode) return (false, $"server je vratio {(int)odg.StatusCode}");

            using var doc = JsonDocument.Parse(telo);
            var r = doc.RootElement;
            int Broj(string polje) => r.TryGetProperty(polje, out var x) && x.ValueKind == JsonValueKind.Array ? x.GetArrayLength() : 0;
            if (Broj("zakljucano") > 0) return (true, "u radu na PDA – izmena čeka da je prihvatiš");
            if (Broj("izmenjeno") > 0) return (true, "poslata nova verzija");
            if (Broj("ok") > 0) return (true, "poslato");
            return (false, "server ga je odbio");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return (false, "nema veze sa serverom");
        }
    }
}
