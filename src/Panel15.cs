using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Diagnostics;

sealed partial class RemoveKeys {
    TrayPanel pop;
    Icon pausedIcon;
    [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr h);
    Icon MakePaused(){
        using(var image=new Bitmap(32,32)){
            using(var g=Graphics.FromImage(image)){
                Setup(g);g.DrawImage(Asset("icon"),0,0,32,32);
                g.FillEllipse(Brushes.Black,11,11,22,22);
                using(var brush=new SolidBrush(gold))g.FillEllipse(brush,13,13,19,19);
                g.FillRectangle(Brushes.Black,18,17,3,11);g.FillRectangle(Brushes.Black,24,17,3,11);
            }
            var h=image.GetHicon();try{return (Icon)Icon.FromHandle(h).Clone();}finally{DestroyIcon(h);}
        }
    }
    bool animate=true, launchHidden=false, autoStart;
    const string RunPath=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName="314AIBAT АКУ1";
    static string LoginCommand {get{return "\""+Application.ExecutablePath+"\" --startup";}}
    static bool IsMine(string value){
        return value!=null && value.StartsWith("\"") && value.EndsWith("\" --startup",StringComparison.OrdinalIgnoreCase)
            && value.IndexOf('"',1)==value.Length-11;
    }
    void ReadStartup(){
        try{
            using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunPath)){
                string cmd=key==null?null:key.GetValue(RunName) as string;
                autoStart=String.Equals(cmd,LoginCommand,StringComparison.OrdinalIgnoreCase);
            }
        }catch{autoStart=false;}
    }
    void ChangeStartup(bool enable){
        try{
            using(var key=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunPath)){
                object old=key.GetValue(RunName);
                if(old!=null&&!IsMine(old as string))throw new InvalidOperationException(L("Имя занято другой программой.","Name already in use."));
                if(enable){
                    if(LoginCommand.Length>260)throw new InvalidOperationException(L("Перенесите АКУ1 в папку с более коротким путём.","Move AKU1 to a shorter path."));
                    key.SetValue(RunName,LoginCommand,Microsoft.Win32.RegistryValueKind.String);
                }else if(String.Equals(old as string,LoginCommand,StringComparison.OrdinalIgnoreCase))key.DeleteValue(RunName,false);
            }
            ReadStartup();
            if(autoStart!=enable)throw new InvalidOperationException(L("Проверьте параметры автозагрузки Windows.","Check Windows startup settings."));
        }catch(Exception e){ReadStartup();Warn(L("Не удалось изменить автозапуск. ","Cannot change startup settings. ")+e.Message);}
    }
    DateTime resumeAt=DateTime.MinValue;
    static readonly string Options=Path.Combine(Path.GetDirectoryName(Settings),"panel.ini");
    readonly System.Windows.Forms.Timer single=new System.Windows.Forms.Timer();
    void ReadPrefs(){
        try{var s=File.ReadAllLines(Options);animate=Array.IndexOf(s,"motion=off")<0;launchHidden=Array.IndexOf(s,"start=tray")>=0;}catch{}
    }
    void SavePrefs(){
        try{Directory.CreateDirectory(Path.GetDirectoryName(Options));File.WriteAllLines(Options,new[]{animate?"motion=on":"motion=off",launchHidden?"start=tray":"start=window"});}
        catch{Warn(L("Не удалось сохранить настройки панели.","Cannot save tray settings."));}
    }
    void SetPause(bool value,int minutes){
        paused=value;tray.Icon=paused?pausedIcon:Icon;resumeAt=value&&minutes>0?DateTime.Now.AddMinutes(minutes):DateTime.MinValue;
        Invalidate();Sync();if(pop!=null)pop.RefreshState();
    }
    string Status(){
        if(paused)return resumeAt==DateTime.MinValue?L("На паузе","Paused"):L("Пауза до ","Paused until ")+resumeAt.ToString("HH:mm");
        return Array.TrueForAll(keys,k=>k==0)?L("Нет назначений","No shortcuts"):L("Клавиши включены","Shortcuts enabled");
    }
    void ShowMain(int row){
        if(pop!=null)pop.Hide();
        edit=row;contact=false;hover=focusId=-1;Invalidate();Reveal();
    }
    void InitTray(){
        pausedIcon=MakePaused();pop=new TrayPanel(this);
        tray.Icon=Icon;tray.Visible=!preview;
        single.Interval=SystemInformation.DoubleClickTime+15;
        single.Tick+=delegate{single.Stop();if(!closing)pop.Open();};
        tray.MouseClick+=delegate(object sender,MouseEventArgs e){
            single.Stop();
            if(e.Button==MouseButtons.Middle){Pause();return;}
            if(e.Button==MouseButtons.Right){pop.Open();return;}
            if(e.Button==MouseButtons.Left)single.Start();
        };
        tray.MouseDoubleClick+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left){single.Stop();ShowMain(-1);}};
    }
    sealed class TrayPanel:Form {
        readonly RemoveKeys host;
        readonly Rectangle[] hit=new Rectangle[15];
        readonly float[] blend=new float[15];
        readonly System.Windows.Forms.Timer tick=new System.Windows.Forms.Timer();
        readonly Stopwatch watch=new Stopwatch();
        int hot=-1,pressed=-1,focus=-1;
        float anim,hidden,login;
        int targetY;
        bool closingMenu;
        readonly ToolTip hint=new ToolTip{InitialDelay=550,ReshowDelay=120,ShowAlways=true};
        public TrayPanel(RemoveKeys parent){
            host=parent;Text=L("АКУ1 • Быстрые действия","AKU1 • Quick actions");DoubleBuffered=true;AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;
            ClientSize=new Size(356,525);BackColor=C(0x151516);
            using(var path=new GraphicsPath()){
                path.AddArc(0,0,36,36,180,90);path.AddArc(320,0,36,36,270,90);path.AddArc(320,489,36,36,0,90);path.AddArc(0,489,36,36,90,90);path.CloseFigure();
                Region=new Region(path);
            }
            hit[13]=new Rectangle(201,15,50,30);hit[14]=new Rectangle(257,15,38,30);
            hit[0]=new Rectangle(18,85,155,40);hit[1]=new Rectangle(182,85,156,40);
            for(int i=0;i<4;i++)hit[2+i]=new Rectangle(19,169+i*37,318,36);
            hit[6]=new Rectangle(16,330,324,38);hit[7]=new Rectangle(16,369,324,38);hit[12]=new Rectangle(16,408,324,38);
            hit[8]=new Rectangle(17,468,150,39);hit[9]=new Rectangle(177,468,92,39);hit[10]=new Rectangle(276,468,64,39);hit[11]=new Rectangle(302,17,36,36);
            tick.Interval=16;tick.Tick+=delegate{Step();};
            Deactivate+=delegate{if(Visible&&!host.preview)Dismiss();};
            VisibleChanged+=delegate{if(!Visible)tick.Stop();};
            FormClosing+=delegate(object s,FormClosingEventArgs e){if(e.CloseReason==CloseReason.UserClosing&&!host.closing){e.Cancel=true;Dismiss();}};
            RefreshState();
        }
        protected override void Dispose(bool disposing){if(disposing){tick.Dispose();hint.Dispose();}base.Dispose(disposing);}
        public void RefreshState(){
            if(!Visible){anim=host.animate?1:0;hidden=host.autoStart?1:0;login=host.launchHidden?1:0;}
            else{tick.Start();Invalidate();}
        }
        public void Open(){
            if(Visible&&!closingMenu){Dismiss();return;}
            var pt=Cursor.Position;var a=Screen.FromPoint(pt).WorkingArea;
            targetY=Math.Max(a.Top,Math.Min(a.Bottom-Height-10,pt.Y> a.Top+a.Height/2?pt.Y-Height-12:pt.Y+12));
            Left=Math.Max(a.Left,Math.Min(a.Right-Width-10,pt.X-Width/2));
            Top=targetY+8;Opacity=.02;closingMenu=false;hot=focus=pressed=-1;
            Array.Clear(blend,0,blend.Length);host.ReadStartup();RefreshState();watch.Restart();Show();Activate();tick.Start();
        }
        void Dismiss(){if(!Visible||closingMenu)return;closingMenu=true;watch.Restart();tick.Start();}
        static bool Ease(ref float n,bool flag){
            float target=flag?1:0;if(n==target)return false;
            n+=(target-n)*.26f;if(Math.Abs(n-target)<.015)n=target;return true;
        }
        void Step(){
            if(!Visible){tick.Stop();return;}
            double t=Math.Min(1,watch.Elapsed.TotalMilliseconds/(closingMenu?105:180));
            if(closingMenu){Opacity=1-t*t;if(t>=1)Hide();return;}
            double f=Math.Pow(1-t,3);Opacity=1-f;Top=targetY+(int)Math.Round(f*8);
            bool more=Ease(ref anim,host.animate)|Ease(ref hidden,host.autoStart)|Ease(ref login,host.launchHidden);
            for(int i=0;i<hit.Length;i++)more|=Ease(ref blend[i],hot==i||focus==i);
            if(more)Invalidate();else if(t>=1)tick.Stop();
        }
        static Color Mix(Color a,Color b,float t){return Color.FromArgb((int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));}
        void Switcher(Graphics g,int y,float k){
            var fill=Mix(C(0x454547),gold,k);
            Box(g,new Rectangle(286,y-10,39,20),10,fill,fill);
            using(var b=new SolidBrush(Mix(paper,ink,k)))g.FillEllipse(b,289+19*k,y-7,14,14);
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;Setup(g);
            Box(g,new Rectangle(0,0,355,524),18,BackColor,C(0x464644));
            using(var gradient=new LinearGradientBrush(new Rectangle(1,1,354,125),C(0x262524),BackColor,90f))g.FillRectangle(gradient,1,1,354,124);
            Box(g,new Rectangle(1,1,353,522),17,Color.Transparent,C(0x373737));
            host.I(g,"icon",45,42,50);T(g,L("АКУ1","AKU1"),83,30,23,paper,"Segoe UI Black");
            using(var brush=new SolidBrush(host.paused?gray:gold))g.FillEllipse(brush,85,54,7,7);
            T(g,host.Status(),100,57,14,host.paused?gray:paper);
            Box(g,hit[13],8,C(blend[13]>0?0x3c3934:0x282728),line);
            T(g,english?"EN":"RU",226,30,13,paper,"Segoe UI",true,true);
            Box(g,hit[14],8,C(blend[14]>0?0x534226:0x332c20),C(0x55482c));host.I(g,"heart",276,30,19);
            if(blend[11]>0)Box(g,hit[11],10,C(0x333333),line);
            host.I(g,"close",320,35,19);
            Box(g,hit[0],11,Mix(paper,gold,blend[0]),Color.Transparent);
            T(g,host.paused?L("Продолжить","Resume"):L("Пауза","Pause"),96,105,15,ink,"Segoe UI",true,true);
            Box(g,hit[1],11,Mix(C(0x272727),C(0x404040),blend[1]),C(0x424242));
            T(g,host.resumeAt>DateTime.Now?L("Ещё 10 минут","Add 10 min"):L("Пауза на 10 мин","Pause for 10 min"),260,105,14,paper,"Segoe UI",true,true);
            T(g,L("ГОРЯЧИЕ КЛАВИШИ","HOTKEYS"),22,149,12,gray,"Segoe UI",true);
            T(g,L("Изменить  ↗","Edit  ↗"),251,149,13,gray);
            Box(g,new Rectangle(17,167,322,151),12,C(0x1d1d1f),C(0x323234));
            for(int j=2;j<=8;j++){int i=j==8?12:j;
                var r=hit[i];int y=r.Y+r.Height/2;
                if(i>2&&i<6)using(var pen=new Pen(line))g.DrawLine(pen,32,r.Y,322,r.Y);
                if(blend[i]>0)Box(g,r,9,Color.FromArgb((int)(20*blend[i]),255,255,255),Color.Transparent);
                if(i<6){
                    T(g,host.titles[i-2],32,y,15,paper);
                    Box(g,new Rectangle(267,y-13,56,26),7,ink,Mix(C(0x3e3e40),gold,blend[i]));
                    T(g,KeyName(host.keys[i-2]),295,y,14,Mix(paper,gold,blend[i]),"Segoe UI",true,true);
                }else{T(g,i==6?L("Анимация енота","Animate raccoon"):i==7?L("Запускать при входе в Windows","Start at Windows sign-in"):L("Сразу сворачивать в трей","Start minimized to tray"),26,y,15,paper);Switcher(g,y,i==6?anim:i==7?hidden:login);}
            }
            using(var pen=new Pen(line))g.DrawLine(pen,19,456,337,456);
            Box(g,hit[8],10,Mix(C(0x262628),C(0x353538),blend[8]),C(0x404040));
            T(g,L("Открыть АКУ1","Open AKU1"),92,487,14,paper,"Segoe UI",true,true);
            T(g,L("Связаться","Contact"),223,487,14,Mix(gray,gold,blend[9]),"Segoe UI",false,true);
            T(g,L("Выход","Exit"),308,487,14,Mix(gray,C(0xffaa99),blend[10]),"Segoe UI",false,true);
        }

        int Find(Point p){for(int i=0;i<hit.Length;i++)if(hit[i].Contains(p))return i;return -1;}
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);int id=Find(e.Location);if(hot==id)return;
            hot=id;focus=-1;Cursor=id<0?Cursors.Default:Cursors.Hand;tick.Start();
            hint.SetToolTip(this,id==13?(english?"Русский":"English"):id==14?L("Угостить кофе","Buy a coffee"):id==7?L("Только для вашей учётной записи Windows.","Only for your Windows account."):id==12?L("Скрывать главное окно при обычном и автоматическом запуске.","Hide the window at login and manual startup."):id>=2&&id<=5?L("Поменять назначение клавиши","Change shortcut"):null);
        }
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=-1;tick.Start();}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);pressed=e.Button==MouseButtons.Left?Find(e.Location):-1;}
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);int id=pressed;pressed=-1;if(id>=0&&id==Find(e.Location)&&!closingMenu)Act(id);}
        protected override bool ProcessCmdKey(ref Message m,Keys key){
            if(key==Keys.Escape){Dismiss();return true;}
            if(key==Keys.Down||key==Keys.Up||key==Keys.Tab||key==(Keys.Shift|Keys.Tab)){
                bool up=key==Keys.Up||key==(Keys.Shift|Keys.Tab);
                int[] order={0,1,2,3,4,5,6,7,12,8,9,10,13,14,11};int at=Array.IndexOf(order,focus);focus=order[at<0?(up?14:0):(at+(up?14:1))%15];hot=-1;tick.Start();return true;
            }
            if((key==Keys.Enter||key==Keys.Space)&&focus>=0){Act(focus);return true;}
            return base.ProcessCmdKey(ref m,key);
        }
        void Act(int id){
            if(id==13){host.ChangeLanguage(!english);return;}if(id==14){Hide();host.OpenLink(Coffee);return;}if(id==0){host.Pause();return;}
            if(id==1){if(host.resumeAt>DateTime.Now){DateTime prior=host.resumeAt;host.resumeAt=prior.AddMinutes(10);host.Sync();Invalidate();}else host.SetPause(true,10);return;}
            if(id>=2&&id<=5){host.ShowMain(id-2);return;}
            if(id==7){host.ChangeStartup(!host.autoStart);RefreshState();return;}if(id==6||id==12){
                if(id==6){host.animate=!host.animate;host.motion.Enabled=host.animate&&host.Visible&&host.WindowState!=FormWindowState.Minimized&&!host.preview;host.Invalidate();}
                else host.launchHidden=!host.launchHidden;
                host.SavePrefs();RefreshState();return;
            }
            if(id==8)host.ShowMain(-1);
            if(id==9){host.ShowMain(-1);host.RunAction(6);}
            if(id==10){host.closing=true;Hide();Application.ExitThread();}
            if(id==11)Dismiss();
        }
        public void Snapshot(string file){
            using(var bmp=new Bitmap(Width,Height)){DrawToBitmap(bmp,ClientRectangle);bmp.Save(file,System.Drawing.Imaging.ImageFormat.Png);}
        }
    }
}
