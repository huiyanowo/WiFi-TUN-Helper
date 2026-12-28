using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using CampusTun;
class Preview {
    const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static void Field(Dashboard win,string name,object val) { typeof(Dashboard).GetField(name,flags).SetValue(win,val); }
    static void Call(Dashboard win,string method) { typeof(Dashboard).GetMethod(method,flags).Invoke(win,null); }
    static void Render(Dashboard window,int page) {
        Call(window,"UpdateChoices"); Call(window,"RefreshUi");
        using(var b=new Bitmap(window.Width,window.Height)) {
            window.DrawToBitmap(b,new Rectangle(0,0,b.Width,b.Height));
            var origin=window.PointToScreen(Point.Empty);
            int pages=(int)typeof(Dashboard).GetProperty("Pages",flags).GetValue(window,null);
            foreach(Control c in window.Controls) {
                if(pages<=1 && (c.Text=="上一页" || c.Text=="下一页")) continue;
                var bounds=c.Bounds;
                bounds.Offset(origin.X-window.Left,origin.Y-window.Top);
                c.DrawToBitmap(b,bounds);
            }
            b.Save("preview"+page+".png");
        }
    }
    [STAThread]
    static void Main() {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using(var w=new Dashboard()) {
            var s=new Snapshot{TunUp=true,VergeOpen=true};
            s.Radios.Add(new Radio {Id=Guid.NewGuid(),Name="WLAN 1",Index=3,Profile="My Wi-Fi",Operational=1,Media=1,Admin=1,Physical=true,IPv4Connected=true,Forwarding=false});
            s.Radios.Add(new Radio {Id=Guid.NewGuid(),Name="本地连接* 11",Index=5,Operational=1,Media=1,Admin=1,Physical=false,IPv4Connected=true,Forwarding=true});
            s.Radios.Add(new Radio {Id=Guid.NewGuid(),Name="本地连接* 8",Index=11,Operational=2,Media=2,Admin=1,Physical=false,Hidden=true,Forwarding=false});
            s.Radios.Add(new Radio {Id=Guid.NewGuid(),Name="本地连接* 9",Index=16,Operational=6,Admin=2,Physical=false,Hidden=true});
            Field(w,"state",s); Field(w,"readTime","最近刷新   10:35:12");
            Render(w,0);
            Field(w,"reading",true);
            var link=(CheckBox)typeof(Dashboard).GetField("linked",flags).GetValue(w);
            var login=(CheckBox)typeof(Dashboard).GetField("login",flags).GetValue(w);
            var toggle=(Button)typeof(Dashboard).GetField("toggle",flags).GetValue(w);
            var trayLink=(ToolStripMenuItem)typeof(Dashboard).GetField("menuLink",flags).GetValue(w);
            s.TunSetting=true;
            link.Checked=true;
            login.Checked=true; // The preview never fires Shown and cannot register tasks or persist settings.
            if(!trayLink.Checked || toggle.Text!="暂停双向联动") throw new Exception("Sync activation");
            Field(w,"reading",false);
            Field(w,"last","双向联动和开机自启已开启。");
            Render(w,4);
            s.TunUp=false; s.TunSetting=false; s.Radios[0].Forwarding=true;
            Render(w,5);
            Field(w,"reading",true);
            Call(w,"ToggleAuto");
            if(toggle.Text!="恢复双向联动" || !login.Checked) throw new Exception("Independent toggles");
            Call(w,"ToggleAuto");
            var turnOff=(ToolStripMenuItem)typeof(Dashboard).GetField("menuOnce",flags).GetValue(w);
            turnOff.PerformClick();
            if((bool)typeof(Dashboard).GetField("active",flags).GetValue(w)) throw new Exception("Manual override");
            Field(w,"requested",null); Field(w,"scanAgain",false); Call(w,"RefreshUi");
            trayLink.PerformClick();
            if(link.Checked || !login.Checked || (bool)typeof(Dashboard).GetField("active",flags).GetValue(w)) throw new Exception("Disable sync");
            login.Checked=false; s.TunUp=true; s.TunSetting=true; s.Radios[0].Forwarding=false;
            Console.WriteLine("UI sync, pause, resume, manual override and independent login passed.");
            Field(w,"started",true); Field(w,"active",true);
            Field(w,"reading",true);
            var menuOn=(ToolStripMenuItem)typeof(Dashboard).GetField("menuOn",flags).GetValue(w);
            var menuOff=(ToolStripMenuItem)typeof(Dashboard).GetField("menuOnce",flags).GetValue(w);
            menuOn.PerformClick();
            if((bool)typeof(Dashboard).GetField("active",flags).GetValue(w) ||
                (Operation)typeof(Dashboard).GetField("pendingAction",flags).GetValue(w)!=Operation.ManualOn ||
                menuOff.Enabled || menuOn.Enabled) throw new Exception("Enable did not pause automation or lock competing actions");
            Call(w,"ToggleAuto");
            if((bool)typeof(Dashboard).GetField("active",flags).GetValue(w)) throw new Exception("Resume was allowed while pending");
            Field(w,"requested",null); Field(w,"scanAgain",false);
            Field(w,"active",true); Call(w,"RefreshUi"); menuOff.PerformClick();
            if(!(bool)typeof(Dashboard).GetField("active",flags).GetValue(w) ||
                (Operation)typeof(Dashboard).GetField("pendingAction",flags).GetValue(w)!=Operation.ManualOff)
                throw new Exception("Manual disable altered automatic mode");
            Field(w,"requested",null); Field(w,"scanAgain",false); Field(w,"reading",false);
            Console.WriteLine("Menu enable, pause, lock and disable passed.");
            s.Radios.Add(new Radio {Id=Guid.NewGuid(),Name="Wi-Fi USB 2",Index=27,Profile="Office-Wi-Fi",Operational=1,Media=1,Admin=1,Physical=true,IPv4Connected=true,Forwarding=true});
            Render(w,1);
            if(menuOn.Enabled || menuOff.Enabled) throw new Exception("Ambiguous target allowed");
            Field(w,"reading",true); // Suppress live scans while clicking through the synthetic menu.
            Field(w,"active",false);
            Call(w,"BuildMenu");
            var picker=(ContextMenuStrip)typeof(Dashboard).GetField("picker",flags).GetValue(w);
            if(picker.Items.Count!=4) throw new Exception("Expected auto and two physical choices");
            picker.Items[3].PerformClick();
            var selected=(Radio)typeof(Dashboard).GetProperty("Target",flags).GetValue(w,null);
            if(selected==null || selected.Index!=27) throw new Exception("Manual selection");
            Field(w,"reading",false);
            Render(w,2);
            if(!menuOn.Enabled || !menuOn.Text.Contains("#27")) throw new Exception("Pinned target missing");
            Field(w,"reading",true);
            Call(w,"BuildMenu");
            picker.Items[0].PerformClick();
            if(typeof(Dashboard).GetProperty("Target",flags).GetValue(w,null)!=null) throw new Exception("Multiple cards require a choice");
            s.Radios.Clear();
            Field(w,"reading",false);
            Render(w,3);
            if(menuOn.Enabled || menuOff.Enabled) throw new Exception("Missing target allowed");
            Console.WriteLine("Rendered single, ambiguous, pinned and empty states.");
        }
    }
}
