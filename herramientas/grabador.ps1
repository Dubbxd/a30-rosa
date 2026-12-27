# Grabador de uso de los Astro A30. SOLO LEE: no cambia el volumen ni escribe en los audifonos.
# Anota salidas A30, volumen, saltos, salida predeterminada, apps que suenan (solo su nombre) y senales HID.
param([string]$Carpeta = (Join-Path (Split-Path $PSScriptRoot) 'registros'), [datetime]$Hasta = (Get-Date).Date.AddDays(1))
$nuevo = $false
$mutex = New-Object Threading.Mutex($true, 'Local\A30Grabador', [ref]$nuevo)
if (-not $nuevo) { 'Ya hay un grabador en marcha.'; return }
$null = New-Item -ItemType Directory -Force $Carpeta
(Get-Process -Id $PID).PriorityClass = 'BelowNormal'

Add-Type -TypeDefinition @'
using System; using System.IO; using System.Threading; using System.Diagnostics; using System.Collections.Generic; using System.Runtime.InteropServices; using Microsoft.Win32.SafeHandles;
[ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class GMM{}
[Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface GEn{ int x(int f,int m,out IntPtr d); [PreserveSig] int GetDefault(int f,int r,out GDev d); [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id,out GDev d);}
[Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface GDev{ [PreserveSig] int Activate(ref Guid i,int c,IntPtr p,[MarshalAs(UnmanagedType.IUnknown)] out object o); int p(int a,out IntPtr q); int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);}
[Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface GVol{ int a(IntPtr p);int b(IntPtr p);int cc(out uint n);int s1(float f,IntPtr g);int s2(float f,IntPtr g);[PreserveSig] int GetDb(out float f);[PreserveSig] int GetSc(out float f);int c1(uint n,float f,IntPtr g);int c2(uint n,float f,IntPtr g);int c3(uint n,out float f);int c4(uint n,out float f);int s3(bool m,IntPtr g);[PreserveSig] int GetMute(out bool m);}
[Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface GMgr{ int a(); int b(); [PreserveSig] int GetEnum(out GSe e);}
[Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface GSe{ [PreserveSig] int GetCount(out int n); [PreserveSig] int Get(int i,[MarshalAs(UnmanagedType.IUnknown)] out object o);}
[Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface GC2{ [PreserveSig] int GetState(out int s); int b(out IntPtr p); int c(IntPtr p,IntPtr g); int d(out IntPtr p); int e(IntPtr p,IntPtr g); int f(out Guid g); int g(IntPtr a,IntPtr b); int h(IntPtr a); int i(IntPtr a); int j(out IntPtr a); int k(out IntPtr a); [PreserveSig] int GetPid(out uint p);}
public static class A30Rec{
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern SafeFileHandle CreateFile(string n,uint a,uint s,IntPtr p,uint c,uint f,IntPtr t);
 static object L=new object(); static HashSet<string> open=new HashSet<string>(); static GEn en=(GEn)(object)new GMM();
 public static string LogPath; const long Max=20000000;
 public static float LastVol; // 0..100, o -1 si no se pudo leer
 public static void W(string s){ lock(L){ var f=new FileInfo(LogPath); if(f.Exists && f.Length>Max) return; File.AppendAllText(LogPath,DateTime.Now.ToString("HH:mm:ss.fff")+"  "+s+"\r\n"); } }
 static void R(object o){ if(o!=null) Marshal.ReleaseComObject(o); }
 public static void Listen(string path,string name,int len){ lock(open){ if(open.Contains(path)) return; } var h=CreateFile(path,0x80000000,3,IntPtr.Zero,3,0x40000000,IntPtr.Zero); if(h.IsInvalid) return; lock(open) open.Add(path); W("ESCUCHA "+name);
  var t=new Thread(()=>{ try{ using(var fs=new FileStream(h,FileAccess.Read,len,true)){ var b=new byte[len]; string prev=""; while(true){ int n=fs.ReadAsync(b,0,len).Result; if(n<=0) break; string x=BitConverter.ToString(b,0,Math.Min(n,40)); if(x!=prev){ prev=x; W("HID "+name+" "+x);} } } }catch{} W("CANAL CERRADO "+name); lock(open) open.Remove(path); }); t.IsBackground=true; t.Start(); }
 public static string Vol(string id){ LastVol=-1; GDev d=null; object o=null; try{ if(en.GetDevice(id,out d)!=0) return "?"; var g=new Guid("5CDF2C82-841E-4546-9722-0CF74078229A"); if(d.Activate(ref g,23,IntPtr.Zero,out o)!=0) return "inactiva"; float s; bool m; var v=(GVol)o; v.GetSc(out s); v.GetMute(out m); LastVol=(float)Math.Round(s*100); return LastVol+"%"+(m?" silenciada":""); }catch{ return "error"; } finally{ R(o); R(d); } }
 public static string Apps(string id){ GDev d=null; object o=null; GSe s=null; var r=new SortedSet<string>(); try{ if(en.GetDevice(id,out d)!=0) return ""; var g=new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"); if(d.Activate(ref g,23,IntPtr.Zero,out o)!=0) return ""; ((GMgr)o).GetEnum(out s); int n; s.GetCount(out n); for(int i=0;i<n;i++){ object c; if(s.Get(i,out c)!=0) continue; int st; uint pid; ((GC2)c).GetState(out st); ((GC2)c).GetPid(out pid); R(c); if(st!=1) continue; try{ using(var p=Process.GetProcessById((int)pid)) r.Add(p.ProcessName); }catch{} } }catch{} finally{ R(s); R(o); R(d); } return String.Join(",",r); }
 public static string Def(){ GDev d=null; try{ if(en.GetDefault(0,1,out d)!=0) return "ninguna"; string id; d.GetId(out id); return id; }catch{ return "error"; } finally{ R(d); } }
}
'@

$len = @{ COL01 = 5; COL02 = 2; COL03 = 2; COL04 = 271; COL05 = 46 }
$raiz = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render'
$nombres = @{}; $antes = @{}; $num = @{}; $apps = @{}; $def = ''; $k = 0
function Get-Nombre($g) {
    if (-not $nombres[$g]) { $nombres[$g] = "$((Get-ItemProperty "$raiz\$g\Properties" -ErrorAction SilentlyContinue).'{b3f8fa53-0004-438e-9003-51a46e139bfc},6')" }
    $nombres[$g]
}
$log = Join-Path $Carpeta ("a30-{0:yyyy-MM-dd}.log" -f (Get-Date))
[A30Rec]::LogPath = $log
[A30Rec]::W("INICIO hasta $($Hasta.ToString('yyyy-MM-dd HH:mm'))")

while ((Get-Date) -lt $Hasta) {
    $act = @{}
    foreach ($d in Get-ChildItem $raiz) {
        if ($d.GetValue('DeviceState') -ne 1) { continue }
        $g = $d.PSChildName
        if ((Get-Nombre $g) -notmatch 'A30') { continue }
        $id = "{0.0.0.00000000}.$g"; $et = "$(Get-Nombre $g) [$($g.Substring(1,8))]"
        $act[$g] = [A30Rec]::Vol($id); $v = [A30Rec]::LastVol
        if (-not $antes.ContainsKey($g)) { [A30Rec]::W("APARECE $et $($act[$g])") }
        elseif ($antes[$g] -ne $act[$g]) {
            $salto = if ($v -ge 0 -and $num[$g] -ge 0 -and $v - $num[$g] -ge 15) { 'SALTO ' } else { '' }
            [A30Rec]::W("${salto}VOL $et $($antes[$g]) -> $($act[$g])")
        }
        $num[$g] = $v
        if ($k % 6 -eq 0) {
            $a = [A30Rec]::Apps($id)
            if ("$($apps[$g])" -ne $a) { [A30Rec]::W("SUENA $et $(if ($a) { $a } else { '(nada)' })"); $apps[$g] = $a }
        }
    }
    $cambio = $false
    foreach ($g in $antes.Keys) { if (-not $act.ContainsKey($g)) { [A30Rec]::W("DESAPARECE $(Get-Nombre $g) [$($g.Substring(1,8))]"); $apps.Remove($g); $cambio = $true } }
    if ($act.Count -gt $antes.Count) { $cambio = $true }
    $antes = $act
    $dd = [A30Rec]::Def()
    if ($dd -ne $def) { $def = $dd; $g = $dd.Split('.')[-1]; [A30Rec]::W("PREDETERMINADA $(if ($g -like '{*') { Get-Nombre $g } else { $g })") }
    if ($cambio -or $k % 120 -eq 0) {
        Get-PnpDevice -PresentOnly -Class HIDClass -ErrorAction SilentlyContinue | Where-Object InstanceId -match '^HID\\VID_9886&PID_0050' | ForEach-Object {
            $c = [regex]::Match($_.InstanceId, 'COL\d\d').Value
            if ($len[$c]) { [A30Rec]::Listen('\\?\' + ($_.InstanceId -replace '\\', '#') + '#{4d1e55b2-f16f-11cf-88cb-001111000030}', $c, $len[$c]) }
        }
    }
    if ($k % 1200 -eq 1199) { [A30Rec]::W("LATIDO $(($act.Values) -join ' / ')") }
    $k++
    Start-Sleep -Milliseconds 500
}
[A30Rec]::W('FIN')
$mutex.ReleaseMutex()
