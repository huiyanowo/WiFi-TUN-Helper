using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using CampusTun;
class SwitchTest {
    // PowerShell runs against synthetic adapters, an in-memory switch, and a recording setter.
    static int Main() {
        var radio=new Radio { Index=47,Id=Guid.NewGuid(),Physical=true,Operational=1,Media=1,Admin=1,IPv4Connected=true,Forwarding=false };
        foreach(bool switchOn in new[]{false,true})
        foreach(bool deviceOn in new[]{false,true})
        foreach(bool enable in new[]{false,true}) {
            var action=enable ? Operation.SyncEnable : Operation.SyncDisable;
            var code=ForwardingCommand.Script(radio,false,action,false,false);
            code=code.Replace("Set-NetIPInterface ","TestSetter ").Replace("Get-NetIPInterface ","TestReader ")
                .Replace("Get-NetAdapter ","TestAdapters ").Replace("Get-Process ","TestProcess ")
                .Replace("[IO.File]::ReadLines($path)","@('enable_tun_mode: "+(switchOn?"true":"false")+"')");
            if(code.Contains("Set-NetIPInterface") || code.Contains("Get-NetAdapter") || code.Contains("ReadLines")) return 2;
            string mocks=@"
$script:flag = 'initial'
function TestProcess { 1 }
function TestReader { [pscustomobject]@{ ConnectionState='Connected'; Forwarding=$script:flag; InterfaceAlias='Mock' } }
function TestAdapters {
    [pscustomobject]@{ Name='Mock'; InterfaceType=71; HardwareInterface=$true; Virtual=$false; Status='Up'; ifIndex=47; InterfaceGuid='@ID@' }
    if(@UP@) { [pscustomobject]@{Name='Mihomo';InterfaceDescription='Meta Tunnel';Status='Up'} }
}
function TestSetter {
    param($InterfaceIndex,$AddressFamily,$Forwarding,$PolicyStore,$Confirm)
    if($InterfaceIndex -ne 47 -or $AddressFamily -ne 'IPv4' -or $PolicyStore -ne 'ActiveStore') { exit 55 }
    $script:flag=$Forwarding
    [Console]::WriteLine($Forwarding)
}
".Replace("@ID@",radio.Id.ToString("D")).Replace("@UP@",deviceOn?"$true":"$false");
            var psi=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),
                "-NoLogo -NoProfile -NonInteractive -Command \""+mocks+code+"\"");
            psi.UseShellExecute=false; psi.RedirectStandardOutput=true;
            psi.CreateNoWindow=true;
            using(var proc=Process.Start(psi)) {
                string actual=proc.StandardOutput.ReadToEnd().Trim();
                proc.WaitForExit();
                bool expected=switchOn==deviceOn && switchOn!=enable;
                Console.WriteLine("Switch={0} adapter={1} request={2} result={3} exit={4}",switchOn,deviceOn,action,actual,proc.ExitCode);
                if(proc.ExitCode!=(expected?0:11) || actual!=(expected?(enable?"Enabled":"Disabled"):"")) return 3;
            }
        }
        return 0;
    }
}
