using System;
using System.Threading;
using CampusTun;
class ReadTest {
    static int count;
    static void Check(bool ok,string why) { if(!ok) throw new Exception(why); count++; }
    static Radio Adapter(uint n,bool physical) {
        return new Radio { Name="Wi-Fi "+n, Index=n, Physical=physical, Id=Guid.NewGuid(), Profile="Home", Admin=1,Media=1,
            Operational=1,IPv4Connected=true,Forwarding=true };
    }
    static int Main(string[] args) { try { return Run(args); } catch(Exception e) { Console.WriteLine(e.GetType().FullName+" "+e.Message+" "+e.StackTrace); return 1; } } static int Run(string[] args) {
        var s=new Snapshot();
        Check(s.Target(null)==null,"No adapter");
        var a=Adapter(3,true); var b=Adapter(29,true); var v=Adapter(5,false);
        s.Radios.Add(v);
        Check(s.Target(null)==null && s.Target(v.Id)==null,"No Wi-Fi Direct target");
        s.Radios.Add(a);
        Check(s.Target(null)==a,"Select primary");
        s.Radios.Add(b);
        Check(s.Target(null)==null && s.Multiple && s.Target(b.Id)==b,"Ask when ambiguous");
        b.Media=2;
        Check(s.Target(null)==a && s.Target(b.Id)==null,"Do not silently switch a pinned target");
        a.Operational=2; b.Media=1;
        Check(s.Target(null)==b,"Follow new connection");
        b.Index=44;
        Check(s.Target(b.Id).Index==44,"Follow renumbering");
        b.IPv4Connected=false;
        Check(s.Target(null)==null,"IPv4 disconnected");
        b.IPv4Connected=true;
        b.Admin=2;
        Check(s.Target(null)==null,"Admin disabled");
        b.Admin=1;
        b.Profile="X'; $invalid = $(123); #";
        b.Name="example-1234";
        string script=ForwardingCommand.Script(s.Target(null),false,Operation.ManualOff,true,true);
        Check(!script.Contains(b.Name) && !script.Contains(b.Profile) && script.Contains("-WhatIf") && script.Contains("[uint32]44"),"No untrusted names");
        foreach(Operation action in Enum.GetValues(typeof(Operation))) {
            string desired=(action==Operation.ManualOn || action==Operation.SyncEnable) ? "Enabled" : "Disabled";
            foreach(bool dry in new[]{true,false}) {
                string cmd=ForwardingCommand.Script(b,false,action,false,dry);
                Check(cmd.Contains("Set-NetIPInterface -InterfaceIndex $idx -AddressFamily IPv4 -Forwarding "+desired+" -PolicyStore ActiveStore"),"Wrong forwarding value");
                Check(cmd.Contains("$verify[0].Forwarding -ne '"+desired+"'"),"Wrong verification");
                Check(cmd.Contains("-WhatIf")==dry && !cmd.Contains("@DESIRED@"),"Preview and replacement");
                Check(!cmd.Contains(b.Name) && !cmd.Contains(b.Profile),"No input interpolation");
            }
        }
        var other=Adapter(b.Index,true);
        other.Profile=b.Profile;
        Check(!ForwardingCommand.SameTarget(b,other),"Different adapter");
        other.Id=b.Id;
        Check(ForwardingCommand.SameTarget(b,other),"Same adapter");
        other.Profile="another";
        Check(!ForwardingCommand.SameTarget(b,other),"Different network");
        other.Profile=b.Profile; other.Index++;
        Check(!ForwardingCommand.SameTarget(b,other),"Different index");
        Check(!ForwardingCommand.SameTarget(b,null),"Unavailable target");
        bool rejected=false;
        try { ForwardingCommand.Script(v,true,Operation.ManualOn,false,true); }
        catch(InvalidOperationException) { rejected=true; }
        Check(rejected,"No manual enable on virtual Wi-Fi");
        foreach(bool connected in new[]{true,false})
        foreach(bool physical in new[]{true,false})
        foreach(bool? forwarding in new bool?[]{true,false,null})
        foreach(bool core in new[]{true,false})
        foreach(bool verge in new[]{true,false})
        foreach(bool early in new[]{true,false})
        foreach(bool active in new[]{true,false}) {
            b.Media=connected?1:2; b.Physical=physical; b.Forwarding=forwarding; s.TunUp=core; s.VergeOpen=verge;
            bool expected=connected && physical && forwarding==true && (core || (early && verge)) && active;
            Check(s.ShouldApply(s.Target(null),active,early)==expected,"Activation");
        }
        b.Physical=true; b.Forwarding=false; b.Media=1; s.TunUp=true;
        var watch=new TunSession();
        Check(!watch.OnRead(s,b,false,true) && watch.OnRead(s,b,true,true) && !watch.OnRead(s,b,true,true),"Once per connection");
        b.Profile="New access point";
        Check(watch.OnRead(s,b,true,true) && !watch.OnRead(s,b,true,true),"Same NIC different profile");
        Check(!watch.OnRead(s,null,true,true) && watch.OnRead(s,b,true,true),"Reconnect");
        s.TunUp=false;
        Check(!watch.OnRead(s,b,true,true),"TUN off");
        s.TunUp=true;
        Check(watch.OnRead(s,b,true,true),"TUN switch");
        watch.Reset();
        Check(!watch.OnRead(s,b,true,false),"Repeat off");
        watch.Reset();
        Check(watch.OnRead(s,b,true,true),"Resume");
        s.VergeOpen=true;
        var sync=new TunLink();
        s.TunUp=true; s.TunSetting=true;
        b.Forwarding=true;
        Check(sync.Plan(s,b,true,false,0)==Operation.SyncDisable,"TUN on disables forwarding");
        Check(sync.Plan(s,b,false,false,0)==null,"Opt out");
        b.Forwarding=false;
        Check(sync.Plan(s,b,true,false,10)==null,"Off already");
        Check(sync.Plan(s,b,true,true,20)==Operation.SyncDisable,"Force once");
        s.TunUp=false;
        Check(sync.Plan(s,b,true,false,3000)==null,"Adapter crash");
        s.TunSetting=null;
        Check(sync.Plan(s,b,true,false,4000)==null,"No switch");
        s.TunSetting=false;
        Check(sync.Plan(s,b,true,false,5000)==null && sync.Waiting,"Debounce off");
        s.TunUp=true;
        Check(sync.Plan(s,b,true,false,6000)==null,"Disagreement");
        s.TunUp=false;
        Check(sync.Plan(s,b,true,false,7100)==null,"Start over");
        Check(sync.Plan(s,b,true,false,9200)==Operation.SyncEnable,"TUN off enables forwarding");
        b.Forwarding=true;
        Check(sync.Plan(s,b,true,false,11200)==null,"On already");
        b.Forwarding=false;
        s.VergeOpen=false;
        Check(sync.Plan(s,b,true,false,13200)==null,"Do not enable on boot or crash");
        s.VergeOpen=true;
        Check(sync.Plan(s,v,true,false,15200)==null,"Skip virtual");
        Check(sync.Plan(s,b,true,false,17200)==null,"Wait on new Wi-Fi");
        Check(sync.Plan(s,b,false,false,19200)==null,"Pause cancels");
        Check(TunLink.Parse(new System.IO.StringReader("tun_tray_icon: false\nenable_tun_mode: true"))==true,"Parse on");
        Check(TunLink.Parse(new System.IO.StringReader("enable_tun_mode: false"))==false,"Parse off");
        Check(TunLink.Parse(new System.IO.StringReader("enable_tun_mode: null"))==null,"Invalid switch");
        for(int i=0;i<32;i++) {
            string raw=i+"|"+b.Id.ToString("D");
            Check(Options.Decode(raw).Encode()==raw,"Settings round trip");
        }
        Check(!Options.Decode("31|bad").Active && !Options.Decode(null).Linked,"Safe init");
        Console.WriteLine("{0} checks passed.",count);
        if(args.Length==0) return 0;
        dynamic svc=LoginTask.Connect();
        dynamic d=LoginTask.Definition(svc);
        Console.WriteLine("Login definition: count={0}, enabled={1}, limit={2}, interactive={3}, highest={4}, on battery={5}",
            (int)d.Actions.Count,(bool)d.Settings.Enabled,(string)d.Settings.ExecutionTimeLimit,
            (int)d.Principal.LogonType,(int)d.Principal.RunLevel,!(bool)d.Settings.DisallowStartIfOnBatteries);
        dynamic job=d.Actions[1];
        Check((string)job.Arguments=="--tray" && (string)job.Path==LoginTask.Exe && (int)d.Triggers[1].Type==9,"Login trigger");
        string who=(string)d.Triggers[1].UserId;  Check((who==LoginTask.Sid || new System.Security.Principal.NTAccount(who).Translate(typeof(System.Security.Principal.SecurityIdentifier)).Value==LoginTask.Sid) && (int)d.Principal.LogonType==3 && (int)d.Principal.RunLevel==1,"Interactive user");
        Console.WriteLine("Login task currently installed: {0}",LoginTask.IsEnabled());
        if(args[0]=="task") return 0;
        var real=Snapshot.Read();
        Console.WriteLine("Verge setting={0}",real.TunSetting);
        foreach(var r in real.Radios) Console.WriteLine("{0} | physical={1} | hidden={2} | {3} | {4} | forwarding={5} | eligible={6}",r.Label,r.Physical,r.Hidden,r.Status,r.Network,r.ForwardingText,r.Eligible);
        var t=real.Target(null);
        Console.WriteLine("Chosen={0}, TUN={1}, Verge={2}",t==null?"none":t.Label,real.TunUp,real.VergeOpen);
        if(t==null) return 0;
        for(int i=0;i<6;i++) {
            string detail;
            var chosen=t;
            if(i==3) { chosen=Adapter(t.Index,true); chosen.Id=Guid.NewGuid(); }
            Operation action=i==4 ? Operation.SyncDisable : i==5 ? Operation.SyncEnable : i==1 ? Operation.ManualOff : i==2 ? Operation.ReconnectOff : Operation.ManualOn;
            int code=ForwardingCommand.Run(chosen,i==1,action,true,true,CancellationToken.None,out detail);
            Console.WriteLine("WhatIf mode={0} exit={1} {2}",action,code,detail);
            if(i==3 && code!=10) throw new Exception("Stale GUID accepted");
            if(i>=4 && code==11) continue;
            if(i!=3 && code!=0 && !(code==11 && !real.TunUp)) throw new Exception("Preview error");
        }
        return 0;
    }
}



