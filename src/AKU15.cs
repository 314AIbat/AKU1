using System;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly:System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly:System.Reflection.AssemblyInformationalVersion("1.0")]
[assembly:System.Reflection.AssemblyTitle("АКУ1 — Адаптивная кисть удаления")]
[assembly:System.Reflection.AssemblyDescription("Горячие клавиши для инструмента «Удаление» в Photoshop")]
[assembly:System.Reflection.AssemblyCompany("314AIBAT")]
[assembly:System.Reflection.AssemblyProduct("АКУ1")]
sealed partial class RemoveKeys : Form {
    const int WM_HOTKEY=0x312, MOD_NOREPEAT=0x4000;
    const int WM_MOUSEMOVE=0x200, WM_LBUTTONDOWN=0x201, WM_LBUTTONUP=0x202;
    static readonly IntPtr zero=IntPtr.Zero;
    [StructLayout(LayoutKind.Sequential)] struct Rect {
        public int x,y,right,bottom;
        public int w {get{return right-x;}} public int h {get{return bottom-y;}}
        public override string ToString(){return x+","+y+" "+w+"x"+h;}
    }
    delegate bool EnumProc(IntPtr h, IntPtr p);
    delegate void ForegroundEvent(IntPtr hook,uint ev,IntPtr h,int obj,int child,uint tid,uint time);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rect r);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc,IntPtr p);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h,EnumProc proc,IntPtr p);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder b,int n);
    [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,int flags);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point pt);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window,int id,int modifiers,int key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window,int id);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min,uint max,IntPtr module,ForegroundEvent proc,uint pid,uint thread,uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpi);
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h,ref Point pt);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,int msg,IntPtr w,IntPtr l);

    readonly NotifyIcon tray=new NotifyIcon();
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
    readonly ForegroundEvent foreground;
    readonly IntPtr hook;
    readonly bool[] registered=new bool[4];
    bool paused, busy, closing;
    IntPtr active;
    static bool debug;
    static void Log(string msg) {
        if(debug)try {File.AppendAllText(Path.ChangeExtension(Application.ExecutablePath,"log"),DateTime.Now.ToString("HH:mm:ss.fff")+" "+msg+Environment.NewLine);}catch{}
    }
    static string Class(IntPtr h){var b=new StringBuilder(100); GetClassName(h,b,100);return b.ToString();}
    static uint Pid(IntPtr h){uint pid;GetWindowThreadProcessId(h,out pid);return pid;}
    static Rect Area(IntPtr h){Rect r;GetWindowRect(h,out r);return r;}
    static bool IsPS(IntPtr h) {
        if(h==zero || Class(h)!="Photoshop" || !IsWindowEnabled(h))return false;
        try {using(var p=Process.GetProcessById((int)Pid(h)))return p.ProcessName.Equals("Photoshop",StringComparison.OrdinalIgnoreCase);}
        catch{return false;}
    }
    static bool ButtonHeld(){return GetAsyncKeyState(1)<0 || GetAsyncKeyState(2)<0 || GetAsyncKeyState(4)<0;}
    void Warn(string text) {Log(text);tray.ShowBalloonTip(2500,L("АКУ1 • Фотошоп","AKU1 • Photoshop"),text,ToolTipIcon.Warning);}

    const string TG="https://t.me/p_ai_bat", VK="https://vk.ru/paibat", Coffee="https://pay.cloudtips.ru/p/56e0a068";
    static readonly string Settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"314AIBAT","RemoveKeys","keys.txt");
    readonly int[] keys={1,2,3,4};
    static Color C(int rgb){return Color.FromArgb(255,Color.FromArgb(rgb));}
    static readonly Color ink=C(0x0d0d0e),paper=C(0xf5f5f5),gold=C(0xffde87),gray=C(0xb6b6b6),line=C(0x303031);
    readonly Rectangle[] zones=new Rectangle[29];
    int hover=-1,edit=-1,focusId=-1,down=-1;
    Image mascot;
    Bitmap hero;
    [DllImport("user32.dll")]static extern bool ReleaseCapture();
    [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr h,int m,IntPtr wp,IntPtr lp);
    static void Box(Graphics g,Rectangle r,int radius,Color bg,Color edge){
        using(var path=new GraphicsPath()){
            int d=radius*2;
            path.AddArc(r.X,r.Y,d,d,180,90);path.AddArc(r.Right-d,r.Y,d,d,270,90);path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.X,r.Bottom-d,d,d,90,90);path.CloseFigure();
            using(var b=new SolidBrush(bg))g.FillPath(b,path);
            using(var p=new Pen(edge))g.DrawPath(p,path);
        }
    }
    static void T(Graphics g,string s,int x,int y,int size,Color c,string face="Segoe UI",bool bold=false,bool center=false){
        using(var f=new Font(face,size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
        using(var b=new SolidBrush(c))
        using(var fmt=(StringFormat)StringFormat.GenericTypographic.Clone()){
            fmt.Alignment=center?StringAlignment.Center:StringAlignment.Near;fmt.LineAlignment=StringAlignment.Center;
            g.DrawString(s,f,b,x,y,fmt);
        }
    }
    static void Setup(Graphics g){
        g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
    }

    readonly System.Collections.Generic.Dictionary<string,Image> icons=new System.Collections.Generic.Dictionary<string,Image>();
    Image Asset(string name){
        if(!icons.ContainsKey(name))icons[name]=Image.FromStream(typeof(RemoveKeys).Assembly.GetManifestResourceStream(name+".png"));
        return icons[name];
    }
    void I(Graphics g,string name,int x,int y,int size){g.DrawImage(Asset(name),x-size/2,y-size/2,size,size);}
    readonly System.Windows.Forms.Timer motion=new System.Windows.Forms.Timer();
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly Random random=new Random();
    double nextBlink=2.3,start=-20,duration=.31,lookX,lookY;
    bool again,contact,preview; double sample=0;
    static float ReadN(string[] a, ref int i){return float.Parse(a[i++],System.Globalization.CultureInfo.InvariantCulture);}
    static Bitmap LoadFur(){
        var svg=new System.Xml.XmlDocument();
        using(var stream=typeof(RemoveKeys).Assembly.GetManifestResourceStream("Raccoon.svg"))svg.Load(stream);
        var bmp=new Bitmap(702,702);
        using(var g=Graphics.FromImage(bmp)){
            Setup(g);g.ScaleTransform(702f/1254,702f/1254);
            foreach(System.Xml.XmlElement layer in svg.GetElementsByTagName("path")){
                if(layer.ParentNode.Attributes["id"]==null||layer.ParentNode.Attributes["id"].Value!="fur")continue;
                var a=layer.GetAttribute("d").Split(new char[]{' ',',','\n','\r'},StringSplitOptions.RemoveEmptyEntries);
                using(var p=new GraphicsPath(FillMode.Alternate)){
                    float x=0,y=0;int i=0;string op="M";
                    while(i<a.Length){
                        if(Char.IsLetter(a[i][0]))op=a[i++];float u=ReadN(a,ref i),v=ReadN(a,ref i);
                        if(op=="M"){p.StartFigure();x=u;y=v;op="L";}
                        else if(op=="L"){p.AddLine(x,y,u,v);x=u;y=v;}
                        else{
                            float c=ReadN(a,ref i),d=ReadN(a,ref i),nx=ReadN(a,ref i),ny=ReadN(a,ref i);
                            p.AddBezier(x,y,u,v,c,d,nx,ny);x=nx;y=ny;
                        }
                    }
                    using(var b=new SolidBrush(ColorTranslator.FromHtml(layer.GetAttribute("fill"))))g.FillPath(b,p);
                }
            }
        }
        return bmp;
    }
    void Motion(){
        motion.Interval=33;
        motion.Tick+=delegate{
            if(!Visible||WindowState==FormWindowState.Minimized||preview)return;
            double t=clock.Elapsed.TotalSeconds;
            if(t>=nextBlink){
                start=t;duration=.26+random.NextDouble()*.115;
                again=!again&&random.Next(6)==0;
                nextBlink=t+(again?duration+.14:2.1+random.NextDouble()*6.2);
            }
            Point pt=PointToClient(Cursor.Position);
            double dx=pt.X-654,dy=pt.Y-115,dist=Math.Sqrt(dx*dx+dy*dy+28000);
            lookX+=(dx/dist*14-lookX)*.15;lookY+=(dy/dist*8-lookY)*.15;
            Invalidate(new Rectangle(455,76,375,176));
        };
        VisibleChanged+=delegate{motion.Enabled=animate&&Visible&&!preview;};
        Resize+=delegate{motion.Enabled=animate&&Visible&&WindowState!=FormWindowState.Minimized&&!preview;};
    }
    void Spirit(Graphics g){
        var state=g.Save();
        g.SetClip(new Rectangle(456,76,374,176),CombineMode.Intersect);
        double t=!animate?0:preview?sample:clock.Elapsed.TotalSeconds;
        double phase=(t-start)/duration;
        float close=!animate?0:(float)(phase<0||phase>1?0:phase<.32?phase/.32:phase<.46?1:(1-phase)/.54);
        close=close*close*(3-2*close);
        double pulse=Math.Max(0,1-Math.Abs(t-start-.43)/.75);
        float shift=(float)(Math.Sin(t*1.52)*1.8);
        for(int i=0;i<3;i++){
            int rad=136+i*17;
            using(var pen=new Pen(Color.FromArgb(49-i*9+(int)(pulse*50),gold),.85f)){
                g.DrawEllipse(pen,654-rad,131-rad,rad*2,rad*2);
                pen.Color=Color.FromArgb(120,gold);
                g.DrawArc(pen,654-rad,131-rad,rad*2,rad*2,(float)(i*132+t*(i==1?-11:15)),28);
            }
        }
        for(int i=0;i<28;i++){
            double a=2.4*i+t*(i%2==0?.09:-.11);double rad=136+i%3*17;
            float x=654+(float)(Math.Cos(a)*rad),y=131+(float)(Math.Sin(a)*rad);
            float l=(float)(1.8+1.5*Math.Sin(i+t*2)+pulse*1.4);
            using(var pen=new Pen(Color.FromArgb(152,gold))){g.DrawLine(pen,x-l,y,x+l,y);g.DrawLine(pen,x,y-l,x,y+l);}
        }
        g.DrawImage(mascot,478f,51f+shift,351f,351f);
        var eye=g.Save();
        g.TranslateTransform(478f,51f+shift);g.ScaleTransform(351f/1254,351f/1254);
        using(var outline=new GraphicsPath()){
            outline.AddBezier(542,229,598,180,657,180,714,229);
            outline.AddBezier(714,229,657,284,599,284,542,229);g.FillPath(Brushes.Black,outline);
        }
        using(var lid=new GraphicsPath()){
            float top=192+53*close,bottom=271-26*close;
            lid.AddBezier(551,229,602,top,654,top,705,229);lid.AddBezier(705,229,654,bottom,602,bottom,551,229);
            var clipped=g.Save();g.SetClip(lid,CombineMode.Intersect);
            g.FillRectangle(Brushes.FloralWhite,540,184,180,100);
            float cx=628+(animate?(float)lookX:0),cy=227+(animate?(float)lookY:0);
            g.FillEllipse(Brushes.Black,cx-33,cy-33,66,66);
            using(var b=new LinearGradientBrush(new RectangleF(cx-30,cy-30,60,60),C(0x915319),C(0xffdf8c),90f))g.FillEllipse(b,cx-29,cy-29,58,58);
            using(var p=new Pen(Color.FromArgb(125,255,225,129),1.8f)){
                for(int j=0;j<28;j++){double a=j*Math.PI/14+t*.22;float u=(float)Math.Sin(a),v=(float)Math.Cos(a);g.DrawLine(p,cx+u*17,cy+v*17,cx+u*27,cy+v*27);}
            }
            float radius=15+(float)Math.Sin(t*2)*1.5f+(float)pulse*3;
            g.FillEllipse(Brushes.Black,cx-radius,cy-radius,radius*2,radius*2);
            g.FillEllipse(Brushes.White,cx-15,cy-16,11,11);g.FillEllipse(Brushes.White,cx+8,cy+6,5,5);
            g.Restore(clipped);using(var p=new Pen(Color.Black,5))g.DrawPath(p,lid);
        }
        g.Restore(eye);
        using(var fade=new LinearGradientBrush(new Rectangle(456,214,374,40),Color.FromArgb(0,16,16,16),C(0x101010),90f))g.FillRectangle(fade,456,215,374,38);
        g.Restore(state);
    }

    void Art(){
        hero=new Bitmap(808,178);
        using(var g=Graphics.FromImage(hero)){
            Setup(g);g.Clear(C(0x101010));
            using(var path=new GraphicsPath()){
                path.AddEllipse(440,-115,378,408);
                using(var grad=new PathGradientBrush(path)){grad.CenterColor=C(0x2a2a2a);grad.SurroundColors=new[]{C(0x101010)};g.FillPath(grad,path);}
            }
            T(g,L("АКУ1","AKU1"),25,43,51,paper,"Segoe UI Black");
            T(g,L("Адаптивная кисть удаления","Adaptive Remove Brush"),29,83,21,paper,"Segoe UI",true);
            T(g,L("Мелочи — без облака. Сложные правки — с ИИ.","Quick fixes without the cloud. AI for complex edits."),29,113,16,gray);
        }
    }
    bool Hot(int id){return hover==id||focusId==id;}
    void Zone(int id,int x,int y,int w,int h){zones[id]=new Rectangle(x,y,w,h);}
    void Chip(Graphics g,int id,string label,int x,int y,int w,bool white){
        Zone(id,x,y,w,35);var r=zones[id];
        Box(g,r,7,white?(Hot(id)?gold:paper):C(Hot(id)?0x343434:0x212121),white?paper:C(Hot(id)?0x999999:0x454545));
        T(g,label,x+w/2,y+17,14,white?ink:paper,"Segoe UI",true,true);
    }
    static string KeyName(int k){return k==0?L("Выкл.","Off"):"F"+k;}
    string[] titles {get{return new string[]{L("Без ИИ","AI off"),L("С генеративным ИИ","Generative AI on"),L("Автоматически","Auto"),L("Сбросить кисть","Reset tool")};}}
    string[] descriptions {get{return new string[]{L("Для мелкой ретуши","For small touch-ups"),L("Для сложного фона","For complex backgrounds"),L("Режим выберет Фотошоп","Let Photoshop decide"),L("Вернуть настройки «Удаления»","Restore Remove tool defaults")};}}
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);if(hero==null)return;var g=e.Graphics;Setup(g);
        Array.Clear(zones,0,zones.Length);
        using(var p=new Pen(line)){g.DrawRectangle(p,0,0,855,565);g.DrawLine(p,0,57,856,57);g.DrawLine(p,24,504,832,504);}
        I(g,"icon",40,29,32);
        T(g,"314AIBAT",64,28,21,paper,"Segoe UI Black");
        T(g,L(" /    ФОТОШОП"," /    PHOTOSHOP"),181,30,12,gray,"Segoe UI",true);
        T(g,L("СБОРКА   /   1.0","BUILD   /   1.0"),525,29,12,gray,"Consolas",true);
        for(int k=0;k<2;k++){
            int x=397+k*48;Zone(26+k,x,14,46,29);
            bool on=english==(k==1);
            Box(g,zones[26+k],8,on?C(0x34322d):C(Hot(26+k)?0x303030:0x191919),on?C(0x695531):line);
            T(g,k==0?"RU":"EN",x+23,28,13,on?gold:gray,"Segoe UI",true,true);
        }
        Zone(8,655,11,101,35);
        Box(g,zones[8],7,C(Hot(8)?0x343434:0x202020),line);
        I(g,"help",673,28,19);T(g,L("Помощь","Help"),690,28,13,paper,"Segoe UI",true);
        for(int i=0;i<2;i++){
            int x=765+i*38;Zone(9+i,x,12,32,32);
            if(Hot(9+i))Box(g,zones[9+i],6,C(0x303030),line);
            I(g,i==0?"minimize":"close",x+16,28,21);
        }
        g.DrawImageUnscaled(hero,24,75);Spirit(g);
        Box(g,new Rectangle(24,75,808,178),12,Color.Transparent,C(0x383838));
        Chip(g,4,L("Свернуть в трей","Hide to tray"),53,202,155,true);
        Chip(g,5,paused?L("Продолжить","Resume"):L("Пауза","Pause"),217,202,118,false);
        using(var b=new SolidBrush(paused?gray:gold))g.FillEllipse(b,354,216,7,7);
        T(g,paused?Status():L("Активно","Active"),369,219,13,paper,"Segoe UI",true);
        if(edit<0){
            T(g,L("ГОРЯЧИЕ КЛАВИШИ","HOTKEYS"),24,288,21,paper,"Segoe UI",true);
            T(g,L("Нажмите на карточку, чтобы сменить клавишу","Choose a card to change its shortcut"),521,288,14,gray);
            for(int i=0;i<4;i++){
                int x=24+i%2*410,y=313+i/2*93;
                Zone(i,x,y,398,82);Box(g,zones[i],10,C(Hot(i)?0x232323:0x181818),C(Hot(i)?0x888888:0x373737));
                T(g,titles[i],x+20,y+29,18,paper,"Segoe UI",true);
                T(g,descriptions[i],x+20,y+54,14,gray);
                Box(g,new Rectangle(x+319,y+23,61,36),7,ink,Hot(i)?gold:C(0x393939));
                T(g,KeyName(keys[i]),x+350,y+41,16,Hot(i)?gold:paper,"Segoe UI",true,true);
            }
        }else{
            T(g,titles[edit],24,288,21,paper,"Segoe UI",true);
            Chip(g,11,L("Назад","Back"),730,271,102,false);
            T(g,L("Выберите клавишу. Если она занята, команды поменяются местами.","Choose a key. If already assigned, the two commands will swap keys."),25,325,15,gray);
            for(int n=0;n<12;n++){
                int k=(n+1)%12;
                Chip(g,12+k,KeyName(k),25+n%6*136,353+n/6*53,125,keys[edit]==k);
            }
            T(g,L("Можно также нажать F1–F11 на клавиатуре. Esc — отмена.","You can also press F1–F11. Press Esc to cancel."),26,469,14,gray);
        }
        Chip(g,6,contact?L("Закрыть контакты","Close contacts"):L("Связь с автором","Contact the author"),24,517,172,false);
        T(g,"314AIBAT",212,534,14,gray,"Consolas",true);
        if(contact){
            Array.Clear(zones,0,6);Array.Clear(zones,11,13);
            Box(g,new Rectangle(24,350,257,158),12,C(0x101010),C(0x535353));
            T(g,L("Автор и поддержка","Author & support"),40,375,17,paper,"Segoe UI",true);
            Chip(g,7,L("Телеграм     @p_ai_bat   ↗","Telegram     @p_ai_bat   ↗"),40,396,225,false);
            Chip(g,24,L("ВКонтакте     314AIBAT   ↗","VK     314AIBAT   ↗"),40,445,225,false);
        }
        Chip(g,28,calibrate?L("Отменить","Cancel"):L("Калибровка","Calibrate"),531,517,131,false);Zone(25,673,517,159,35);Box(g,zones[25],8,C(Hot(25)?0x393126:0x211f1a),C(0x514731));
        I(g,"heart",693,534,19);T(g,L("Угостить кофе","Buy a coffee"),710,534,14,gold,"Segoe UI",true);
    }

    int At(Point pt){for(int i=0;i<zones.Length;i++)if(zones[i].Contains(pt))return i;return -1;}
    protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);int id=At(e.Location);
        if(hover!=id){hover=id;Cursor=id<0?Cursors.Default:Cursors.Hand;Invalidate();}
    }
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=-1;Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){
        base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;
        focusId=-1;down=At(e.Location);
        if(contact&&down<0){contact=false;Invalidate();return;}
        if(down<0&&e.Y<58){ReleaseCapture();SendMessage(Handle,161,new IntPtr(2),zero);}
    }
    protected override void OnMouseUp(MouseEventArgs e){
        base.OnMouseUp(e);int id=down;down=-1;
        if(e.Button==MouseButtons.Left&&id>=0&&At(e.Location)==id)RunAction(id);
    }
    protected override bool ProcessCmdKey(ref Message m,Keys k){
        if(!contact&&edit>=0&&k>=Keys.F1&&k<=Keys.F11){RunAction(13+(int)k-(int)Keys.F1);return true;}
        if(contact&&k==Keys.Escape){contact=false;Invalidate();return true;}
        if(!contact&&k==Keys.Escape){if(edit>=0)RunAction(11);else Hide();return true;}
        if(k==Keys.Tab||k==(Keys.Shift|Keys.Tab)){
            for(int i=0;i<29;i++){focusId=(focusId+(k==Keys.Tab?1:28))%29;if(!zones[focusId].IsEmpty)break;}
            Invalidate();return true;
        }
        if((k==Keys.Enter||k==Keys.Space)&&focusId>=0){RunAction(focusId);return true;}
        return base.ProcessCmdKey(ref m,k);
    }
    void RunAction(int id){
        hover=focusId=-1;Cursor=Cursors.Default;
        if(id!=6)contact=false;
        if(id>=0&&id<4)edit=id;
        if(id>=12&&id<24&&edit>=0){Assign(edit,id-12);edit=-1;}
        switch(id){
            case 4:case 10:Hide();break;
            case 5:Pause();break;
            case 6:contact=!contact;break;
            case 7:contact=false;OpenLink(TG);break;
            case 8:MessageBox.Show(this,L("Откройте фото в Фотошопе. Нажмите одну клавишу, чтобы выбрать «Удаление» и нужный режим. Для мелких правок выберите «Без ИИ», чтобы не ждать облачной обработки. В автоматическом режиме решение принимает Фотошоп. Панель «Окно → Параметры» должна быть видна.\n\nСброс восстанавливает только «Удаление». Пока открыто меню сброса, не двигайте мышь.\n\nАвтозапуск и сворачивание при старте настраиваются в панели енота рядом с часами.\n\nКрестик прячет окно. Щелчок по еноту открывает панель, двойной — главное окно. Средняя кнопка включает паузу или снимает её. Для выхода нажмите правой кнопкой на енота и выберите «Выход».\n\nЕсли кнопка сместилась, выберите «Калибровка». Нужны все три режима. Проверено в Фотошопе 2026 на русском языке при масштабе 100%.","Open a photo and enable Window → Options. Each shortcut selects the Remove tool and its mode. In Auto, Photoshop decides whether to use generative AI.\n\nReset restores only the Remove tool. Keep your mouse still while the menu is open.\n\nClick the tray icon for startup settings, double-click for the main window or middle-click to pause. Choose Exit to quit.\n\nIf the mode button has moved, use Calibrate. Photoshop must provide all three modes. Tested on Russian Photoshop 2026 at 100%."),L("314AIBAT  /  Помощь","314AIBAT  /  Help"));break;
            case 9:WindowState=FormWindowState.Minimized;break;
            case 11:edit=-1;break;
            case 24:contact=false;OpenLink(VK);break;
            case 26:case 27:ChangeLanguage(id==27);break; case 28:Calibrate();break; case 25:OpenLink(Coffee);break;
        }
        Invalidate();
    }
    void OpenLink(string url){try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}catch{MessageBox.Show(url);}}
    void LoadKeys(){
        try{
            var lines=File.ReadAllLines(Settings);var used=new System.Collections.Generic.HashSet<int>();
            var temp=(int[])keys.Clone();
            for(int i=0;i<keys.Length;i++){
                int k=int.Parse(lines[i]);
                if(k<0 || k>11 || (k>0 && !used.Add(k)))return;
                temp[i]=k;
            }
            temp.CopyTo(keys,0);
        }catch{}
    }
    void Assign(int i,int k){

        int other=Array.IndexOf(keys,k);
        if(k!=0&&other>=0) keys[other]=keys[i];
        keys[i]=k;

        try{Directory.CreateDirectory(Path.GetDirectoryName(Settings));File.WriteAllLines(Settings,Array.ConvertAll(keys,v=>v.ToString()));}
        catch{Warn(L("Не удалось сохранить клавиши на диске.","Could not save your shortcuts."));}
    }
    void Reveal(){Show();WindowState=FormWindowState.Normal;Activate();}
    void Pause(){SetPause(!paused,0);}
    RemoveKeys(bool render){preview=render;
        LoadKeys();ReadPrefs();ReadStartup();
        Text=L("314AIBAT  /  АКУ1","314AIBAT  /  AKU1");Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        FormBorderStyle=FormBorderStyle.None;AutoScaleMode=AutoScaleMode.None;
        ClientSize=new Size(856,566);BackColor=ink;StartPosition=FormStartPosition.CenterScreen;
        MaximizeBox=false;DoubleBuffered=true;mascot=LoadFur();Art();Motion();
        FormClosing+=delegate(object sender,FormClosingEventArgs e){if(e.CloseReason==CloseReason.UserClosing&&!closing){e.Cancel=true;Hide();}};
        InitTray();
        IntPtr handle=Handle;
        foreground=delegate{Sync();};
        hook=SetWinEventHook(3,3,zero,foreground,0,0,0);
        timer.Interval=250;timer.Tick+=delegate{if(paused&&resumeAt!=DateTime.MinValue&&DateTime.Now>=resumeAt)SetPause(false,0);else Sync();};timer.Start();Sync();
    }
    void Sync(){
        if(closing||preview)return;
        IntPtr w=GetForegroundWindow();
        if(paused || !IsPS(w))w=zero;
        string tip=L("АКУ1 · ","AKU1 · ")+Status();if(tray.Text!=tip)tray.Text=tip;
        
        if(active==w)return;
        active=w;
        for(int i=0;i<keys.Length;i++) {
            if(registered[i])UnregisterHotKey(Handle,10+i);
            registered[i]=w!=zero && keys[i]>0 && RegisterHotKey(Handle,10+i,MOD_NOREPEAT,111+keys[i]);
            if(w!=zero && keys[i]>0 && !registered[i])Warn(L("Клавиша F","Key F")+keys[i]+L(" занята другой программой."," is already in use."));
        }
        Log("active "+w+" "+String.Join(",",registered));
    }
    void Stop(){
        closing=true;motion.Stop();motion.Dispose();timer.Stop();timer.Dispose();if(hook!=zero)UnhookWinEvent(hook);
        for(int i=0;i<keys.Length;i++)if(registered[i])UnregisterHotKey(Handle,10+i);
        single.Stop();single.Dispose();pop.Dispose();tray.Visible=false;tray.Dispose();pausedIcon.Dispose();
    }
    protected override void WndProc(ref Message m) {
        if(m.Msg!=WM_HOTKEY){base.WndProc(ref m);return;}
        int index=m.WParam.ToInt32()-10;
        IntPtr w=GetForegroundWindow();
        if(busy||paused||index<0||index>=keys.Length||w!=active||!IsPS(w)||ButtonHeld())return;
        busy=true;
        try{bool before=calibrate;Switch(w,2-index);if(before&&!calibrate)tray.ShowBalloonTip(2000,L("АКУ1","AKU1"),L("Положение кнопки сохранено.","Button position saved."),ToolTipIcon.Info);}
        catch(COMException){Warn(L("Фотошоп занят. Завершите действие и повторите нажатие.","Photoshop is busy. Finish your current operation and try again."));}
        catch(Exception ex){Log(ex.ToString());Warn(L("Режим не подтверждён. ","Not confirmed. ")+ex.Message);}
        finally{busy=false;Sync();}
    }
    static void Check(bool ok,string msg){if(!ok)throw new InvalidOperationException(msg);}
    static bool english;
    static string L(string ru,string en){return english?en:ru;}
    static readonly string LanguageFile=Path.Combine(Path.GetDirectoryName(Settings),"language.txt");
    static void LoadLanguage(){
        english=System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName!="ru";
        try{if(File.Exists(LanguageFile))english=File.ReadAllText(LanguageFile).Trim()=="en";}catch{}
    }
    void ChangeLanguage(bool en){
        english=en;
        if(!preview)try{Directory.CreateDirectory(Path.GetDirectoryName(LanguageFile));File.WriteAllText(LanguageFile,en?"en":"ru");}
        catch{Warn(L("Не удалось сохранить язык.","Could not save your language."));}
        Text="314AIBAT  /  "+L("АКУ1","AKU1");
        if(hero!=null)hero.Dispose();Art();Invalidate();Sync();
        if(pop!=null){pop.Text=L("АКУ1 • Быстрые действия","AKU1 • Quick actions");pop.Invalidate();}
    }
    void Calibrate(){
        if(calibrate){calibrate=false;return;}
        string msg=L("1. Откройте снимок и выберите «Удаление». Включите «Окно → Параметры».\n2. Наведите мышь на название текущего режима ИИ в верхней панели. Не нажимайте кнопку мыши.\n3. Нажмите одну из клавиш выбора режима. АКУ1 сохранит позицию после проверки меню.\n\nДля отмены снова нажмите кнопку калибровки.",
        "1. Open a photo, select Remove and enable Window → Options.\n2. Hover over the current AI mode label in the options bar. Do not click.\n3. Press an assigned mode hotkey. AKU1 saves the position after checking the menu.\n\nTo cancel, click Calibrate again.");
        if(MessageBox.Show(this,msg,L("Калибровка","Calibrate"),MessageBoxButtons.OKCancel)==DialogResult.OK){calibrate=true;Hide();}
    }
    static string cachedId="";
    static uint cachedPid;
    static string buildKey;
    static object Attach(uint pid,string path){
        if(cachedPid==pid&&cachedId.Length>0){
            try{return Marshal.GetActiveObject(cachedId);}catch{cachedPid=0;}
        }
        var ids=new System.Collections.Generic.List<string>();
        foreach(string name in Microsoft.Win32.Registry.ClassesRoot.GetSubKeyNames()){
            if(System.Text.RegularExpressions.Regex.IsMatch(name,@"^Photoshop\.Application\.\d+(\.\d+)?$",System.Text.RegularExpressions.RegexOptions.IgnoreCase))ids.Add(name);
        }
        ids.Add("Photoshop.Application");ids.Add("Photoshop.Application.BETA");
        foreach(var id in ids){
            dynamic ps=null;
            try{
                ps=Marshal.GetActiveObject(id);
                if(String.Equals(((string)ps.Path).TrimEnd('\\'),path,StringComparison.OrdinalIgnoreCase)){
                    cachedId=id;cachedPid=pid;return ps;
                }
            }catch{}
            if(ps!=null)Marshal.ReleaseComObject(ps);
        }
        throw new InvalidOperationException(L("Нет подключения к активной версии Фотошопа. Оставьте открытой одну версию.","Cannot connect to this Photoshop instance. Keep one version open."));
    }
    static void SelectTool(IntPtr w){
        string path;
        using(var p=Process.GetProcessById((int)Pid(w))){
            path=Path.GetDirectoryName(p.MainModule.FileName);
            buildKey=p.MainModule.FileVersionInfo.FileMajorPart.ToString();
        }
        dynamic app=Attach(Pid(w),path);
        try{
            Check(GetForegroundWindow()==w&&!ButtonHeld(),L("Окно не активно.","Window is not active."));
            if((string)app.CurrentTool!="removeTool"){
                app.CurrentTool="removeTool";
                Check((string)app.CurrentTool=="removeTool",L("Откройте фото и выберите «Удаление».","Open a photo and select the Remove tool."));
                Thread.Sleep(65);
            }
        }finally{Marshal.ReleaseComObject(app);}
    }
    static IntPtr Panel(IntPtr w) {
        IntPtr bar=zero;
        EnumChildWindows(w,delegate(IntPtr h,IntPtr p){
            if(IsWindowVisible(h)&& Class(h)=="PSViewC" && Class(GetParent(h))=="OWL.ControlBar"){bar=h;return false;}return true;
        },zero);
        return bar;
    }
    // The AI/Pro switch moves all Remove options as a group. Follow the brush size edit.
    static double scale;
    static int PX(double u){return (int)Math.Round(u*scale);}
    static string LayoutFile;
    static int editLeft;
    static bool calibrate;
    static bool ModeButton(IntPtr panel, Rect bar, out Point pt) {
        scale=bar.h/31.0;
        int matches=0,left=0,width=0;
        EnumChildWindows(panel,delegate(IntPtr h,IntPtr p){
            if(Class(h)!="Edit"||!IsWindowVisible(h))return true;
            Rect e=Area(h);
            if(e.w>=PX(12)&&e.w<=PX(110)&&e.h>=PX(7)&&e.h<=PX(29)&&e.x>=bar.x+PX(80)&&Math.Abs(e.y+e.h/2-bar.y-bar.h/2)<=PX(6)){
                left=e.x;matches++;width=e.w;
            }
            return true;
        },zero);
        editLeft=left;
        LayoutFile=Path.Combine(Path.GetDirectoryName(Settings),"layout-"+buildKey+"-"+bar.h+"-"+width+"-"+(left-bar.x)+".txt");
        int dx=PX(309);
        try{int v;if(File.Exists(LayoutFile)&&int.TryParse(File.ReadAllText(LayoutFile),out v)&&v>PX(70)&&v<PX(650))dx=v;}catch{}
        pt=new Point(left+dx,bar.y+bar.h/2);
        return matches==1;
    }
    static IntPtr Popup(IntPtr w,Rect bar,Point button){
        IntPtr popup=zero;
        EnumWindows(delegate(IntPtr h,IntPtr p){
            if(h==w||Pid(h)!=Pid(w)||!IsWindowVisible(h))return true;
            Rect r=Area(h);
            if(r.w<PX(105)||r.w>PX(610)||r.h<PX(65)||r.h>PX(610)||button.X<r.x-PX(70)||button.X>r.right+PX(70))return true;
            if(Math.Min(Math.Abs(r.y-bar.bottom),Math.Abs(r.bottom-bar.y))>PX(45))return true;
            if(FindRadio(h,0)!=zero&&FindRadio(h,1)!=zero&&FindRadio(h,2)!=zero){popup=h;return false;}
            return true;
        },zero);
        return popup;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h,int msg,IntPtr w,StringBuilder l,int flags,int ms,out IntPtr result);
    static string Caption(IntPtr h) {
        var b=new StringBuilder(120);
        IntPtr n;
        SendMessageTimeout(h,13,new IntPtr(b.Capacity),b,2,100,out n);
        return b.ToString();
    }
    // Photoshop exposes native radio buttons inside its mode popup.
    static int ModeOf(string name){
        var s=name.Replace("&","").Replace("…","").Trim().ToLowerInvariant().Replace('ё','е');
        if(s=="auto"||s=="авто"||s.StartsWith("auto (")||s.StartsWith("авто ("))return 0;
        if(s=="generative ai on"||s=="генеративный ии включен")return 1;
        if(s=="generative ai off"||s=="генеративный ии выключен")return 2;
        return -1;
    }
    static IntPtr FindRadio(IntPtr popup,int mode){
        IntPtr match=zero;
        EnumChildWindows(popup,delegate(IntPtr h,IntPtr p){
            if(Class(h)=="Button" && IsWindowVisible(h) && IsWindowEnabled(h) && ModeOf(Caption(h))==mode){
                match=h;return false;
            }
            return true;
        },zero);
        return match;
    }
    static void PressControl(IntPtr h,Point pt) {
        Check(h!=zero && WindowFromPoint(pt)==h && !ButtonHeld(),L("Панель перекрыта.","Options bar is covered."));
        Check(ScreenToClient(h,ref pt),L("Панель недоступна.","Options bar unavailable."));
        IntPtr loc=new IntPtr((pt.Y<<16)|(pt.X&65535));
        foreach(int msg in new[]{WM_MOUSEMOVE,WM_LBUTTONDOWN,WM_LBUTTONUP})
            Check(PostMessage(h,msg,new IntPtr(msg==WM_LBUTTONDOWN?1:0),loc),L("Фотошоп занят.","Photoshop is busy."));
    }
    static int Selected(IntPtr popup){
        int winner=-1;var radios=new IntPtr[3];
        for(int i=0;i<3;i++){
            radios[i]=FindRadio(popup,i);
            if(radios[i]==zero)return -1;
            IntPtr result;
            if(Query(radios[i],240,zero,zero,2,70,out result)!=zero&&result.ToInt32()==1){
                if(winner>=0)return -1;winner=i;
            }
        }
        if(winner>=0)return winner;
        // Owner-drawn buttons may omit BM_GETCHECK. Sample the marks relative to each label.
        for(int i=0;i<3;i++){
            Rect r=Area(radios[i]);int size=Math.Max(10,PX(14));
            int x=r.x+PX(7)-size/2,y=r.y+r.h/2-size/2;
            if(WindowFromPoint(new Point(x+size/2,y+size/2))!=radios[i])return -1;
            using(var bmp=new Bitmap(size,size)){
                using(var g=Graphics.FromImage(bmp))g.CopyFromScreen(x,y,0,0,bmp.Size);
                int count=0;int bg=bmp.GetPixel(0,0).G;
                for(int u=0;u<size;u++)for(int v=0;v<size;v++){
                    if(Math.Abs(bmp.GetPixel(u,v).G-bg)>70)count++;
                }
                if(count>size*size*.14){if(winner!=-1)return -1;winner=i;}
            }
        }
        return winner;
    }
    static bool WaitFor(Func<bool> ready,int ms) {
        var sw=Stopwatch.StartNew();
        do { if(ready())return true;Thread.Sleep(12); }while(sw.ElapsedMilliseconds<ms);
        return ready();
    }

    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetMenuString(IntPtr menu,uint id,StringBuilder text,int len,uint flags);
    [DllImport("user32.dll")]static extern int GetMenuItemCount(IntPtr menu);
    [DllImport("user32.dll")]static extern bool GetMenuItemRect(IntPtr h,IntPtr menu,uint id,out Rect r);
    [DllImport("user32.dll",EntryPoint="SendMessageTimeoutW")]static extern IntPtr Query(IntPtr h,int msg,IntPtr w,IntPtr l,int flags,int ms,out IntPtr result);
    [DllImport("oleacc.dll")]static extern int AccessibleObjectFromWindow(IntPtr hwnd,uint id,ref Guid guid,[MarshalAs(UnmanagedType.Interface)]out Accessibility.IAccessible obj);
    [DllImport("user32.dll")]static extern uint GetMenuItemID(IntPtr m,int pos);
    static string Item(IntPtr menu,uint n){
        var b=new StringBuilder(160);GetMenuString(menu,n,b,160,1024);return b.ToString().Replace("&","").Trim();
    }
    [DllImport("user32.dll")]static extern void mouse_event(uint flags,uint x,uint y,uint data,UIntPtr extra);
    static void ResetOne(IntPtr w,IntPtr bar,Point button){
        Point pt=new Point(editLeft-PX(142),button.Y);
        Check(WindowFromPoint(pt)==bar && GetForegroundWindow()==w && !ButtonHeld(),L("Панель недоступна.","Options bar unavailable."));
        Point anchor=pt;ScreenToClient(bar,ref pt);
        var loc=new IntPtr((pt.Y<<16)|(pt.X&65535));
        foreach(int msg in new[]{512,516,517})PostMessage(bar,msg,new IntPtr(msg==516?2:0),loc);
        IntPtr popup=zero;
        Check(WaitFor(delegate{
            EnumWindows(delegate(IntPtr h,IntPtr p){
                if(Pid(h)==Pid(w)&&Class(h)=="#32768"&&IsWindowVisible(h)){popup=h;return false;}return true;
            },zero);return popup!=zero;
        },650),L("Нет меню сброса. Щёлкните правой кнопкой по значку инструмента и выберите «Восстановить инструмент».","Reset menu unavailable. Right-click the tool icon and choose Reset Tool."));
        try{
            IntPtr menu;Query(popup,0x1e1,zero,zero,2,200,out menu);
            string first=Item(menu,0),second=Item(menu,1);
            Thread.Sleep(65);
            Query(popup,0x1e1,zero,zero,2,200,out menu);
            Log("handle "+menu+" count "+GetMenuItemCount(menu)+" ids "+GetMenuItemID(menu,0)+" "+GetMenuItemID(menu,1)+" area "+Area(popup));
            Guid guid=typeof(Accessibility.IAccessible).GUID;Accessibility.IAccessible acc;
            if(AccessibleObjectFromWindow(popup,0xfffffffc,ref guid,out acc)==0){
                Log("accessible "+acc.accChildCount);
                if(acc.accChildCount==2){first=acc.get_accName(1);second=acc.get_accName(2);}
            }
            Log("menu "+first+" / "+second);
            Rect bounds=Area(popup);
            bool standard=(first=="Восстановить инструмент" && second=="Восстановить все инструменты") || (first=="Reset Tool" && second=="Reset All Tools");
            bool ownerDraw=String.IsNullOrEmpty(first)&&String.IsNullOrEmpty(second)&&GetMenuItemID(menu,0)==1216&&GetMenuItemID(menu,1)==1218&&bounds.w>=PX(85)&&bounds.w<=PX(360)&&bounds.h>=PX(30)&&bounds.h<=PX(75)&&Math.Abs(bounds.x-anchor.X)<PX(50)&&Math.Abs(bounds.y-anchor.Y)<PX(60);
            Check(GetMenuItemCount(menu)==2 && (standard||ownerDraw),L("Сброс отменён. Не распознано меню.","Unknown menu. Reset cancelled."));
            Rect r;
            Check(GetMenuItemRect(zero,menu,0,out r)&&r.h>5,L("Нет команды сброса.","Reset command unavailable."));
            var pos=new Point(r.x+r.w/2,r.y+r.h/2);
            Check(WindowFromPoint(pos)==popup && Pid(GetForegroundWindow())==Pid(w),L("Меню перекрыто.","Menu is covered."));
            Point old=Cursor.Position;
            try{
                Cursor.Position=pos;Thread.Sleep(30);
                Check(Cursor.Position==pos && WindowFromPoint(pos)==popup && (standard||GetMenuItemID(menu,0)==1216),L("Сброс отменён.","Reset cancelled."));
                mouse_event(2,0,0,0,UIntPtr.Zero);mouse_event(4,0,0,0,UIntPtr.Zero);
                Thread.Sleep(65);
            }finally{if(Cursor.Position==pos)Cursor.Position=old;}
            Check(WaitFor(delegate{return !IsWindowVisible(popup);},500),L("Сброс не подтверждён.","Could not confirm reset."));
            Point verify;ModeButton(bar,Area(bar),out verify);Log("reset closed");
        }finally{if(IsWindowVisible(popup)&&Pid(popup)==Pid(w))PostMessage(popup,256,new IntPtr(27),zero);}
    }
    static void Switch(IntPtr w,int mode) {
        Log("mode "+mode);
        SelectTool(w);
        IntPtr bar=Panel(w);Rect b=Area(bar);
        Log("bar "+b);
        Check(bar!=zero && b.h>=23 && b.h<=104 && b.w>b.h*13,L("Включите «Окно → Параметры» и проверьте масштаб интерфейса.","Enable Window → Options and check scaling."));
        Point button=Point.Empty;
        Check(WaitFor(delegate{return ModeButton(bar,b,out button);},300),L("Не нашёл поле размера кисти. Проверьте панель параметров.","Brush size field not found. Check the options bar."));
        bool learn=calibrate&&mode>=0;
        if(learn){
            button=Cursor.Position;
            Check(button.X-editLeft>PX(70)&&button.X-editLeft<PX(650)&&WindowFromPoint(button)==bar,L("Наведите мышь на кнопку режима ИИ и нажмите назначенную клавишу.","Hover over the AI mode button and press an assigned shortcut."));
        }
        Log("button "+button);
        if(mode==-1){ResetOne(w,bar,button);return;}
        Check(GetForegroundWindow()==w && WindowFromPoint(button)==bar,L("Панель параметров перекрыта.","Options bar is covered."));

        IntPtr popup=Popup(w,b,button);
        if(popup==zero) {
            PressControl(bar,button);
            Check(WaitFor(delegate{return (popup=Popup(w,b,button))!=zero;},450),L("Меню не найдено. Нажмите Esc и выберите «Калибровка».","Mode menu not found. Press Esc, then use Calibrate."));
        }
        Rect r=Area(popup);
        int selected=-1;
        Log("menu "+Class(popup)+" "+r);
        try{
            Check(WaitFor(delegate{return (selected=Selected(popup))>=0;},550),L("Не видна отметка режима.","Cannot read the selected mode."));
            IntPtr target=FindRadio(popup,mode);
            Check(target!=zero && FindRadio(popup,selected)!=zero,L("Не распознаны названия режимов.","Unrecognized mode labels."));
            Log("selected "+selected);
            if(mode!=selected) {
                Rect ctl=Area(target);
                Point radio=new Point(ctl.x+ctl.w/2,ctl.y+ctl.h/2);
                Check(WindowFromPoint(radio)==target,L("Расположение пунктов изменилось.","Button position changed."));
                Log("target "+Caption(target));
                Check(Class(target)=="Button" && GetAncestor(target,2)==popup && Pid(target)==Pid(w) && Pid(GetForegroundWindow())==Pid(w),L("Меню перекрыто.","Menu is covered."));
                PressControl(target,radio);
                Check(WaitFor(delegate{return Selected(popup)==mode;},400),L("Фотошоп не переключил режим.","Photoshop did not change modes."));
            }
            if(learn){
                Directory.CreateDirectory(Path.GetDirectoryName(LayoutFile));
                File.WriteAllText(LayoutFile,(button.X-editLeft).ToString());calibrate=false;
            }
            Log("confirmed "+mode);
        }finally{
            if(IsWindowVisible(popup)&&Pid(GetForegroundWindow())==Pid(w)&&Popup(w,b,button)==popup){
                PostMessage(popup,0x100,new IntPtr(27),new IntPtr(0x10001));
                PostMessage(popup,0x101,new IntPtr(27),new IntPtr(unchecked((int)0xC0010001)));
                if(!WaitFor(delegate{return !IsWindowVisible(popup);},100) && Popup(w,b,button)==popup && WindowFromPoint(button)==bar && GetForegroundWindow()==w) PressControl(bar,button);
                Check(WaitFor(delegate{return !IsWindowVisible(popup);},100),L("Закройте меню клавишей Esc.","Press Esc to close the menu."));
            }
        }
    }
    [STAThread] static void Main(string[] args){
        LoadLanguage();if(Array.IndexOf(args,"--preview")>=0){if(Array.IndexOf(args,"en")>=0)english=true;if(Array.IndexOf(args,"ru")>=0)english=false;}bool render=args.Length>0 && args[0]=="--preview";bool first;
        using(var mutex=new Mutex(true,render?null:@"Local\PsRemoveKeys2026Ru",out first)){
            if(!first){if(args.Length>0&&args[0]=="--startup")return;MessageBox.Show(L("Утилита уже запущена. Откройте её двойным щелчком по еноту в трее.","Already running. Double-click the raccoon in the system tray."),"314AIBAT");return;}
            SetThreadDpiAwarenessContext(new IntPtr(-4));
            debug=args.Length>0 && args[0]=="--debug";
            Application.EnableVisualStyles();
            using(var form=new RemoveKeys(render)){
                try{if(render&&args.Length>1&&args[1]=="tray"){form.pop.Snapshot(Path.ChangeExtension(Application.ExecutablePath,"png"));form.SetPause(true,10);form.pop.Snapshot(Path.ChangeExtension(Application.ExecutablePath,"paused.png"));return;}if(args.Length>0 && args[0]=="--preview"){form.FormBorderStyle=FormBorderStyle.None;form.ClientSize=new Size(856,566);form.Location=new Point(-5000,-5000);form.StartPosition=FormStartPosition.Manual;form.preview=true;form.Show();if(args.Length>1&&args[1]=="frames"){
    Directory.CreateDirectory("frames");
    using(var picture=new Bitmap(856,566)){
        for(int i=0;i<150;i++){
            double t=i/25.0;
            form.sample=t;form.start=t<1.6?1.12:t<4.75?4.26:4.75;
            form.lookX=12*Math.Sin(t*Math.PI/3);form.lookY=4*Math.Sin(t*Math.PI*2/3);
            form.DrawToBitmap(picture,form.ClientRectangle);
            picture.Save("frames/"+i+".png",System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    return;
}
if(args.Length>1 && args[1]!="home")form.RunAction(args[1]=="contacts"?6:1);using(var bmp=new Bitmap(856,566)){form.DrawToBitmap(bmp,form.ClientRectangle);bmp.Save(Path.ChangeExtension(Application.ExecutablePath,"png"),System.Drawing.Imaging.ImageFormat.Png);}return;}if(args.Length==0||args[0]=="--startup"){if(!form.launchHidden)form.Show();}else if(args[0]!="--tray")form.Show();Application.Run();}finally{form.Stop();}
            }
        }
    }
}

