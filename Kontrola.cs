using System.Runtime.InteropServices;

namespace LogikUCeker;

// PAUSE = pauza/nastavak, SCROLL LOCK = prekid (isti tasteri kao u AutomationRezToInter – Logik ih ne koristi).
// Mirovanje: program prati SAMO tvoj miš i tastaturu (svoje klikove prepoznaje kao "injected" i ne broji ih).
//  - prolaz kreće tek kad računar miruje dovoljno dugo;
//  - ako dirneš miš/tastaturu dok radi → sam stane (AUTO PAUZA) i nastavi kad opet ostaviš računar.
internal static class Kontrola
{
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
    private const int VK_PAUSE = 0x13, VK_SCROLL = 0x91;
    private static readonly ManualResetEventSlim Gate = new(true);
    private static readonly CancellationTokenSource Cts = new();

    public static bool Prekinuto => Cts.IsCancellationRequested;

    // ---- praćenje tvog (ljudskog) unosa ----
    private delegate IntPtr LLProc(int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int idHook, LLProc fn, IntPtr hMod, uint threadId);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern int GetMessage(out MSG msg, IntPtr hWnd, uint min, uint max);
    [DllImport("kernel32.dll")] private static extern IntPtr GetModuleHandle(string? name);
    [StructLayout(LayoutKind.Sequential)] private struct MSG { public IntPtr h; public uint m; public IntPtr w; public IntPtr l; public uint t; public int x; public int y; }
    private const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14;
    private static LLProc? _kb, _ms;   // drži reference da ih GC ne pokupi
    private static long _zadnjiLjudski = Environment.TickCount64;

    /// <summary>Koliko sekundi nisi dirao miš/tastaturu.</summary>
    public static double MirujeSekundi => (Environment.TickCount64 - Interlocked.Read(ref _zadnjiLjudski)) / 1000.0;

    // podešava Program
    public static int NastaviPosleSekundi = 30;   // posle AUTO PAUZE nastavi kad računar miruje ovoliko
    public static bool AutoPauza = true;
    public static IntPtr Logik = IntPtr.Zero;     // posle pauze vrati Logik u prvi plan
    private static volatile bool _radi;           // true = prolaz je u toku (klikće po Logiku)
    private static long _radiOd;

    public static void Pokreni()
    {
        new Thread(() =>
        {
            bool p0 = false, s0 = false;
            while (!Cts.IsCancellationRequested)
            {
                bool p = (GetAsyncKeyState(VK_PAUSE) & 0x8000) != 0, s = (GetAsyncKeyState(VK_SCROLL) & 0x8000) != 0;
                if (p && !p0)
                {
                    if (Gate.IsSet) { Gate.Reset(); Console.WriteLine("[PAUZA] PAUSE za nastavak"); }
                    else { Gate.Set(); Console.WriteLine("[NASTAVAK]"); }
                }
                if (s && !s0) { Cts.Cancel(); Gate.Set(); }
                p0 = p; s0 = s;
                Thread.Sleep(30);
            }
        }) { IsBackground = true }.Start();

        new Thread(() =>
        {
            var mod = GetModuleHandle(null);
            _ms = (n, w, l) =>
            {
                if (n >= 0 && (Marshal.ReadInt32(l, 12) & 0x3) == 0) Interlocked.Exchange(ref _zadnjiLjudski, Environment.TickCount64);
                return CallNextHookEx(IntPtr.Zero, n, w, l);
            };
            _kb = (n, w, l) =>
            {
                if (n >= 0 && (Marshal.ReadInt32(l, 8) & 0x10) == 0)
                {
                    int vk = Marshal.ReadInt32(l, 0);
                    if (vk != VK_PAUSE && vk != VK_SCROLL) Interlocked.Exchange(ref _zadnjiLjudski, Environment.TickCount64);
                }
                return CallNextHookEx(IntPtr.Zero, n, w, l);
            };
            var h1 = SetWindowsHookEx(WH_MOUSE_LL, _ms, mod, 0);
            var h2 = SetWindowsHookEx(WH_KEYBOARD_LL, _kb, mod, 0);
            if (h1 == IntPtr.Zero || h2 == IntPtr.Zero) { Console.WriteLine("[UPOZORENJE] Ne mogu da pratim miš/tastaturu – auto pauza ne radi."); AutoPauza = false; }
            while (GetMessage(out _, IntPtr.Zero, 0, 0) > 0) { }
        }) { IsBackground = true }.Start();
    }

    /// <summary>Početak/kraj prolaza – samo dok prolaz radi, tvoj pokret ga pauzira.</summary>
    public static void Radi(bool da) { _radiOd = Environment.TickCount64; _radi = da; }

    /// <summary>Čeka dok ne prođe <paramref name="sek"/> sekundi bez tvog miša/tastature.</summary>
    /// <summary>Ako je postavljeno: na ~5 s javlja koliko je još sekundi do mirovanja (za Čeker, „▶ Pokreni sada“).</summary>
    public static Action<int>? Odbrojavanje;

    public static void CekajMirovanje(int sek, string zasto)
    {
        if (sek <= 0) return;
        bool javio = false; int zadnjeOdbr = -1; long zadnjeJavljeno = 0;
        while (true)
        {
            Checkpoint();
            double m = MirujeSekundi;
            if (m >= sek) break;
            int ostalo = (int)Math.Ceiling(sek - m);
            if (!javio) { Console.WriteLine($"[ČEKAM] {zasto} — krećem kad računar miruje {sek} s (dirni miš = odlaganje)."); javio = true; }
            Console.Title = $"Logik → Čeker · čekam mirovanje ({ostalo} s)";
            if (Odbrojavanje != null && Environment.TickCount64 - zadnjeJavljeno >= 4500)
            {
                zadnjeJavljeno = Environment.TickCount64;
                try { Odbrojavanje(ostalo); } catch { }
            }
            if (ostalo <= 5 && ostalo != zadnjeOdbr) { zadnjeOdbr = ostalo; try { Console.Beep(1200, 80); } catch { } }
            Thread.Sleep(250);
        }
        Console.Title = "Logik → Čeker · radi";
    }

    public static void Checkpoint()
    {
        Gate.Wait();
        if (Cts.IsCancellationRequested) throw new OperationCanceledException();
        if (_radi && AutoPauza && Interlocked.Read(ref _zadnjiLjudski) > _radiOd)
        {
            _radi = false;
            var c = Console.ForegroundColor; Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine($"[AUTO PAUZA] Diraš računar — stao sam. Nastavljam kad miruje {NastaviPosleSekundi} s.");
            Console.ForegroundColor = c;
            try { Console.Beep(600, 150); } catch { }
            CekajMirovanje(NastaviPosleSekundi, "Auto pauza");
            if (Logik != IntPtr.Zero) { Win.SetForegroundWindow(Logik); Thread.Sleep(400); }
            Console.WriteLine("[NASTAVAK] Računar miruje — nastavljam.");
            Radi(true);
        }
    }

    public static void Sleep(int ms)
    {
        var kraj = DateTime.Now.AddMilliseconds(ms);
        while (DateTime.Now < kraj) { Checkpoint(); Thread.Sleep(Math.Min(50, ms)); }
    }
}
