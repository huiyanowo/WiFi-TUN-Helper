using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;
using System.Threading;

namespace CampusTun {
    internal sealed class Radio {
        internal Guid Id;
        internal uint Index;
        internal string Name="", Description="", Profile="";
        internal bool Physical, Hidden, IPv4Connected;
        internal bool? Forwarding;
        internal int Operational, Media, Admin;

        internal bool Up { get { return Operational==1 && Admin!=2 && Media!=2; } }
        internal bool Eligible { get {
            return Physical && Id!=Guid.Empty && Index!=0 && Up && IPv4Connected && Forwarding.HasValue;
        } }
        internal string Status { get {
            if(Operational==6) return "设备未就绪";
            if(Admin==2) return "已禁用";
            if(Up) return "已连接";
            if(Media==2 || Operational==2) return "未连接";
            if(Operational==5) return "休眠中";
            if(Operational==7) return "链路断开";
            return "状态未知";
        } }
        internal string Label { get { return (Index==0 ? "—" : "#"+Index) + "   " + Name; } }
        internal string Network { get { return !Up ? "—" : (Profile.Length>0 ? Profile : (Physical ? "未识别" : "—")); } }
        internal string ForwardingText { get {
            return Forwarding.HasValue ? (Forwarding.Value ? "已开启" : "已关闭") : "—";
        } }
    }

    internal sealed class Snapshot {
        internal readonly List<Radio> Radios = new List<Radio>();
        internal bool TunUp, VergeOpen;
        internal bool? TunSetting;
        internal bool Multiple { get { return Radios.Count(r=>r.Physical && r.Up)>1; } }
        internal Radio Target(Guid? pinned) {
            var matches=Radios.Where(r=>r.Physical && r.Up && (!pinned.HasValue || r.Id==pinned.Value)).ToArray();
            if(matches.Length!=1 || !matches[0].Eligible) return null;
            var hit=matches[0];
            return Radios.Count(r=>r.Index==hit.Index)==1 && Radios.Count(r=>r.Id==hit.Id)==1 ? hit : null;
        }
        internal bool CanAuto(bool early) { return TunUp || (early && VergeOpen); }
        internal bool ShouldApply(Radio r,bool active,bool early) {
            return active && r!=null && r.Eligible && CanAuto(early) && r.Forwarding==true;
        }
        static void Query(string sql,bool includeHidden,Action<ManagementObject> read) {
            using(var q=new ManagementObjectSearcher(@"root\StandardCimv2",sql)) {
                if(includeHidden) q.Options.Context.Add("IncludeHidden",true);
                using(var rows=q.Get()) foreach(ManagementObject row in rows)
                    using(row) read(row);
            }
        }
        internal static Snapshot Read() {
            var snapshot=new Snapshot();
            const string sql="SELECT Name,InterfaceDescription,InterfaceGuid,InterfaceIndex,InterfaceType,NdisPhysicalMedium,"+
                "HardwareInterface,Virtual,Hidden,InterfaceOperationalStatus,MediaConnectState,InterfaceAdminStatus "+
                "FROM MSFT_NetAdapter WHERE InterfaceType=71 OR NdisPhysicalMedium=9 OR NdisPhysicalMedium=1 OR Name='Mihomo'";
            Query(sql,true,delegate(ManagementObject item) {
                string name=Convert.ToString(item["Name"]), desc=Convert.ToString(item["InterfaceDescription"]);
                int op=Convert.ToInt32(item["InterfaceOperationalStatus"]);
                if(name=="Mihomo" && desc=="Meta Tunnel") { snapshot.TunUp=(op==1); return; }
                int medium=Convert.ToInt32(item["NdisPhysicalMedium"]);
                if(Convert.ToInt32(item["InterfaceType"])!=71 && medium!=1 && medium!=9) return;
                Guid guid;
                Guid.TryParse(Convert.ToString(item["InterfaceGuid"]),out guid);
                snapshot.Radios.Add(new Radio {
                    Id=guid, Index=Convert.ToUInt32(item["InterfaceIndex"]), Name=name, Description=desc,
                    Physical=Object.Equals(item["HardwareInterface"],true) && Object.Equals(item["Virtual"],false),
                    Hidden=Convert.ToBoolean(item["Hidden"]), Operational=op,
                    Media=Convert.ToInt32(item["MediaConnectState"]), Admin=Convert.ToInt32(item["InterfaceAdminStatus"])
                });
            });
            snapshot.Radios.Sort((a,b)=>a.Index.CompareTo(b.Index));
            var seen=new HashSet<uint>();
            Query("SELECT InterfaceIndex,InterfaceAlias,ConnectionState,Forwarding FROM MSFT_NetIPInterface WHERE AddressFamily=2",false,
                delegate(ManagementObject item) {
                    uint index=Convert.ToUInt32(item["InterfaceIndex"]);
                    var r=snapshot.Radios.Find(x=>x.Index==index);
                    if(r==null) return;
                    if(!seen.Add(index) || !String.Equals(Convert.ToString(item["InterfaceAlias"]),r.Name,StringComparison.OrdinalIgnoreCase)) {
                        r.IPv4Connected=false; r.Forwarding=null; return;
                    }
                    r.IPv4Connected=Convert.ToInt32(item["ConnectionState"])==1;
                    if(item["Forwarding"]==null) return;
                    int flag=Convert.ToInt32(item["Forwarding"]);
                    if(flag==0 || flag==1) r.Forwarding=flag==1;
                });
            // Network names are shown in the UI only. A missing network profile is common during sign-in.
            try {
                Query("SELECT Name,InterfaceIndex FROM MSFT_NetConnectionProfile",false,delegate(ManagementObject item) {
                    uint index=Convert.ToUInt32(item["InterfaceIndex"]);
                    var r=snapshot.Radios.Find(x=>x.Index==index);
                    if(r!=null && r.Up) r.Profile=Convert.ToString(item["Name"]);
                });
            } catch (ManagementException) { }
              catch (UnauthorizedAccessException) { }
            foreach(var process in Process.GetProcessesByName("clash-verge")) {
                snapshot.VergeOpen=true; process.Dispose();
            }
            snapshot.TunSetting=TunLink.ReadSwitch();
            return snapshot;
        }
    }

