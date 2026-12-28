using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("Wi-Fi TUN 助手")]
[assembly: AssemblyProduct("Wi-Fi TUN 助手")]
[assembly: AssemblyDescription("手动开启或关闭物理 Wi-Fi 的 IPv4 转发，按 Clash TUN 状态双向联动")]
[assembly: AssemblyVersion("3.0.0.0")]

namespace CampusTun {
    internal static class App {
        [STAThread]
        static void Main(string[] args) {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool first;
            using (var reopen = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\WiFiTunHelper-v2", out first)) {
                if (!first) {
                    reopen.Set();
                    EventWaitHandle marker;
                    if (EventWaitHandle.TryOpenExisting(@"Local\WiFiTunHelper-v30-running",out marker)) marker.Dispose();
                    else MessageBox.Show("旧版助手仍在运行。请右键托盘图标，选择“退出助手”，再打开 3.0 版。",
                        "Wi-Fi TUN 助手 3.0",MessageBoxButtons.OK,MessageBoxIcon.Information);
                    return;
                }
                using (var running = new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\WiFiTunHelper-v30-running"))
                using (var win = new Dashboard()) {
                    var handle = win.Handle;
                    var wait = ThreadPool.RegisterWaitForSingleObject(reopen, delegate {
                        try { win.BeginInvoke(new Action(win.RestorePanel)); }
                        catch (InvalidOperationException) { }
                    }, null, Timeout.Infinite, false);
                    try {
                        if(args.Length==1 && args[0]=="--tray") {
                            using(var pump=new ApplicationContext()) {
                                win.FormClosed+=delegate { pump.ExitThread(); };
                                win.BeginInvoke(new Action(()=>win.StartMonitoring(true)));
                                Application.Run(pump);
                            }
                        } else Application.Run(win);
                    }
                    finally { wait.Unregister(null); }
                }
            }
        }
    }

    internal sealed class Dashboard : Form {
        static readonly Color Ink = Color.FromArgb(22,43,58), Muted = Color.FromArgb(81,103,118),
            Teal = Color.FromArgb(0,113,101), Light = Color.FromArgb(224,246,240),
            Line = Color.FromArgb(220,230,234), Gray = Color.FromArgb(230,236,240),
            Orange = Color.FromArgb(164,77,15), Danger = Color.FromArgb(169,51,47);
        const string Title = "Wi-Fi TUN 助手 3.0";
        readonly float scale;
        readonly Button toggle, once, turnOn, hide;
        readonly CheckBox early, repeat, linked, login;
        readonly ToolStripMenuItem menuLink;
        readonly TunLink sync=new TunLink();
        readonly System.Diagnostics.Stopwatch elapsed=System.Diagnostics.Stopwatch.StartNew();
        bool live, loading, limitDirection;
        string startupError="";
        readonly TunSession session = new TunSession();
        readonly Font body, small, strong, heading;
        readonly Icon wifi, idle;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        readonly ToolStripMenuItem menuToggle, menuOnce, menuOn;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly ToolTip tips = new ToolTip();
        readonly Queue<DateTime> recent = new Queue<DateTime>();
        Snapshot state;
        Radio Target { get { return state==null ? null : state.Target(pinned); } }
        readonly Button choices;
        readonly ContextMenuStrip picker=new ContextMenuStrip();
        readonly Button refresh, previous, next;
        Guid? pinned;
        string pinnedName="";
        int page;
        readonly int pageSize, offset;
        Radio requested;
        bool pendingManual { get { return requested!=null; } }
        Operation pendingAction, runningAction;
        string hovered="";
        bool active, started, reading, running, closing, closingForWrite, readFailed, lastFailed;
        string last = "尚未执行命令", readTime = "";
        CancellationTokenSource cancel;

