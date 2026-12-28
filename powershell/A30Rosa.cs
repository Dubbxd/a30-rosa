// Motor de A30 Rosa para PowerShell 5.1 (C# 5, sin dependencias externas).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace A30RosaPS {

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }
[ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] class PolicyConfig { }

[Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IDevEnum {
    [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr list);
    [PreserveSig] int GetDefault(int flow, int role, out IDev d);
    [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDev d);
}
[Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IDev {
    [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    [PreserveSig] int OpenPropertyStore(int access, out IntPtr p);
    [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
}
[Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IVolume {
    [PreserveSig] int Register(IntPtr p);
    [PreserveSig] int Unregister(IntPtr p);
    [PreserveSig] int GetChannelCount(out uint n);
    [PreserveSig] int SetDb(float v, IntPtr ctx);
    [PreserveSig] int SetScalar(float v, IntPtr ctx);
    [PreserveSig] int GetDb(out float v);
    [PreserveSig] int GetScalar(out float v);
    [PreserveSig] int SetChDb(uint n, float v, IntPtr ctx);
    [PreserveSig] int SetChScalar(uint n, float v, IntPtr ctx);
    [PreserveSig] int GetChDb(uint n, out float v);
    [PreserveSig] int GetChScalar(uint n, out float v);
    [PreserveSig] int SetMute(int m, IntPtr ctx);
    [PreserveSig] int GetMute(out int m);
}
[Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface ISessionManager {
    [PreserveSig] int A(); [PreserveSig] int B();
    [PreserveSig] int GetSessions(out ISessionList l);
}
[Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface ISessionList {
    [PreserveSig] int GetCount(out int n);
    [PreserveSig] int Get(int i, [MarshalAs(UnmanagedType.IUnknown)] out object o);
}
[Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface ISession {
    [PreserveSig] int GetState(out int s);
    [PreserveSig] int B(out IntPtr p); [PreserveSig] int C(IntPtr p, IntPtr g);
    [PreserveSig] int D(out IntPtr p); [PreserveSig] int E(IntPtr p, IntPtr g);
    [PreserveSig] int F(out Guid g); [PreserveSig] int G(IntPtr p, IntPtr g);
    [PreserveSig] int H(IntPtr p); [PreserveSig] int I(IntPtr p);
    [PreserveSig] int J(out IntPtr p); [PreserveSig] int K(out IntPtr p);
    [PreserveSig] int GetPid(out uint pid);
    [PreserveSig] int IsSystemSounds();
}
[Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAppVolume {
    [PreserveSig] int Set(float v, IntPtr ctx);
    [PreserveSig] int Get(out float v);
    [PreserveSig] int SetMute(int m, IntPtr ctx);
    [PreserveSig] int GetMute(out int m);
}
// No documentada, estable desde Windows 7. Los diez primeros solo ocupan su lugar.
[Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPolicyConfig {
    [PreserveSig] int M1(); [PreserveSig] int M2(); [PreserveSig] int M3(); [PreserveSig] int M4(); [PreserveSig] int M5();
    [PreserveSig] int M6(); [PreserveSig] int M7(); [PreserveSig] int M8(); [PreserveSig] int M9(); [PreserveSig] int M10();
    [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
}

class Endpoint { public string id; public string name; public bool isDefault; }

class Vol : IDisposable {
    IVolume v;
    public Vol(string id) { v = (IVolume)Audio.Activate(id, "5CDF2C82-841E-4546-9722-0CF74078229A"); }
    static void Ok(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
    public float Get() { float f; Ok(v.GetScalar(out f)); return f; }
    public void Set(float f) { Ok(v.SetScalar(Math.Max(0f, Math.Min(1f, f)), IntPtr.Zero)); }
    public bool Muted { get { int m; Ok(v.GetMute(out m)); return m != 0; } set { Ok(v.SetMute(value ? 1 : 0, IntPtr.Zero)); } }
    // Reenvia el volumen al hardware: baja un poco y vuelve. Nunca pasa por encima del objetivo.
    public void Resync(float target) {
        Set(target - 0.04f); float low = Get(); Thread.Sleep(60);
        if (Math.Abs(Get() - low) < 0.005f) Set(target); // si alguien lo movio, se respeta
    }
    public void Dispose() { if (v != null) { Marshal.ReleaseComObject(v); v = null; } }
}

static class Audio {
    const string Root = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\";
    static void Free(object o) { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); }

    public static object Activate(string id, string iid) {
        object en = new MMDeviceEnumerator(); IDev d = null;
        try {
            Marshal.ThrowExceptionForHR(((IDevEnum)en).GetDevice(id, out d));
            Guid g = new Guid(iid); object o;
            Marshal.ThrowExceptionForHR(d.Activate(ref g, 23, IntPtr.Zero, out o));
            return o;
        } finally { Free(d); Free(en); }
    }
    static string DefaultId(int flow) {
        object en = new MMDeviceEnumerator(); IDev d = null;
        try { string id; if (((IDevEnum)en).GetDefault(flow, 1, out d) != 0 || d.GetId(out id) != 0) return ""; return id; }
        finally { Free(d); Free(en); }
    }
    // flow: 0 salidas, 1 microfonos. Solo los activos.
    public static List<Endpoint> List(int flow) {
        var r = new List<Endpoint>(); string def = DefaultId(flow);
        using (var hk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
        using (var k = hk.OpenSubKey(Root + (flow == 0 ? "Render" : "Capture"))) {
            foreach (string g in k.GetSubKeyNames()) using (var e = k.OpenSubKey(g)) {
                if (e == null || !(e.GetValue("DeviceState") is int) || (int)e.GetValue("DeviceState") != 1) continue;
                using (var p = e.OpenSubKey("Properties")) {
                    if (p == null) continue;
                    string id = (flow == 0 ? "{0.0.0.00000000}." : "{0.0.1.00000000}.") + g;
                    r.Add(new Endpoint { id = id, isDefault = id.Equals(def, StringComparison.OrdinalIgnoreCase),
                        name = p.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},2") + " (" + p.GetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},6") + ")" });
                }
            }
        }
        return r;
    }
    public static bool IsA30(string n) { return n.IndexOf("ASTRO A30", StringComparison.OrdinalIgnoreCase) >= 0; }
    public static bool IsVoice(string n) { return IsA30(n) && n.IndexOf("Voice", StringComparison.OrdinalIgnoreCase) >= 0; }
    public static List<Endpoint> A30s(int flow) { return List(flow).Where(e => IsA30(e.name)).ToList(); }
    public static Endpoint Primary(int flow) { return A30s(flow).OrderBy(e => IsVoice(e.name)).FirstOrDefault(); }

    static List<string> MixTargets() {
        var all = List(0); var a = all.Where(e => IsA30(e.name)).ToList();
        if (a.Count == 0) a = all.Where(e => e.isDefault).ToList();
        return a.Select(e => e.id).ToList();
    }
    static void EachSession(Action<string, bool, IAppVolume> f) {
        foreach (string id in MixTargets()) {
            object m = null; ISessionList l = null;
            try {
                m = Activate(id, "77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");
                if (((ISessionManager)m).GetSessions(out l) != 0) continue;
                int n; l.GetCount(out n);
                for (int i = 0; i < n; i++) {
                    object s = null;
                    try {
                        if (l.Get(i, out s) != 0) continue;
                        int st; uint pid; var c = (ISession)s; c.GetState(out st); if (st == 2) continue;
                        c.GetPid(out pid); string name;
                        if (c.IsSystemSounds() == 0 || pid == 0) name = "Sonidos del sistema";
                        else try { using (var p = Process.GetProcessById((int)pid)) name = p.ProcessName; } catch { continue; }
                        f(name, st == 1, (IAppVolume)s);
                    } finally { Free(s); }
                }
            } catch (COMException) { } finally { Free(l); Free(m); }
        }
    }
    public static List<Dictionary<string, object>> Apps() {
        var r = new List<Dictionary<string, object>>();
        EachSession((name, active, v) => {
            var x = r.FirstOrDefault(d => (string)d["name"] == name);
            if (x != null) { if (active) x["active"] = true; return; }
            float vol; int mute; v.Get(out vol); v.GetMute(out mute);
            r.Add(new Dictionary<string, object> { { "name", name }, { "vol", vol }, { "muted", mute != 0 }, { "active", active } });
        });
        return r.OrderBy(d => ((string)d["name"]).ToLowerInvariant()).ToList();
    }
    public static void SetApp(string app, float? vol, bool? mute) {
        EachSession((name, active, v) => {
            if (name != app) return;
            if (vol.HasValue) v.Set(vol.Value, IntPtr.Zero);
            if (mute.HasValue) v.SetMute(mute.Value ? 1 : 0, IntPtr.Zero);
        });
    }
    public static void SetDefault(string id) {
        object p = new PolicyConfig();
        try { for (int role = 0; role < 3; role++) Marshal.ThrowExceptionForHR(((IPolicyConfig)p).SetDefaultEndpoint(id, role)); }
        finally { Free(p); }
    }
}

public class Profile { public string name { get; set; } public string icon { get; set; } public float vol { get; set; } public float mic { get; set; } }
public class Config {
    public bool restore { get; set; } public bool limit { get; set; } public float cap { get; set; }
    public bool auto_resync { get; set; } public float? last_vol { get; set; } public List<Profile> profiles { get; set; }
    public static Config Default() {
        return new Config { restore = true, limit = true, cap = 0.8f, auto_resync = true, profiles = new List<Profile> {
            new Profile { name = "Juego", icon = "\U0001F3AE", vol = 0.6f, mic = 1f },
            new Profile { name = "M\u00FAsica", icon = "\U0001F380", vol = 0.5f, mic = 0.8f },
            new Profile { name = "Llamada", icon = "\U0001F4AC", vol = 0.45f, mic = 1f },
            new Profile { name = "Noche", icon = "\U0001F319", vol = 0.25f, mic = 0.8f } } };
    }
    public float Capped(float v) { return limit ? Math.Min(v, cap) : v; }
}

// Halo translucido junto al borde izquierdo del panel, para que no corte recto contra el escritorio.
// No recibe clics ni foco, y sigue al panel sin quedar por encima de otras ventanas.
class Halo : Form {
    [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, IntPtr pos, ref PT size, IntPtr src, ref PT from, int key, ref BLEND b, int flags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    delegate void WinEvent(IntPtr hook, uint e, IntPtr h, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint from, uint to, IntPtr mod, WinEvent f, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    readonly WinEvent onEvent; IntPtr panel, moveHook;

    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 250 };
    readonly int outer, inner, bar; int height; Rectangle last; bool shown;

    public Halo() {
        FormBorderStyle = FormBorderStyle.None; // sin ShowInTaskbar=false: crearia una ventana oculta en medio 
        StartPosition = FormStartPosition.Manual; Text = "A30 Rosa halo";
        float s = App.Scale(); outer = (int)(64 * s); inner = (int)(24 * s); bar = (int)(32 * s);
        CreateHandle(); timer.Tick += (a, b) => Follow(); timer.Start();
        // Avisos de Windows: cambio de ventana activa y movimiento del panel. El temporizador es solo un respaldo.
        onEvent = (k, e, h, obj, child, thread, time) => { if (e == 3 || e == 0x8004 || (h == panel && obj == 0)) Follow(); };
        SetWinEventHook(3, 3, IntPtr.Zero, onEvent, 0, 0, 0);
        SetWinEventHook(0x8004, 0x8004, IntPtr.Zero, onEvent, 0, 0, 0); // cambio de orden entre ventanas
    }
    protected override CreateParams CreateParams {
        get { var c = base.CreateParams; c.ExStyle = (c.ExStyle | 0x80000 | 0x20 | 0x80 | 0x08000000) & ~0x40000; return c; } // capas, clics a traves, sin barra, sin foco
    }
    protected override void SetVisibleCore(bool v) { base.SetVisibleCore(false); }

    void Follow() {
        IntPtr p = App.PanelWindow();
        if (p != panel) {
            if (moveHook != IntPtr.Zero) { UnhookWinEvent(moveHook); moveHook = IntPtr.Zero; }
            panel = p; uint pid;
            if (p != IntPtr.Zero) { uint tid = GetWindowThreadProcessId(p, out pid); moveHook = SetWinEventHook(0x800B, 0x800B, IntPtr.Zero, onEvent, pid, tid, 0); }
        }
        if (p == IntPtr.Zero || IsIconic(p) || IsZoomed(p) || !IsWindowVisible(p)) {
            if (shown) { App.ShowWindow(Handle, 0); shown = false; }
            return;
        }
        Rectangle r = App.Visible(p); r = Rectangle.FromLTRB(r.Left, r.Top + bar, r.Right, r.Bottom); if (r.Height < 50) return; // bajo el titulo
        if (r.Height != height) { height = r.Height; Paint(); }
        // Primera ventana visible por encima del panel; las ocultas no importan.
        IntPtr above = GetWindow(p, 3); while (above != IntPtr.Zero && above != Handle && !IsWindowVisible(above)) above = GetWindow(above, 3);
        bool placed = shown && above == Handle; if (placed && r == last) return;
        uint flags = placed ? 0x15u : 0x51u; // colocado: solo mover; si no, tambien ordenar y mostrar
        if (above == Handle || (above != IntPtr.Zero && (GetWindowLong(above, -20) & 8) != 0)) above = IntPtr.Zero; // no colarse entre las siempre visibles
        App.SetWindowPos(Handle, above, r.Left - outer, r.Top, 0, 0, flags);
        last = r; shown = true;
    }
    static double Ease(double x) { x = Math.Max(0, Math.Min(1, x)); return x * x * (3 - 2 * x); }

    new void Paint() {
        int w = outer + inner, h = height; var px = new int[w * h];
        // Los mismos tonos que el fondo del panel tiene en su lado izquierdo.
        double[] at = { 0, .10, .32, .52, .74, .94, 1 };
        int[][] col = { new[] { 255, 190, 214 }, new[] { 255, 178, 210 }, new[] { 255, 214, 226 }, new[] { 255, 214, 188 }, new[] { 238, 226, 232 }, new[] { 200, 238, 220 }, new[] { 255, 238, 246 } };
        for (int y = 0; y < h; y++) {
            double v = (double)y / h; int k = 0; while (k < at.Length - 2 && v > at[k + 1]) k++;
            double m = Ease((v - at[k]) / (at[k + 1] - at[k]));
            double wave = .5 + .28 * Math.Sin(v * 9.5 + .6) + .22 * Math.Sin(v * 21 + 2);       // contorno organico
            double ends = Ease(y / (outer * .8)) * Ease((h - 1 - y) / (outer * .8));          // se apaga en las esquinas
            double reach = outer * (.45 + .55 * wave) * (.35 + .65 * ends), peak = .97 * (.2 + .8 * ends);
            for (int x = 0; x < w; x++) {
                double d = outer - x - .5, a = d >= 0 ? Math.Pow(Math.Max(0, 1 - d / reach), 1.4) : Ease(1 + d / inner);
                a *= peak; int A = (int)(a * 255 + .5), c = A << 24;
                for (int i = 0; i < 3; i++) c |= (int)((col[k][i] + (col[k + 1][i] - col[k][i]) * m) * a + .5) << (16 - 8 * i); // alfa premultiplicado
                px[y * w + x] = c;
            }
        }
        using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb)) {
            var bits = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            Marshal.Copy(px, 0, bits.Scan0, px.Length); bmp.UnlockBits(bits);
            IntPtr sc = GetDC(IntPtr.Zero), dc = CreateCompatibleDC(sc), hb = bmp.GetHbitmap(Color.FromArgb(0)), old = SelectObject(dc, hb);
            var size = new PT { X = w, Y = h }; var from = new PT(); var bl = new BLEND { Alpha = 255, Format = 1 };
            UpdateLayeredWindow(Handle, IntPtr.Zero, IntPtr.Zero, ref size, dc, ref from, 0, ref bl, 2);
            SelectObject(dc, old); DeleteObject(hb); DeleteDC(dc); ReleaseDC(IntPtr.Zero, sc);
        }
    }
}

public static class App {
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFile(string n, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr t);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint flags);
    [DllImport("user32.dll")] internal static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint a, uint b, out RECT r, uint f);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
    [DllImport("user32.dll")] static extern uint GetDpiForSystem();
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint flags, uint ms, out IntPtr res);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int size);

    static string home, data, page, token; static int port;
    static Config cfg; static readonly object cfgLock = new object(), logLock = new object();
    static readonly LinkedList<string> lines = new LinkedList<string>();
    static readonly HashSet<string> hidOpen = new HashSet<string>();
    static long signalAt; // marca de tiempo de la ultima senal del receptor, 0 si no hay
    static NotifyIcon tray; static Mutex mutex;

    static JavaScriptSerializer Json() { return new JavaScriptSerializer(); }
    static string F(string n) { return Path.Combine(data, n); }
    static string PanelPath { get { return "/?k=" + token; } }
    static string Pct(float v) { return Math.Round(v * 100) + " %"; }

    public static void Log(string m) {
        string l = DateTime.Now.ToString("HH:mm:ss.fff") + "  " + m;
        lock (logLock) {
            lines.AddFirst(l); while (lines.Count > 200) lines.RemoveLast();
            try { var f = new FileInfo(F("diagnostico.log")); if (!f.Exists || f.Length < 2000000) File.AppendAllText(f.FullName, l + "\r\n", Encoding.UTF8); } catch (IOException) { }
        }
    }
    static void Save() { lock (cfgLock) { string t = F("config.tmp"); File.WriteAllText(t, Json().Serialize(cfg), new UTF8Encoding(false)); File.Copy(t, F("config.json"), true); File.Delete(t); } }
    static void Load() {
        try { cfg = Json().Deserialize<Config>(File.ReadAllText(F("config.json"), Encoding.UTF8)); } catch { cfg = null; }
        if (cfg == null || cfg.profiles == null || cfg.profiles.Count == 0) cfg = Config.Default();
        cfg.cap = Math.Max(0.1f, Math.Min(1f, cfg.cap));
    }

    // Con cambio rapido de usuario puede haber una copia por cuenta: solo actua la que esta en pantalla.
    [DllImport("wtsapi32.dll")] static extern bool WTSQuerySessionInformationW(IntPtr server, int session, int info, out IntPtr buf, out int bytes);
    [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr p);
    static bool OnScreen() {
        IntPtr b; int n;
        if (!WTSQuerySessionInformationW(IntPtr.Zero, -1, 8, out b, out n)) return true; // 8: estado de la conexion
        try { return n < 4 || Marshal.ReadInt32(b) == 0; } finally { WTSFreeMemory(b); } // 0: activa
    }

    // ---- Vigilante del volumen -------------------------------------------------
    class Watched { public Vol vol; public float shown = -1; public bool voice; public DateTime settle; }

    static void WatchVolume() {
        var cur = new Dictionary<string, Watched>(); bool first = true; int tick = 0;
        DateTime? dirty = null; DateTime lastSync = DateTime.MinValue; float pending = 0;
        while (true) {
            try {
                if (tick % 4 == 0 && !OnScreen()) {
                    // Al volver se empieza como recien abierta, sin restaurar volumen.
                    if (!first) Log("En pausa: otra cuenta esta en pantalla");
                    foreach (var w in cur.Values) w.vol.Dispose();
                    cur.Clear(); first = true; dirty = null; Interlocked.Exchange(ref signalAt, 0);
                    Thread.Sleep(1000); continue;
                }
                if (tick++ % 4 == 0) {
                    var found = Audio.A30s(0);
                    foreach (string id in cur.Keys.Where(k => !found.Any(e => e.id == k)).ToList()) {
                        Log("Desconectada: " + (cur[id].voice ? "salida Voice" : "salida A30")); cur[id].vol.Dispose(); cur.Remove(id);
                    }
                    foreach (var e in found.Where(e => !cur.ContainsKey(e.id))) {
                        var w = new Watched { voice = Audio.IsVoice(e.name), settle = DateTime.Now.AddSeconds(3) };
                        w.vol = new Vol(e.id); float now;
                        try { now = w.vol.Get(); } catch { w.vol.Dispose(); throw; }
                        cur[e.id] = w;
                        Log("Conectada: " + e.name + " (" + Pct(now) + ")");
                        // Al arrancar no se toca el volumen; el tope se aplica abajo.
                        if (!first && cfg.restore) { float t = cfg.Capped(cfg.last_vol ?? now); w.vol.Resync(t); Log("Volumen restaurado a " + Pct(t)); }
                    }
                    first = false;
                }
                long sig = Interlocked.Read(ref signalAt);
                bool sync = sig != 0 && DateTime.UtcNow.Ticks - sig > TimeSpan.TicksPerMillisecond * 800;
                if (sync) Interlocked.CompareExchange(ref signalAt, 0, sig);
                sync = sync && cfg.auto_resync && (DateTime.Now - lastSync).TotalSeconds > 3;
                foreach (string id in cur.Keys.ToList()) {
                    var w = cur[id];
                    try {
                        float now = w.vol.Get(), want = cfg.Capped(now);
                        if (now > want + 0.005f) { w.vol.Set(want); Log("Tope aplicado: " + Pct(now) + " a " + Pct(want)); }
                        if (Math.Abs(want - w.shown) > 0.004f) {
                            if (w.shown >= 0) Log((w.voice ? "Volumen Voice: " : "Volumen: ") + Pct(want));
                            w.shown = want; if (!w.voice) { dirty = DateTime.Now; pending = want; }
                        }
                        if (sync) { w.vol.Resync(want); lastSync = DateTime.Now; Log("Volumen reenviado al hardware (" + Pct(want) + ")"); }
                        if (!w.voice && dirty.HasValue && (DateTime.Now - dirty.Value).TotalSeconds > 2 && DateTime.Now > w.settle) {
                            dirty = null; lock (cfgLock) cfg.last_vol = pending; Save();
                        }
                    } catch (Exception) { w.vol.Dispose(); cur.Remove(id); Log("Se perdio el acceso a una salida de los A30"); }
                }
            } catch (Exception e) { if (tick % 40 == 1) Log("Aviso: " + e.Message); }
            Thread.Sleep(250);
        }
    }

    // ---- Senales del receptor: solo lectura --------------------------------------
    static void WatchHid() {
        var len = new Dictionary<string, int> { { "COL02", 2 }, { "COL03", 2 }, { "COL04", 271 }, { "COL05", 46 } };
        while (true) {
            try {
                using (var hid = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\HID"))
                    foreach (string dev in hid.GetSubKeyNames().Where(n => n.StartsWith("VID_9886&PID_0050", StringComparison.OrdinalIgnoreCase))) {
                        string col = len.Keys.FirstOrDefault(c => dev.EndsWith(c, StringComparison.OrdinalIgnoreCase)); if (col == null) continue;
                        using (var k = hid.OpenSubKey(dev)) foreach (string inst in k.GetSubKeyNames())
                            Listen(@"\\?\HID#" + dev + "#" + inst + "#{4d1e55b2-f16f-11cf-88cb-001111000030}", col, len[col]);
                    }
            } catch (Exception) { }
            Thread.Sleep(5000);
        }
    }
    static void Listen(string path, string col, int n) {
        lock (hidOpen) if (hidOpen.Contains(path)) return;
        var h = CreateFile(path, 0x80000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero); if (h.IsInvalid) return;
        lock (hidOpen) hidOpen.Add(path);
        new Thread(() => {
            string prev = "";
            try {
                using (var fs = new FileStream(h, FileAccess.Read, n, true)) {
                    var b = new byte[n];
                    while (true) {
                        int r = fs.ReadAsync(b, 0, n).Result; if (r <= 0) break;
                        string x = BitConverter.ToString(b, 0, Math.Min(r, 32)); if (x == prev) continue;
                        prev = x; Log("Se\u00F1al " + col + " " + x);
                        if (col != "COL05") Interlocked.Exchange(ref signalAt, DateTime.UtcNow.Ticks);
                    }
                }
            } catch (Exception) { }
            lock (hidOpen) hidOpen.Remove(path);
        }) { IsBackground = true }.Start();
    }

    static bool Resync() {
        bool any = false;
        foreach (var e in Audio.A30s(0)) using (var v = new Vol(e.id)) { v.Resync(cfg.Capped(v.Get())); any = true; }
        Log(any ? "Volumen reenviado a petici\u00F3n" : "No se encontraron los A30"); return any;
    }

    // ---- Panel web, solo en 127.0.0.1 ---------------------------------------------
    static void Serve(TcpListener l) {
        while (true) {
            TcpClient c; try { c = l.AcceptTcpClient(); } catch (SocketException) { return; }
            ThreadPool.QueueUserWorkItem(_ => { using (c) try { Handle(c); } catch (Exception) { } });
        }
    }
    static void Reply(Stream s, string code, string type, string body) {
        byte[] b = Encoding.UTF8.GetBytes(body);
        byte[] h = Encoding.ASCII.GetBytes("HTTP/1.1 " + code + "\r\nContent-Type: " + type + "\r\nContent-Length: " + b.Length +
            "\r\nCache-Control: no-store\r\nX-Frame-Options: DENY\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n");
        s.Write(h, 0, h.Length); s.Write(b, 0, b.Length);
    }
    static void Handle(TcpClient c) {
        var s = c.GetStream(); s.ReadTimeout = 5000; s.WriteTimeout = 5000;
        var buf = new MemoryStream(); var t = new byte[4096]; string text; int end;
        do {
            int n = s.Read(t, 0, t.Length); if (n == 0 || buf.Length > 32768) return;
            buf.Write(t, 0, n); text = Encoding.GetEncoding(28591).GetString(buf.ToArray()); end = text.IndexOf("\r\n\r\n");
        } while (end < 0);
        string[] head = text.Substring(0, end).Split(new[] { "\r\n" }, StringSplitOptions.None);
        var hd = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string l in head.Skip(1)) { int i = l.IndexOf(':'); if (i > 0) hd[l.Substring(0, i)] = l.Substring(i + 1).Trim(); }
        string v;
        // Host evita ataques de DNS rebinding; la clave evita que otra web, u otra cuenta de esta PC, use la API.
        if (!hd.TryGetValue("Host", out v) || v != "127.0.0.1:" + port) { Reply(s, "403 Forbidden", "text/plain", ""); return; }
        string[] rq = head[0].Split(' '); string what = rq.Length > 1 ? rq[0] + " " + rq[1] : "";
        if (what == "GET " + PanelPath) { Reply(s, "200 OK", "text/html; charset=utf-8", page.Replace("__TOKEN__", token)); return; }
        if (!hd.TryGetValue("X-A30", out v) || v != token) { Reply(s, "403 Forbidden", "text/plain", ""); return; }
        int len = 0; if (hd.TryGetValue("Content-Length", out v)) int.TryParse(v, out len);
        if (len < 0 || len > 32768) { Reply(s, "413 Payload Too Large", "text/plain", ""); return; }
        while (buf.Length < end + 4 + len) { int n = s.Read(t, 0, t.Length); if (n == 0) return; buf.Write(t, 0, n); }
        if (what == "GET /api/state") Reply(s, "200 OK", "application/json", Json().Serialize(State()));
        else if (what == "POST /api/do") {
            bool ok; try { ok = Do(Json().Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(buf.ToArray(), end + 4, len))); }
            catch (Exception e) { Log("No se pudo aplicar: " + e.Message); ok = false; }
            Reply(s, "200 OK", "application/json", ok ? "{\"ok\":true}" : "{\"ok\":false}");
        } else Reply(s, "404 Not Found", "text/plain", "");
    }
    static object Level(int flow) {
        var e = Audio.Primary(flow); if (e == null) return null;
        try { using (var v = new Vol(e.id)) return new Dictionary<string, object> { { "vol", v.Get() }, { "muted", v.Muted } }; } catch (Exception) { return null; }
    }
    static object State() {
        List<string> log; lock (logLock) log = lines.Take(80).ToList();
        return new Dictionary<string, object> {
            { "out", Level(0) }, { "mic", Level(1) },
            { "outputs", Audio.List(0).Select(e => new Dictionary<string, object> { { "id", e.id }, { "name", e.name }, { "default", e.isDefault } }).ToList() },
            { "apps", Audio.Apps() }, { "cfg", cfg }, { "installed", File.Exists(Path.Combine(home, "instalado")) }, { "autostart", File.Exists(StartupLink) }, { "log", log } };
    }
    static float? Num(Dictionary<string, object> d, string k) {
        object o; if (!d.TryGetValue(k, out o) || o == null || o is bool || o is string) return null;
        float f = Convert.ToSingle(o); return f >= 0 && f <= 1 ? f : (float?)null;
    }
    static bool? Flag(Dictionary<string, object> d, string k) { object o; return d.TryGetValue(k, out o) && o is bool ? (bool)o : (bool?)null; }

    static bool Do(Dictionary<string, object> d) {
        string what = (string)d["do"]; float? vol = Num(d, "vol"); bool? muted = Flag(d, "muted");
        switch (what) {
            case "out": case "mic": {
                var e = Audio.Primary(what == "out" ? 0 : 1); if (e == null) return false;
                using (var v = new Vol(e.id)) { if (vol.HasValue) v.Set(what == "out" ? cfg.Capped(vol.Value) : vol.Value); if (muted.HasValue) v.Muted = muted.Value; }
                return true;
            }
            case "app": Audio.SetApp((string)d["name"], vol, muted); return true;
            case "default": {
                string id = (string)d["id"]; if (!Audio.List(0).Any(e => e.id == id)) return false;
                Audio.SetDefault(id); Log("Salida predeterminada cambiada"); return true;
            }
            case "cfg":
                lock (cfgLock) {
                    cfg.restore = Flag(d, "restore") ?? cfg.restore; cfg.limit = Flag(d, "limit") ?? cfg.limit;
                    cfg.auto_resync = Flag(d, "auto_resync") ?? cfg.auto_resync; cfg.cap = Math.Max(0.1f, Num(d, "cap") ?? cfg.cap);
                }
                Save(); return true;
            case "resync": return Resync();
            case "profile": case "profile_save": {
                var p = cfg.profiles[Convert.ToInt32(d["i"])]; var o = Audio.Primary(0); var m = Audio.Primary(1); if (o == null) return false;
                bool save = what == "profile_save";
                using (var v = new Vol(o.id)) if (save) p.vol = v.Get(); else v.Set(cfg.Capped(p.vol));
                if (m != null) using (var v = new Vol(m.id)) if (save) p.mic = v.Get(); else v.Set(p.mic);
                if (save) Save(); Log((save ? "Perfil guardado: " : "Perfil: ") + p.name); return true;
            }
            case "mark": Log("\u2605 MARCA: aqu\u00ED pas\u00F3 el fallo"); return true;
            case "autostart":
                if (Flag(d, "on") == true) Shortcut(StartupLink, true); else File.Delete(StartupLink);
                return File.Exists(StartupLink) == (Flag(d, "on") == true);
        }
        return false;
    }

    // ---- Accesos directos, icono y bandeja ------------------------------------------
    static string StartupLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "A30 Rosa.lnk"); } }
    static void Shortcut(string at, bool background) { Shortcut(at, home, background); }
    public static void Shortcut(string at, string dir, bool background) {
        Type t = Type.GetTypeFromProgID("WScript.Shell"); object sh = Activator.CreateInstance(t);
        object l = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { at });
        Action<string, object> set = (k, v) => l.GetType().InvokeMember(k, BindingFlags.SetProperty, null, l, new object[] { v });
        set("TargetPath", Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"));
        set("Arguments", "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + Path.Combine(dir, "A30Rosa.ps1") + "\"" + (background ? " -Fondo" : ""));
        set("WorkingDirectory", dir); set("IconLocation", Path.Combine(dir, "lazo2.ico")); set("WindowStyle", 7); set("Description", "Panel de los Astro A30");
        l.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, l, null);
        Marshal.ReleaseComObject(l); Marshal.ReleaseComObject(sh);
    }
    // Icono "Lazo", en una cuadricula de 64. El mismo dibujo esta en src/panel.html.
    static GraphicsPath Round(float x, float y, float w, float h, float r) {
        var p = new GraphicsPath(); float d = r * 2;
        p.AddArc(x, y, d, d, 180, 90); p.AddArc(x + w - d, y, d, d, 270, 90); p.AddArc(x + w - d, y + h - d, d, d, 0, 90); p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }
    static Bitmap Draw(int n) {
        var b = new Bitmap(n, n, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(b)) {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.ScaleTransform(n / 64f, n / 64f);
            using (var bg = new LinearGradientBrush(new PointF(0, 0), new PointF(64, 64), Color.White, Color.White)) using (var p = Round(1, 1, 62, 62, 19)) {
                bg.InterpolationColors = new ColorBlend { Colors = new[] { Color.FromArgb(255, 156, 196), Color.FromArgb(243, 169, 214), Color.FromArgb(201, 176, 247) }, Positions = new[] { 0f, 0.55f, 1f } };
                g.FillPath(bg, p);
            }
            if (n >= 32) { // en tamanos chicos el brillo solo ensucia
                using (var sh = new LinearGradientBrush(new RectangleF(0, 3, 64, 30), Color.FromArgb(150, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f)) using (var p = Round(5, 4.5f, 54, 26, 13)) g.FillPath(sh, p);
                using (var edge = new Pen(Color.FromArgb(190, 255, 255, 255), 1.5f)) using (var p = Round(2, 2, 60, 60, 18)) g.DrawPath(edge, p);
            }
            using (var band = new Pen(Color.White, 5.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) using (var p = new GraphicsPath()) {
                p.AddLine(17, 40, 17, 36); p.AddArc(17, 21, 30, 30, 180, 180); p.AddLine(47, 36, 47, 40); g.DrawPath(band, p);
            }
            foreach (float x in new[] { 11f, 41f }) using (var p = Round(x, 35, 12, 18, 6)) g.FillPath(Brushes.White, p);
            using (var rose = new SolidBrush(Color.FromArgb(184, 58, 114))) using (var soft = new Pen(Color.FromArgb(184, 58, 114), 3) { LineJoin = LineJoin.Round })
                foreach (float x in new[] { 23.5f, 40.5f }) { var t = new[] { new PointF(32, 19.5f), new PointF(x, 15), new PointF(x, 24) }; g.FillPolygon(rose, t); g.DrawPolygon(soft, t); }
            using (var knot = new SolidBrush(Color.FromArgb(143, 36, 86))) using (var p = Round(29.3f, 16.7f, 5.4f, 5.6f, 2.3f)) g.FillPath(knot, p);
        }
        return b;
    }
    static byte[] Dib(Bitmap b) {
        int n = b.Width; var m = new MemoryStream(); var w = new BinaryWriter(m);
        w.Write(40); w.Write(n); w.Write(2 * n); w.Write((short)1); w.Write((short)32); w.Write(new byte[24]);
        for (int y = n - 1; y >= 0; y--) for (int x = 0; x < n; x++) w.Write(b.GetPixel(x, y).ToArgb());
        w.Write(new byte[(n + 31) / 32 * 4 * n]); return m.ToArray();
    }
    public static void WriteIcon(string path) {
        int[] sizes = { 16, 20, 24, 32, 48, 64, 256 };
        var data = sizes.Select(n => { using (var b = Draw(n)) { if (n < 256) return Dib(b); var m = new MemoryStream(); b.Save(m, ImageFormat.Png); return m.ToArray(); } }).ToList();
        using (var w = new BinaryWriter(File.Create(path))) {
            w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length); int off = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++) { byte s = (byte)sizes[i]; w.Write(s); w.Write(s); w.Write((short)0); w.Write((short)1); w.Write((short)32); w.Write(data[i].Length); w.Write(off); off += data[i].Length; }
            foreach (var d in data) w.Write(d);
        }
    }
    // Tamano real del icono de la bandeja segun la escala de la pantalla.
    static int TraySize() { int n = 16; var t = new Thread(() => { SetThreadDpiAwarenessContext(new IntPtr(-4)); n = (int)(16 * GetDpiForSystem() / 96); }); t.Start(); t.Join(); return n; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageTimeoutW")] static extern IntPtr SendText(IntPtr h, uint m, IntPtr w, string l, uint flags, uint ms, out IntPtr res);
    // La pagina deja su titulo en blanco; el nombre se pone a la ventana, que es lo que muestra la barra de tareas.
    internal static IntPtr PanelWindow() {
        IntPtr h = FindWindow("Chrome_WidgetWin_1", "\u2800\u2800\u2800"), r;
        if (h == IntPtr.Zero) return FindWindow("Chrome_WidgetWin_1", "A30 Rosa");
        SendText(h, 0x0C, IntPtr.Zero, "A30 Rosa", 2, 500, out r); return h;
    }
    // Acopla el panel al borde derecho, a toda la altura libre de la pantalla principal.
    static void Dock(IntPtr h) {
        SetThreadDpiAwarenessContext(new IntPtr(-4));
        int none = -2; DwmSetWindowAttribute(h, 34, ref none, 4); // sin linea de borde
        RECT work, win, seen;
        ShowWindow(h, 9);
        if (!SystemParametersInfo(0x30, 0, out work, 0) || !GetWindowRect(h, out win)) return;
        if (DwmGetWindowAttribute(h, 9, out seen, 16) != 0) seen = win; // descuenta el borde invisible
        int l = seen.L - win.L, t = seen.T - win.T, r = win.R - seen.R, b = win.B - seen.B, width = (int)(400 * GetDpiForSystem() / 96);
        SetWindowPos(h, IntPtr.Zero, work.R - width - l, work.T - t, width + l + r, work.B - work.T + t + b, 0x14);
    }
    // La pagina usa un icono vacio para dejar limpio el titulo; aqui se le da el suyo a la barra de tareas.
    static IntPtr bigIcon, smallIcon;
    static void TaskbarIcon(IntPtr h) {
        if (bigIcon == IntPtr.Zero) using (var b = Draw(48)) using (var c = Draw(32)) { bigIcon = b.GetHicon(); smallIcon = c.GetHicon(); }
        for (int i = 0; i < 6; i++) { IntPtr r; SendMessageTimeout(h, 0x80, new IntPtr(1), bigIcon, 2, 1000, out r); SendMessageTimeout(h, 0x80, IntPtr.Zero, smallIcon, 2, 1000, out r); Thread.Sleep(700); }
    }
    // Contorno visible del panel, sin el borde invisible de Windows.
    internal static Rectangle Visible(IntPtr h) {
        RECT r; if (DwmGetWindowAttribute(h, 9, out r, 16) != 0) GetWindowRect(h, out r);
        return Rectangle.FromLTRB(r.L, r.T, r.R, r.B);
    }
    internal static float Scale() { return GetDpiForSystem() / 96f; }
    static void HaloLoop() { SetThreadDpiAwarenessContext(new IntPtr(-4)); using (var h = new Halo()) Application.Run(); }
    static void ClosePanel() {
        IntPtr h = PanelWindow(); if (h == IntPtr.Zero) return;
        PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero);
        for (int i = 0; i < 30 && PanelWindow() != IntPtr.Zero; i++) Thread.Sleep(100);
    }
    static void OpenPanel(string at) { // at: puerto y ruta con la clave
        IntPtr open = PanelWindow();
        if (open != IntPtr.Zero) { var d = new Thread(() => Dock(open)); d.Start(); d.Join(); SetForegroundWindow(open); return; }
        var th = new Thread(() => {
            for (int i = 0; i < 100; i++) { Thread.Sleep(100); IntPtr h = PanelWindow(); if (h != IntPtr.Zero) { Thread.Sleep(150); Dock(h); TaskbarIcon(h); return; } }
        }); // en primer plano: termina de acoplar aunque el proceso solo abra el panel
        th.Start();
        string url = "http://127.0.0.1:" + at;
        try { Process.Start(new ProcessStartInfo("msedge.exe", "--app=" + url + " --user-data-dir=\"" + F("panel") + "\" --window-size=400,900 --install-autogenerated-theme=255,190,214 --disable-sync --disable-features=msImplicitSignin --no-first-run --no-default-browser-check --disable-background-mode") { UseShellExecute = true }); }
        catch (Exception) { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
    }

    public static void Run(string homeDir, string dataDir, bool background) {
        home = homeDir; data = dataDir; Directory.CreateDirectory(data);
        bool mine; mutex = new Mutex(true, @"Local\A30RosaPS", out mine);
        if (!mine) { if (!background && File.Exists(F("puerto"))) OpenPanel(File.ReadAllText(F("puerto"))); return; }
        ClosePanel(); // uno anterior ya no tendria conexion
        page = File.ReadAllText(Path.Combine(home, "panel.html"), Encoding.UTF8);
        var rnd = new byte[16]; using (var g = System.Security.Cryptography.RandomNumberGenerator.Create()) g.GetBytes(rnd);
        token = BitConverter.ToString(rnd).Replace("-", "").ToLowerInvariant();
        var log = new FileInfo(F("diagnostico.log")); if (log.Exists && log.Length > 2000000) log.Delete();
        Load(); Log("A30 Rosa iniciado (PowerShell)");
        TcpListener l = null;
        for (port = 47830; port < 47850; port++) { try { l = new TcpListener(IPAddress.Loopback, port); l.ExclusiveAddressUse = true; l.Start(); break; } catch (SocketException) { l = null; } }
        if (l == null) { Log("No hay ning\u00FAn puerto local libre"); return; }
        string at = port + PanelPath; File.WriteAllText(F("puerto"), at);
        foreach (ThreadStart f in new ThreadStart[] { WatchVolume, WatchHid, () => Serve(l) }) new Thread(f) { IsBackground = true }.Start();

        var halo = new Thread(HaloLoop) { IsBackground = true }; halo.SetApartmentState(ApartmentState.STA); halo.Start();
        var menu = new ContextMenuStrip();
        menu.Items.Add("Abrir panel", null, (a, b) => OpenPanel(at));
        menu.Items.Add("Resincronizar volumen", null, (a, b) => ThreadPool.QueueUserWorkItem(_ => { try { Resync(); } catch (Exception) { } }));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Salir", null, (a, b) => Application.Exit());
        using (var bmp = Draw(TraySize())) {
            IntPtr h = bmp.GetHicon();
            tray = new NotifyIcon { Icon = Icon.FromHandle(h), Text = "A30 Rosa", ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += (a, b) => { if (b.Button == MouseButtons.Left) OpenPanel(at); };
            if (!background) OpenPanel(at);
            Application.Run();
            ClosePanel(); tray.Visible = false; tray.Dispose(); DestroyIcon(h);
        }
        l.Stop(); try { File.Delete(F("puerto")); } catch (IOException) { }
        mutex.ReleaseMutex();
    }
}
}