    internal sealed class TunSession {
        string previous;
        internal void Reset() { previous=null; }
        internal bool OnRead(Snapshot s,Radio target,bool active,bool repeat) {
            string key=active && s.TunUp && target!=null && target.Eligible
                ? target.Id.ToString("D") + "/" + target.Index + "/" + target.Profile : null;
            bool first=key!=null && key!=previous;
            previous=key;
            return first && repeat;
        }
    }

    internal enum Operation { AutoOff, ReconnectOff, ManualOff, ManualOn, SyncEnable, SyncDisable }

    // Use the explicit Verge switch and the actual adapter together.
    internal sealed class TunLink {
        long? offSince;
        Guid lastAdapter;
        internal bool Waiting { get; private set; }
        internal void Reset() { offSince=null; Waiting=false; lastAdapter=Guid.Empty; }
        internal static bool? Parse(TextReader reader) {
            string line;
            for(int i=0;i<4096 && (line=reader.ReadLine())!=null;i++) {
                if(!line.StartsWith("enable_tun_mode:",StringComparison.Ordinal)) continue;
                bool value;
                return Boolean.TryParse(line.Substring("enable_tun_mode:".Length).Trim(),out value) ? (bool?)value : null;
            }
            return null;
        }
        internal static bool? ReadSwitch() {
            try {
                string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    @"io.github.clash-verge-rev.clash-verge-rev\verge.yaml");
                using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
                    if(file.Length>1024*1024) return null;
                    using(var reader=new StreamReader(file)) return Parse(reader);
                }
            } catch(IOException) { return null; } catch(UnauthorizedAccessException) { return null; }
        }
        internal Operation? Plan(Snapshot s,Radio r,bool enabled,bool repeat,long ms) {
            if(!enabled || s==null || r==null || !r.Eligible || !s.TunSetting.HasValue ||
                s.TunSetting.Value!=s.TunUp || (!s.TunUp && !s.VergeOpen)) { Reset(); return null; }
            if(s.TunUp) {
                Reset();
                if(r.Forwarding==true || repeat) return Operation.SyncDisable;
                return null;
            }
            if(!offSince.HasValue || lastAdapter!=r.Id) { offSince=ms; lastAdapter=r.Id; }
            Waiting=ms-offSince.Value<1800;
            if(!Waiting && r.Forwarding==false) return Operation.SyncEnable;
            return null;
        }
    }

    internal static class ForwardingCommand {
        internal static bool Enables(Operation action) {
            return action==Operation.ManualOn || action==Operation.SyncEnable;
        }
        internal static bool SameTarget(Radio requested, Radio current) {
            return requested!=null && current!=null && current.Eligible &&
                requested.Id==current.Id && requested.Index==current.Index && requested.Profile==current.Profile;
        }
        // Re-enumerate at execution. Never interpolate user-controlled names or SSIDs.
        internal static string Script(Radio target,bool pinned,Operation action,bool early,bool preview) {
            if(target==null || !target.Eligible) throw new InvalidOperationException("No eligible physical Wi-Fi adapter.");
            bool manual=action==Operation.ManualOff || action==Operation.ManualOn;
            bool newTun=action==Operation.ReconnectOff;
            bool sync=action==Operation.SyncEnable || action==Operation.SyncDisable;
            string desired=Enables(action) ? "Enabled" : "Disabled";
            return @"
$ErrorActionPreference = 'Stop'
try {
    $id = [guid]'@GUID@'
    $idx = [uint32]@INDEX@
    if (-not @MANUAL@ -and -not @SYNC@) {
        $tun = @(Get-NetAdapter -Name 'Mihomo' -ErrorAction SilentlyContinue | Where-Object { $_.InterfaceDescription -ceq 'Meta Tunnel' -and $_.Status -eq 'Up' })
        if ($tun.Count -ne 1 -and -not (@EARLY@ -and (Get-Process -Name 'clash-verge' -ErrorAction SilentlyContinue))) { exit 11 }
    }
    $ip = @(Get-NetIPInterface -InterfaceIndex $idx -AddressFamily IPv4 -PolicyStore ActiveStore -ErrorAction SilentlyContinue)
    if ($ip.Count -ne 1 -or $ip[0].ConnectionState -ne 'Connected') { exit 10 }
    if (-not @FORCE@ -and $ip[0].Forwarding -ne 'Enabled') { exit 12 }
    $adapters = @(Get-NetAdapter -IncludeHidden -ErrorAction Stop)
    $wifi = @($adapters | Where-Object {
        ($_.InterfaceType -eq 71 -or $_.NdisPhysicalMedium -in 1,9) -and
        $_.HardwareInterface -eq $true -and $_.Virtual -eq $false -and $_.Status -eq 'Up'
    })
    if (-not @PINNED@ -and $wifi.Count -gt 1) { exit 17 }
    $nic = @($wifi | Where-Object { [guid]$_.InterfaceGuid -eq $id -and $_.ifIndex -eq $idx })
    if ($nic.Count -ne 1 -or $nic[0].Name -ne $ip[0].InterfaceAlias) { exit 10 }
    if (@SYNC@) {
        $up = @($adapters | Where-Object { $_.Name -eq 'Mihomo' -and $_.InterfaceDescription -eq 'Meta Tunnel' -and $_.Status -eq 'Up' }).Count -gt 0
        if ($up -ne @WANTTUN@) { exit 11 }
        if (-not $up -and -not (Get-Process -Name 'clash-verge' -ErrorAction SilentlyContinue)) { exit 11 }
        $path = [IO.Path]::Combine([Environment]::GetFolderPath('ApplicationData'),'io.github.clash-verge-rev.clash-verge-rev\verge.yaml')
        try {
            $value = $null
            foreach ($line in [IO.File]::ReadLines($path)) {
                if ($line -cmatch '^enable_tun_mode:\s*(true|false)\s*$') { $value = $Matches[1]; break }
            }
            if ($value -ne '@EXPECTED@') { exit 11 }
        } catch { exit 11 }
    }
    Set-NetIPInterface -InterfaceIndex $idx -AddressFamily IPv4 -Forwarding @DESIRED@ -PolicyStore ActiveStore -Confirm:$false @PREVIEW@
    if (@DRYRUN@) { exit 0 }
    $verify = @(Get-NetIPInterface -InterfaceIndex $idx -AddressFamily IPv4 -PolicyStore ActiveStore)
    if ($verify.Count -ne 1 -or $verify[0].Forwarding -ne '@DESIRED@') { exit 13 }
    exit 0
} catch {
    [Console]::Error.WriteLine($_.Exception.Message)
    exit 14
}
".Replace("@GUID@",target.Id.ToString("D")).Replace("@INDEX@",target.Index.ToString(CultureInfo.InvariantCulture))
 .Replace("@SYNC@",sync ? "$true" : "$false").Replace("@WANTTUN@",Enables(action) ? "$false" : "$true")
 .Replace("@EXPECTED@",Enables(action) ? "false" : "true").Replace("@DESIRED@",desired).Replace("@MANUAL@",manual ? "$true" : "$false").Replace("@EARLY@",early && !newTun ? "$true" : "$false")
 .Replace("@FORCE@",manual || newTun || sync ? "$true" : "$false").Replace("@PINNED@",pinned ? "$true" : "$false")
 .Replace("@DRYRUN@",preview ? "$true" : "$false").Replace("@PREVIEW@",preview ? "-WhatIf" : "");
        }
        internal static int Run(Radio target,bool pinned,Operation action,bool early,bool preview,CancellationToken cancel,out string detail) {
            detail = "";
            string folder = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0");
            string code = Script(target,pinned,action,early,preview);
            var psi = new ProcessStartInfo(Path.Combine(folder,"powershell.exe"),
                "-NoLogo -NoProfile -NonInteractive -Command \"" + code + "\"");
            psi.UseShellExecute = false;
            psi.WorkingDirectory = Environment.SystemDirectory;
            psi.CreateNoWindow = true;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            psi.EnvironmentVariables["PSModulePath"] = Path.Combine(folder,"Modules");
            psi.RedirectStandardError = psi.RedirectStandardOutput = true;
            if (cancel.IsCancellationRequested) return 16;
            using (var p = new Process()) {
                p.StartInfo = psi;
                var output = new StringBuilder();
                DataReceivedEventHandler onText = delegate(object sender, DataReceivedEventArgs e) {
                    if (!String.IsNullOrEmpty(e.Data)) lock(output) { if(output.Length < 2048) output.AppendLine(e.Data); }
                };
                p.OutputDataReceived += onText;
                p.ErrorDataReceived += onText;
                p.Start();
                p.BeginOutputReadLine(); p.BeginErrorReadLine();
                var elapsed = Stopwatch.StartNew();
                while (!p.WaitForExit(100)) {
                    if (cancel.IsCancellationRequested || elapsed.Elapsed.TotalSeconds > 25) {
                        try { p.Kill(); } catch (InvalidOperationException) { }
                        p.WaitForExit(2000);
                        return cancel.IsCancellationRequested ? 16 : 15;
                    }
                }
                p.WaitForExit();
                lock(output) detail = output.ToString().Trim();
                return p.ExitCode;
            }
        }
    }
}