        int Px(int value) { return (int)Math.Round(value*scale); }
        Rectangle Box(int x,int y,int w,int h) { return new Rectangle(Px(x),Px(y),Px(w),Px(h)); }
        Font Face(int size, bool bold) {
            return new Font("Microsoft YaHei UI", size * scale, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        }
        Icon Symbol(string resource, int size) {
            using(var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
                return new Icon(stream, size, size);
        }
        Button MakeButton(string text, int x, int y, int w, int h, bool primary) {
            var b = new Button();
            b.Text = text; b.Font = strong;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = primary ? 0 : 1;
            b.FlatAppearance.BorderColor = Color.FromArgb(191,208,213);
            b.BackColor = primary ? Teal : Color.White;
            b.ForeColor = primary ? Color.White : Ink;
            b.Cursor = Cursors.Hand;
            b.Bounds = Box(x,y,w,h);
            Controls.Add(b);
            return b;
        }
        internal Dashboard() {
            AutoScaleMode = AutoScaleMode.None;
            using(var g = CreateGraphics()) scale = g.DpiX / 96f;
            DoubleBuffered = true;
            MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            StartPosition = FormStartPosition.CenterScreen;
            Text = Title;
            BackColor = Color.FromArgb(244,248,249);
            int height=(int)(Screen.FromControl(this).WorkingArea.Height/scale);
            pageSize = height<620 ? 2 : (height<675 ? 3 : 4);
            offset=(pageSize-4)*36;
            ClientSize=new Size(Px(700),Px(616+offset));
            body=Face(15,false); small=Face(13,false); strong=Face(15,true); heading=Face(22,true);
            Font=body;
            wifi=Symbol("wifi.ico",Px(48)); idle=Symbol("idle.ico",Px(32)); Icon=wifi;
            choices=MakeButton("自动跟随当前 Wi-Fi",104,85,235,36,false);
            choices.Font=body;
            choices.TextAlign=ContentAlignment.MiddleLeft;
            choices.Padding=new Padding(Px(9),0,Px(24),0);
            choices.AutoEllipsis=true;
            choices.AccessibleName="使用的 Wi-Fi 接口";
            choices.Paint+=delegate(object sender,PaintEventArgs args) {
                using(var pen=new Pen(Muted,Math.Max(1f,1.6f*scale)))
                    args.Graphics.DrawLines(pen,new[]{new Point(Px(209),Px(15)),new Point(Px(214),Px(20)),new Point(Px(219),Px(15))});
            };
            picker.Font=body;
            choices.Click+=delegate { BuildMenu(); picker.Show(choices,new Point(0,choices.Height)); };
            tips.SetToolTip(choices,"自动跟随唯一已连接的物理 Wi-Fi。选定网卡后会锁定这张网卡，断开期间不会改动其他网卡。");
            refresh=MakeButton("刷新列表",568,85,108,36,false);
            refresh.Click+=delegate { Scan(); };
            previous=MakeButton("上一页",282,324+offset,72,28,false);
            next=MakeButton("下一页",362,324+offset,72,28,false);
            previous.Font=next.Font=small;
            previous.Click+=delegate { if(page>0) page--; RefreshUi(); };
            next.Click+=delegate { if(page+1<Pages) page++; RefreshUi(); };
            toggle=MakeButton("启用自动关闭",24,511+offset,228,46,true);
            toggle.Click+=delegate { ToggleAuto(); };
            once=MakeButton("关闭 IPv4 转发",264,511+offset,200,46,false);
            once.Click+=delegate { Manual(Operation.ManualOff); };
            turnOn=MakeButton("开启 IPv4 转发",476,511+offset,200,46,false);
            turnOn.ForeColor=Orange;
            turnOn.Click+=delegate { Manual(Operation.ManualOn); };
            tips.SetToolTip(turnOn,"只开启目标网卡的 IPv4 转发，并暂停自动操作。");
            linked=new CheckBox { Text="TUN 双向联动",Font=strong,ForeColor=Teal,Bounds=Box(26,355+offset,158,32),Cursor=Cursors.Hand };
            login=new CheckBox { Text="开机自启（登录后收至托盘）",Font=body,ForeColor=Ink,Bounds=Box(438,355+offset,246,32),Cursor=Cursors.Hand };
            Controls.Add(linked); Controls.Add(login);
            linked.CheckedChanged+=delegate { ChangeLink(); };
            login.CheckedChanged+=delegate { ChangeLogin(); };
            tips.SetToolTip(linked,"勾选立即启用。TUN 开启时关闭 Wi-Fi 转发，TUN 关闭时开启转发。取消勾选会停止自动操作。");
            tips.SetToolTip(login,"创建当前用户登录时启动的计划任务。取消勾选即可移除任务。");
            early = new CheckBox { Text="单向模式下，Clash Verge 运行时提前关闭转发", Font=body, Checked=true,
                ForeColor=Ink, AutoSize=false, Bounds=Box(26,388+offset,596,30), Cursor=Cursors.Hand };
            Controls.Add(early);
            early.CheckedChanged+=delegate { if(!loading) { Save(); RefreshUi(); if(active) Scan(); } };
            repeat = new CheckBox { Text="连上 TUN 或切换 Wi-Fi 时，即使转发已关闭也再执行一次关闭", Font=body,
                Checked=false, ForeColor=Ink, AutoSize=false, Bounds=Box(26,419+offset,648,30), Cursor=Cursors.Hand };
            Controls.Add(repeat);
            repeat.CheckedChanged+=delegate { Save(); };
            tips.SetToolTip(repeat,"在 TUN 已连接时，启用、恢复或检测到新的无线网卡或网络名称会执行一次。");
            hide=MakeButton("收至托盘",566,569+offset,110,32,false);
            hide.FlatAppearance.BorderSize=0;
            hide.BackColor=BackColor;
            hide.ForeColor=Teal;
            hide.Click+=delegate { Hide(); };
            tips.SetToolTip(once,"先检测当前网卡，再关闭它的 IPv4 转发。无需先启动 TUN。");
            tips.SetToolTip(early,"取消勾选后，自动处理仅在 Mihomo 虚拟网卡已连接时生效。");
            tips.SetToolTip(hide,"最小化到托盘，右键图标可暂停或恢复。关闭窗口则完全退出。");

            menu.Font = body;
            menu.Items.Add("打开面板",null,delegate { RestorePanel(); });
            menuToggle = new ToolStripMenuItem("启用自动关闭",null,delegate { ToggleAuto(); });
            menuOnce = new ToolStripMenuItem("关闭 IPv4 转发",null,delegate { Manual(Operation.ManualOff); });
            menuOn = new ToolStripMenuItem("开启 IPv4 转发",null,delegate { Manual(Operation.ManualOn); });
            menuLink=new ToolStripMenuItem("TUN 双向联动",null,delegate { linked.Checked=!linked.Checked; });
            menu.Items.Add(menuLink);
            menu.Items.Add(menuToggle); menu.Items.Add(menuOnce); menu.Items.Add(menuOn);
            menu.Opening+=delegate { if(!active && !Visible) Scan(); };
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出助手",null,delegate { Close(); });
            tray.ContextMenuStrip = menu;
            tray.MouseClick += delegate(object sender, MouseEventArgs e) { if(e.Button==MouseButtons.Left) RestorePanel(); };
            timer.Interval = 5000;
            timer.Tick += delegate { if (active || Visible) Scan(); };
            Shown+=delegate { StartMonitoring(false); };
            Resize += delegate { if (WindowState==FormWindowState.Minimized) Hide(); };
            UpdateChoices(); RefreshUi();
        }

        internal void StartMonitoring(bool fromLogin) {
            if(live || closing) return;
            LoadOptions(); tray.Visible=true; timer.Start(); Scan();
            if(fromLogin && lastFailed) tray.ShowBalloonTip(5000,Title,last,ToolTipIcon.Warning);
        }
        internal void RestorePanel() {
            if(closing || IsDisposed) return;
            ShowInTaskbar=true; Show(); WindowState=FormWindowState.Normal; Activate(); Scan();
        }
        string Mode { get { return active ? (linked.Checked ? "联动中" : "自动关闭中") : (started ? "已暂停" : "未启用"); } }
        void RefreshUi() {
            if(closing) return;
            string modeName=linked.Checked ? "双向联动" : "单向关闭";
            toggle.Text = menuToggle.Text = (active ? "暂停" : started ? "恢复" : "启用")+modeName;
            linked.Enabled=menuLink.Enabled=!pendingManual && (!running || (autoWrite && linked.Checked));
            menuLink.Checked=linked.Checked;
            int period=active && linked.Checked ? 2000 : 5000;
            if(timer.Interval!=period) timer.Interval=period;
            toggle.Enabled = menuToggle.Enabled = !pendingManual && (!running || active);
            toggle.BackColor = active ? Ink : Teal;
            var target=Target;
            once.Enabled = menuOnce.Enabled = turnOn.Enabled = menuOn.Enabled = !running && !pendingManual && target!=null;
            string suffix=target==null ? "" : "  ·  #"+target.Index;
            menuOnce.Text=once.Text+suffix;
            menuOn.Text=turnOn.Text+suffix;
            early.Enabled = !running && !linked.Checked;
            repeat.Enabled=!running;
            tray.Icon = active ? wifi : idle;
            tray.Text = Title + "  ·  " + Mode;
            refresh.Enabled=!running && !reading;
            choices.Enabled=!running && !pendingManual;
            previous.Visible=next.Visible=Pages>1;
            previous.Enabled=page>0;
            next.Enabled=page+1<Pages;
            Invalidate();
        }
        int Pages { get { return state==null ? 1 : Math.Max(1,(state.Radios.Count+pageSize-1)/pageSize); } }
        void UpdatePage() {
            page=Math.Min(page,Pages-1);
            var t=Target;
            if(t!=null) page=state.Radios.IndexOf(t)/pageSize;
        }
        void UpdateChoices() {
            string label="自动跟随当前 Wi-Fi";
            if(pinned.HasValue) {
                var card=state==null ? null : state.Radios.Find(r=>r.Physical && r.Id==pinned.Value);
                if(card!=null) pinnedName=card.Label;
                label=pinnedName+(card==null ? "（不可用）" : "");
            }
            choices.Text=label.Replace("&","&&");
        }
        void AddOption(Guid? id,string title,string caption) {
            var option=new ToolStripMenuItem(caption.Replace("&","&&")) { Checked=id==pinned };
            option.Click+=delegate {
                if(closing || running || pendingManual) return;
                pinned=id; pinnedName=title;
                session.Reset(); sync.Reset(); Save(); page=0; UpdateChoices(); UpdatePage(); RefreshUi(); Scan();
            };
            picker.Items.Add(option);
        }
        void BuildMenu() {
            while(picker.Items.Count>0) picker.Items[0].Dispose();
            AddOption(null,"","自动跟随当前 Wi-Fi");
            if(state==null) return;
            foreach(var card in state.Radios) {
                if(!card.Physical || card.Id==Guid.Empty) continue;
                if(picker.Items.Count==1) picker.Items.Add(new ToolStripSeparator());
                AddOption(card.Id,card.Label,card.Label+"     "+card.Status+(card.Profile.Length>0 ? "   ·   "+card.Profile : ""));
            }
        }
        void Print(Graphics g,string value,Font f,Color color,Rectangle r,bool right) {
            TextRenderer.DrawText(g, value, f, r, color, TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix |
                TextFormatFlags.NoPadding | (right ? TextFormatFlags.Right : TextFormatFlags.Left));
        }
        void Card(Graphics g,Rectangle rect,int radius,Color bg,Color outline) {
            int d=Px(radius*2);
            using(var p = new GraphicsPath())
            using(var brush = new SolidBrush(bg))
            using(var border = new Pen(outline)) {
                p.AddArc(rect.Left,rect.Top,d,d,180,90);
                p.AddArc(rect.Right-d,rect.Top,d,d,270,90);
                p.AddArc(rect.Right-d,rect.Bottom-d,d,d,0,90);
                p.AddArc(rect.Left,rect.Bottom-d,d,d,90,90); p.CloseFigure();
                g.FillPath(brush,p); g.DrawPath(border,p);
            }
        }

        string NoTarget() {
            if(state==null) return readFailed ? "暂时无法读取网卡状态，请刷新列表。" : "正在检测无线网卡…";
            if(!pinned.HasValue && state.Multiple) return "检测到多张已连接的无线网卡，请从上方选择操作目标。";
            if(pinned.HasValue) return "所选网卡未连接或 IPv4 不可用。可切回自动跟随。";
            if(state.Radios.Exists(r=>r.Physical && r.Up)) return "无线网卡的 IPv4 状态暂时不可用，本次不执行。";
            return "请先连接 Wi-Fi。热点及其他虚拟接口仅供查看。";
        }
        string Hint() {
            if(running) return cancel!=null && cancel.IsCancellationRequested ? "正在停止本次处理…" :
                (ForwardingCommand.Enables(runningAction) ? "正在核对网卡编号并开启 IPv4 转发…" : "正在核对网卡编号并关闭 IPv4 转发…");
            if(pendingManual) return "正在重新检测当前连接的 Wi-Fi…";
            var t=Target;
            if(t==null) return NoTarget();
            if(!active && started) return "自动操作已暂停。可以手动调整转发，也可以点击下方按钮恢复。";
            if(!active) return "勾选上方「TUN 双向联动」即可启用。手动按钮只执行一次。";
            if(linked.Checked) {
                if(!state.TunSetting.HasValue) return "未读到 Clash Verge 的 TUN 开关，暂不修改转发。";
                if(state.TunSetting.Value!=state.TunUp) return "正在等待 Clash 开关和 Mihomo 网卡状态一致…";
                if(!state.TunUp && !state.VergeOpen) return "等待 Clash Verge 启动，当前不修改转发。";
                if(sync.Waiting) return "正在确认 TUN 已关闭，防止内核重启时误操作…";
                if(t.Forwarding==!state.TunUp) return state.TunUp ? "已同步   ·   TUN 已开启，Wi-Fi 的 IPv4 转发已关闭。" : "已同步   ·   TUN 已关闭，Wi-Fi 的 IPv4 转发已开启。";
                return "等待同步当前 Wi-Fi 的 IPv4 转发。";
            }
            if(!state.CanAuto(early.Checked)) return early.Checked ? "等待 Clash Verge 启动或 Mihomo 连接。" : "等待 Mihomo 虚拟网卡连接。";
            if(t.Forwarding==true) return "检测到转发已开启，正在等待下一次处理。";
            return "目标接口的转发已关闭。若再次开启，助手会自动关闭它。";
        }
        static readonly int[] cols={42,108,252,326,477,580,668};
        static readonly string[] titles={"编号","接口名称","类型","网络名称","连接状态","IPv4 转发"};
        void DrawTable(Graphics g) {
            Card(g,Box(24,136,652,183+offset),10,Color.White,Line);
            for(int i=0;i<titles.Length;i++) Print(g,titles[i],small,Muted,Box(cols[i],137,cols[i+1]-cols[i]-6,34),false);
            var target=Target;
            int n=state==null ? 0 : state.Radios.Count;
            if(n==0) Print(g,state==null ? NoTarget() : "没有检测到 Wi-Fi 接口",body,Muted,Box(42,172,612,36*pageSize),false);
            for(int i=0;i<pageSize && i+page*pageSize<n;i++) {
                int y=172+i*36;
                Radio r=state.Radios[i+page*pageSize];
                bool chosen=r==target;
                if(chosen) {
                    using(var fill=new SolidBrush(Light)) g.FillRectangle(fill,Box(26,y,648,35));
                    using(var strip=new SolidBrush(Teal)) g.FillRectangle(strip,Box(26,y,4,35));
                }
                using(var pen=new Pen(Gray)) g.DrawLine(pen,Px(31),Px(y-1),Px(669),Px(y-1));
                Color text=r.Physical ? Ink : Muted;
                string[] values={r.Index>0 ? "#"+r.Index : "—",r.Name,r.Physical ? "物理":"虚拟",r.Network,r.Status,r.ForwardingText};
                for(int col=0;col<values.Length;col++) {
                    Color c=chosen ? Teal : text;
                    if(col==4 && r.Up) c=Teal;
                    if(col==5 && r.Physical && r.Forwarding==true) c=Orange;
                    Print(g,values[col],col==0 || (chosen && col==1) ? strong:body,c,Box(cols[col],y,cols[col+1]-cols[col]-7,34),false);
                }
            }
            string foot=Pages>1 ? "共 "+n+" 个接口   ·   第 "+(page+1)+" / "+Pages+" 页" : "共 "+n+" 个接口   ·   虚拟接口仅供查看";
            Print(g,foot,small,Muted,Box(26,323+offset,251,29),false);
            Print(g,reading ? "正在刷新…" : readTime,small,Muted,Box(446,323+offset,228,29),true);
        }
        protected override void OnMouseMove(MouseEventArgs e) {
            base.OnMouseMove(e);
            if(state==null) return;
            string tip="";
            for(int i=0;i<pageSize && i+page*pageSize<state.Radios.Count;i++) if(Box(26,172+i*36,648,36).Contains(e.Location)) {
                var r=state.Radios[i+page*pageSize];
                tip=r.Label+"    "+r.Network+Environment.NewLine+r.Description+(r.Hidden ? "（隐藏接口）":"");
                if(!r.Physical) tip+=Environment.NewLine+"虚拟接口，助手不会修改它。";
            }
            if(hovered!=tip) { hovered=tip; tips.SetToolTip(this,tip); }
        }
        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            Graphics g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias;
            g.DrawIcon(wifi,Box(22,19,45,45));
            Print(g,Title,heading,Ink,Box(79,12,365,34),false);
            string tun=state==null ? "正在检测 TUN" : (state.TunUp ? "Mihomo TUN 已连接" : "Mihomo TUN 未连接");
            Print(g,tun+"   ·   每 "+(timer.Interval/1000)+" 秒检查",small,Muted,Box(80,45,406,23),false);
            Card(g,Box(568,24,108,32),15,active?Light:Gray,active?Light:Gray);
            TextRenderer.DrawText(g,Mode,strong,Box(568,24,108,32),active?Teal:Muted,
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
            Print(g,"操作目标",strong,Ink,Box(26,84,77,37),false);
            var t=Target;
            string current=t!=null ? (pinned.HasValue ? "指定   " : "自动   ")+t.Label :
                (state!=null && state.Multiple && !pinned.HasValue ? "请选择网卡" : "暂无可用目标");
            Print(g,current,strong,t!=null ? Teal:Muted,Box(358,84,201,37),false);
            DrawTable(g);
            Print(g,"TUN 开则关转发，TUN 关则开转发",small,Muted,Box(181,355+offset,250,32),false);
            Print(g,Hint(),body,Ink,Box(26,454+offset,648,25),false);
            Print(g,last,small,lastFailed ? Danger:Muted,Box(26,481+offset,650,23),false);
            Print(g,"右键托盘图标可暂停或恢复，关闭窗口即退出。",small,Muted,Box(25,569+offset,524,32),false);
        }
        void LoadOptions() {
            loading=true;
            try {
                var o=Options.Load();
                linked.Checked=o.Linked; early.Checked=o.Early; repeat.Checked=o.Repeat;
                active=o.Active; started=o.Started || active; pinned=o.Pinned;
                if(pinned.HasValue) pinnedName="指定网卡";
            } catch { active=false; last="读取偏好失败，未启动自动操作。"; lastFailed=true; }
            try { login.Checked=LoginTask.IsEnabled(); }
            catch(Exception e) {
                startupError=e.Message; login.Enabled=false;
                last="无法查询开机自启，请检查 Windows 任务计划程序。"; lastFailed=true;
                tips.SetToolTip(login,startupError);
            }
            loading=false; live=true; UpdateChoices(); RefreshUi();
        }
        void Save() {
            if(!live || loading) return;
            try {
                new Options { Linked=linked.Checked,Early=early.Checked,Repeat=repeat.Checked,
                    Active=active,Started=started,Pinned=pinned }.Save();
            } catch { last="偏好未保存，本次选择仅在当前进程生效。"; lastFailed=true; Invalidate(); }
        }
        void ChangeLogin() {
            if(!live || loading) return;
            bool enable=login.Checked;
            try {
                LoginTask.Set(enable);
                if(LoginTask.IsEnabled()!=enable) throw new InvalidOperationException("任务状态与预期不一致。");
                last=enable ? "开机自启已启用，下次登录 Windows 后自动收至托盘。" : "开机自启已关闭，登录任务已移除。";
                lastFailed=false; Save();
            } catch(Exception ex) {
                loading=true;
                try { login.Checked=LoginTask.IsEnabled(); } catch { login.Checked=!enable; }
                loading=false;
                last="自启设置失败，请检查管理员权限和 Windows 任务计划程序。"; lastFailed=true;
                MessageBox.Show(this,last+Environment.NewLine+ex.Message,Title,MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
            RefreshUi();
        }
        void ChangeLink() {
            if(loading) return;
            active=linked.Checked; started=active;
            if(!active && cancel!=null && autoWrite) cancel.Cancel();
            session.Reset(); sync.Reset(); recent.Clear();
            last=active ? "已启用双向联动，正在核对 TUN 状态。" : "双向联动已关闭，保留当前转发设置。";
            lastFailed=false;
            Save(); RefreshUi();
            if(active) Scan();
        }
        void ToggleAuto() {
            if(closing || pendingManual || (running && !active)) return;
            started = true; active = !active;
            session.Reset(); sync.Reset(); Save();
            if(!active && cancel!=null && autoWrite) cancel.Cancel();
            RefreshUi();
            if(active) Scan();
        }


        bool autoWrite, scanAgain;
        void Manual(Operation action) {
            if(closing || running || pendingManual) return;
            requested=Target;
            if(requested==null) { ReportNoTarget(); RefreshUi(); return; }
            pendingAction=action;
            if(active && (linked.Checked || action==Operation.ManualOn)) {
                active=false; started=true; session.Reset(); sync.Reset(); Save();
            }
            RefreshUi();
            if(reading) scanAgain=true; else Scan();
        }
        void ReportNoTarget() {
            last=DateTime.Now.ToString("HH:mm:ss")+"   未执行。"+NoTarget();
            lastFailed=true;
            if(!Visible) tray.ShowBalloonTip(4500,Title,NoTarget(),ToolTipIcon.Info);
        }
        async void Scan() {
            if(closing || running || reading) return;
            var old=Target;
            reading=true; refresh.Enabled=false;
            try {
                state=await Task.Run(()=>Snapshot.Read());
                readFailed=false;
                readTime="最近刷新   "+DateTime.Now.ToString("HH:mm:ss");
            } catch {
                state=null; sync.Reset(); readFailed=true; readTime="读取失败";
            } finally { reading=false; }
            if(closing || running) return;
            if(scanAgain) { scanAgain=false; Scan(); return; }
            var expected=requested;
            bool manual=expected!=null;
            requested=null;
            UpdateChoices();
            page=Math.Min(page,Pages-1);
            var t=Target;
            if(t!=null && (manual || old==null || old.Id!=t.Id || old.Index!=t.Index)) UpdatePage();
            if(manual && !ForwardingCommand.SameTarget(expected,t)) {
                if(t==null) ReportNoTarget();
                else {
                    last="网卡或网络已变化，本次未执行。请核对目标后重试。";
                    lastFailed=true;
                    if(!Visible) tray.ShowBalloonTip(4500,Title,last,ToolTipIcon.Info);
                }
                RefreshUi(); return;
            }
            RefreshUi();
            if(state==null) return;
            bool newTun=session.OnRead(state,t,active,repeat.Checked);
            if(t==null) { sync.Reset(); return; }
            if(manual) { RunFix(t,pendingAction); return; }
            Operation action;
            if(linked.Checked) {
                var scheduled=sync.Plan(state,t,active,newTun,elapsed.ElapsedMilliseconds);
                if(!scheduled.HasValue) return;
                action=scheduled.Value;
            } else {
                if(!newTun && !state.ShouldApply(t,active,early.Checked)) return;
                action=newTun ? Operation.ReconnectOff : Operation.AutoOff;
            }
            bool direction=ForwardingCommand.Enables(action);
            if(limitDirection!=direction) { limitDirection=direction; recent.Clear(); }
            var now=DateTime.UtcNow;
            while(recent.Count>0 && (now-recent.Peek()).TotalSeconds>=60) recent.Dequeue();
            if(recent.Count>=3) {
                if(newTun) session.Reset();
                last="一分钟内已尝试 3 次，稍后重试。请检查移动热点或网络共享。";
                lastFailed=true; Invalidate(); return;
            }
            recent.Enqueue(now);
            RunFix(t,action);
        }

        async void RunFix(Radio target,Operation action) {
            bool manual=action==Operation.ManualOn || action==Operation.ManualOff;
            bool enable=ForwardingCommand.Enables(action);
            if(closing || running || (!manual && !active)) return;
            running=true; autoWrite=!manual; runningAction=action;
            cancel=new CancellationTokenSource();
            var token=cancel.Token;
            bool allowEarly=early.Checked, fixedCard=pinned.HasValue;
            RefreshUi();
            int result=14;
            try {
                result=await Task.Run<int>(delegate {
                    string detail;
                    return ForwardingCommand.Run(target,fixedCard,action,allowEarly,false,token,out detail);
                });
            } catch { result=14; }
            finally { running=false; cancel.Dispose(); cancel=null; }
            if(closingForWrite) { Close(); return; }
            if(closing) return;
            string msg;
            lastFailed=false;
            switch(result) {
                case 0: msg=(manual ? "手动" : linked.Checked ? "联动" : "自动")+"处理完成，已确认 IPv4 转发"+(enable ? "开启。" : "关闭。"); break;
                case 10: msg="网卡编号或连接状态已变化，本次已跳过。"; break;
                case 11: msg="已跳过，TUN 或 Clash Verge 状态已变化。"; break;
                case 12: msg="转发已关闭，无需操作。"; break;
                case 13: msg="未能确认转发已"+(enable ? "开启" : "关闭")+"，请刷新列表核对。"; lastFailed=true; break;
                case 15: msg="命令超时，请检查网卡状态后重试。"; lastFailed=true; break;
                case 16: msg="已停止处理，请以网卡当前状态为准。"; break;
                case 17: msg="检测到多张已连接的无线网卡，请指定目标。"; break;
                default: msg="执行失败，请检查 PowerShell 和管理员权限。"; lastFailed=true; break;
            }
            last=DateTime.Now.ToString("HH:mm:ss")+"   #"+target.Index+"   "+msg;
            if(lastFailed && !manual) { active=false; started=true; sync.Reset(); Save(); }
            if((!Visible || WindowState==FormWindowState.Minimized) && (lastFailed || manual))
                tray.ShowBalloonTip(4500,Title+" · "+Mode,last,lastFailed ? ToolTipIcon.Warning:ToolTipIcon.Info);
            RefreshUi();
            Scan();
        }

        protected override void OnFormClosing(FormClosingEventArgs e) {
            closing=true; timer.Stop();
            if(running && cancel!=null) {
                cancel.Cancel();
                if(e.CloseReason==CloseReason.UserClosing) {
                    closingForWrite=true; e.Cancel=true;
                }
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing) {
            if(disposing) {
                closing=true; timer.Dispose(); tray.Visible=false; tray.Dispose();
                menu.Dispose(); picker.Dispose(); tips.Dispose();
            }
            base.Dispose(disposing);
            if(disposing) {
                wifi.Dispose(); idle.Dispose(); small.Dispose(); strong.Dispose(); body.Dispose(); heading.Dispose();
            }
        }
    }
}
