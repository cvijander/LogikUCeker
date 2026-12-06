using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace LogikUCeker;

// Win32 pomoćne funkcije – Logik je Delphi, pa dugmad i polja čitamo i klikćemo preko Win32 (kao u AutomationRezToInter).
internal static class Win
{
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc proc, IntPtr l);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumProc proc, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr w, StringBuilder l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr w, string l);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

    private const uint WM_GETTEXT = 0x000D, WM_SETTEXT = 0x000C, WM_CLOSE = 0x0010, BM_CLICK = 0x00F5;

    public sealed class Polje
    {
        public IntPtr H; public string Klasa = ""; public string Tekst = ""; public RECT R;
        public bool Vidljivo => IsWindowVisible(H);
        public bool Aktivno => IsWindowEnabled(H);
    }

    public static string Klasa(IntPtr h) { var sb = new StringBuilder(256); GetClassName(h, sb, 256); return sb.ToString(); }
    public static string Naslov(IntPtr h) { var sb = new StringBuilder(512); GetWindowText(h, sb, 512); return sb.ToString(); }
    public static uint Pid(IntPtr h) { GetWindowThreadProcessId(h, out var p); return p; }

    // Glavni prozor Logika: klasa TConsoleForm, naslov počinje sa "Logik Firma".
    // Logik = Delphi prozor (klasa počinje sa "T", npr. TConsoleForm) sa "Logik" u naslovu.
    // NIKAD browser/Teams/Notepad – u Gmail naslovu zna da piše "LogikUCeker" (tako je jednom F5 otišao u Chrome).
    private static readonly string[] NisuLogik = { "chrome", "msedge", "firefox", "brave", "opera", "teams", "ms-teams", "notepad", "notepad++", "devenv", "explorer", "logikuceker", "logikdump", "code", "winword", "excel", "outlook" };
    public static IntPtr NadjiLogik()
    {
        IntPtr nadjen = IntPtr.Zero, rezerva = IntPtr.Zero;
        EnumWindows((h, _) =>
        {
            var k = Klasa(h); var n = Naslov(h);
            // Delphi: kad je Logik minimizovan, glavni prozor (TConsoleForm) je SAKRIVEN – zato ga ne preskačemo
            if (!IsWindowVisible(h) && k != "TConsoleForm") return true;
            if (!n.StartsWith("Logik", StringComparison.OrdinalIgnoreCase) || n.Contains("Čeker") || n.Contains("Ceker")) return true;
            string proc = "";
            try { proc = Process.GetProcessById((int)Pid(h)).ProcessName.ToLowerInvariant(); } catch { }
            if (NisuLogik.Contains(proc)) return true;
            if (k == "TConsoleForm") { nadjen = h; return false; }
            if (rezerva == IntPtr.Zero && k.StartsWith("T") && k != "TApplication") rezerva = h;
            return true;
        }, IntPtr.Zero);
        return nadjen != IntPtr.Zero ? nadjen : rezerva;
    }

    // Za dijagnostiku: svi prozori čiji naslov ili klasa liče na Logik.
    public static List<string> SviLogikProzori()
    {
        var lista = new List<string>();
        EnumWindows((h, _) =>
        {
            var n = Naslov(h); var k = Klasa(h);
            if (n.Contains("Logik", StringComparison.OrdinalIgnoreCase) || k.StartsWith("TConsole"))
                lista.Add($"\"{n}\" klasa={k} vidljiv={IsWindowVisible(h)} pid={Pid(h)}");
            return true;
        }, IntPtr.Zero);
        return lista;
    }

    // Prozor istog procesa po klasi (npr. TReservationDetailForm) ili naslovu.
    public static IntPtr NadjiProzor(uint pid, string? klasa = null, string? naslov = null)
    {
        IntPtr nadjen = IntPtr.Zero;
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h) || Pid(h) != pid) return true;
            if (klasa != null && Klasa(h) != klasa) return true;
            if (naslov != null && !Naslov(h).Contains(naslov, StringComparison.OrdinalIgnoreCase)) return true;
            nadjen = h; return false;
        }, IntPtr.Zero);
        return nadjen;
    }

    public static IntPtr Cekaj(uint pid, string? klasa, string? naslov, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            Kontrola.Checkpoint();
            var h = NadjiProzor(pid, klasa, naslov);
            if (h != IntPtr.Zero) return h;
            Thread.Sleep(100);
        }
        return IntPtr.Zero;
    }

    public static bool CekajZatvaranje(IntPtr h, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (!IsWindow(h) || !IsWindowVisible(h)) return true;
            Thread.Sleep(100);
        }
        return false;
    }

    public static List<Polje> Deca(IntPtr root)
    {
        var lista = new List<Polje>();
        EnumChildWindows(root, (h, _) =>
        {
            var txt = new StringBuilder(1024); SendMessage(h, WM_GETTEXT, (IntPtr)1024, txt);
            GetWindowRect(h, out var r);
            lista.Add(new Polje { H = h, Klasa = Klasa(h), Tekst = txt.ToString().Trim(), R = r });
            return true;
        }, IntPtr.Zero);
        return lista;
    }

    // Dugme po tekstu, bez '&' (npr. "Štampaj" za "Š&tampaj").
    public static Polje? Dugme(IntPtr root, string tekst) =>
        Deca(root).Where(p => (p.Klasa is "TButton" or "TBitBtn" or "Button") &&
                              p.Tekst.Replace("&", "").Equals(tekst, StringComparison.OrdinalIgnoreCase))
                  .FirstOrDefault(p => p.Vidljivo);

    public static bool Klikni(IntPtr root, string tekst)
    {
        var d = Dugme(root, tekst);
        if (d == null || !d.Aktivno) return false;
        SetForegroundWindow(root);
        Thread.Sleep(100);
        PostMessage(d.H, BM_CLICK, IntPtr.Zero, IntPtr.Zero);
        return true;
    }

    // Windows ne da pozadinskom programu da prebaci prozor napred; "pritisak" Alt-a to dozvoli.
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint a, uint b, bool attach);
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsChild(IntPtr parent, IntPtr child);
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint tid, ref GUITHREADINFO gui);
    [StructLayout(LayoutKind.Sequential)] private struct GUITHREADINFO
    { public int cbSize; public uint flags; public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret; public RECT rcCaret; }

    // Logik napred – bez Alt trika (Alt zna da aktivira meni u Logiku): privremeno spojimo ulaz niti.
    public static void UPrviPlan(IntPtr h)
    {
        if (GetForegroundWindow() == h) return;
        if (!IsWindowVisible(h))
        {
            // minimizovan Delphi program: vrati ga preko njegovog TApplication prozora
            var pid = Pid(h);
            var app = NadjiProzor(pid, "TApplication");
            if (app != IntPtr.Zero) { SendMessage(app, 0x0112, (IntPtr)0xF120, IntPtr.Zero); Thread.Sleep(600); }   // WM_SYSCOMMAND, SC_RESTORE
            if (!IsWindowVisible(h)) { ShowWindow(h, 9); Thread.Sleep(300); }
        }
        if (IsIconic(h)) ShowWindow(h, 9);              // SW_RESTORE
        uint ja = GetCurrentThreadId(), fg = GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero);
        bool spojeno = fg != 0 && fg != ja && AttachThreadInput(ja, fg, true);
        try { BringWindowToTop(h); SetForegroundWindow(h); }
        finally { if (spojeno) AttachThreadInput(ja, fg, false); }
        Thread.Sleep(150);
    }

    public static bool JeNapred(IntPtr h) => GetForegroundWindow() == h;

    // Da li je fokus tastature u prozoru 'cilj' (ili njegovom detetu) – pre kucanja uvek proveri.
    public static bool FokusU(IntPtr logik, IntPtr cilj)
    {
        var g = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
        if (!GetGUIThreadInfo(GetWindowThreadProcessId(logik, IntPtr.Zero), ref g)) return false;
        if (g.hwndMenuOwner != IntPtr.Zero) return false;   // otvoren meni – ne kucaj
        return g.hwndFocus == cilj || IsChild(cilj, g.hwndFocus);
    }

    public static void UpisiTekst(IntPtr h, string tekst) => SendMessage(h, WM_SETTEXT, IntPtr.Zero, tekst);
    public static void Zatvori(IntPtr h) => PostMessage(h, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
}
