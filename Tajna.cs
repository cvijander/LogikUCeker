using System.Security.Cryptography;
using System.Text;

namespace LogikUCeker;

// Lozinka za Logik se čuva šifrovana preko Windowsa (DPAPI, CurrentUser):
// u json-u je samo nečitljiv niz, a otključati ga može samo isti Windows nalog na istom računaru.
internal static class Tajna
{
    private static readonly byte[] So = Encoding.UTF8.GetBytes("LogikUCeker");

    public static string Zakljucaj(string tekst) =>
        Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(tekst), So, DataProtectionScope.CurrentUser));

    public static string Otkljucaj(string zakljucano) =>
        Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(zakljucano), So, DataProtectionScope.CurrentUser));

    // Kucanje lozinke bez prikaza na ekranu
    public static string CitajSkriveno()
    {
        var sb = new StringBuilder();
        while (true)
        {
            var k = Console.ReadKey(true);
            if (k.Key == ConsoleKey.Enter) break;
            if (k.Key == ConsoleKey.Backspace) { if (sb.Length > 0) { sb.Length--; Console.Write("\b \b"); } continue; }
            if (!char.IsControl(k.KeyChar)) { sb.Append(k.KeyChar); Console.Write('*'); }
        }
        Console.WriteLine();
        return sb.ToString();
    }
}
