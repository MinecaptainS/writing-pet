using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using System.Windows.Forms;

static class Native {
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] internal static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr window);
}

class Reading {
    public string Text;
    public string After;
    public bool Clipped;
    public string Field;
    public IntPtr Window;

    // Read just the short passage before the caret, through the editor's accessibility provider.
    public static Reading AtCaret(IntPtr front,int limit=360) {
        if (front == IntPtr.Zero || front != Native.GetForegroundWindow()) return null;
        var focus = AutomationElement.FocusedElement;
        if (focus == null || !focus.Current.IsEnabled || focus.Current.IsPassword) return null;
        var type = focus.Current.ControlType;
        if (type != ControlType.Edit && type != ControlType.Document && type != ControlType.Custom) return null;
        object raw;
        if (!focus.TryGetCurrentPattern(TextPattern.Pattern, out raw)) return null;
        var ranges = ((TextPattern)raw).GetSelection();
        if (ranges.Length != 1) return null;
        var range = ranges[0];
        if (range.CompareEndpoints(TextPatternRangeEndpoint.Start, range, TextPatternRangeEndpoint.End) != 0) return null;
        object readOnly = range.GetAttributeValue(TextPattern.IsReadOnlyAttribute);
        if (!(readOnly is bool) || (bool)readOnly) {
            if (!focus.TryGetCurrentPattern(ValuePattern.Pattern, out raw) || ((ValuePattern)raw).Current.IsReadOnly) return null;
            if (readOnly is bool && (bool)readOnly) return null;
        }
        var right=range.Clone();
        right.MoveEndpointByUnit(TextPatternRangeEndpoint.End,TextUnit.Character,40);
        string after=right.GetText(96);
        int moved=range.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -limit);
        string text = range.GetText(limit*3);
        if (Native.GetForegroundWindow() != front) return null;
        return new Reading { Window=front, Field=string.Join(".",focus.GetRuntimeId()), Text=text, After=after, Clipped=moved==-limit };
    }

    public static int ChangedFrom(string oldText, string text) {
        if (oldText.Length >= 350 && text.Length >= 350 && !text.StartsWith(oldText,StringComparison.Ordinal)) {
            for (int length = Math.Min(oldText.Length,text.Length-1); length > 12; length--)
                if (string.CompareOrdinal(oldText,oldText.Length-length,text,0,length)==0) return length;
        }
        int i=0;
        while (i < oldText.Length && i < text.Length && oldText[i] == text[i]) i++;
        return i;
    }
}

class Hint { public string before { get; set; } public string after { get; set; } public string note { get; set; } public string kind { get; set; } }
class Reply { public int id { get; set; } public Hint[] hints { get; set; } public bool sentence { get; set; } public string polish {get;set;} public bool polishFirst {get;set;} public bool error { get; set; } }

sealed class SuggestionHistory {
    readonly Queue<Hint> entries=new Queue<Hint>();
    public int Count {get {return entries.Count;}}
    public Hint[] ToArray() {return entries.ToArray();}
    public bool AddRange(IEnumerable<Hint> incoming,int limit) {
        var seen=new HashSet<Tuple<string,string,string>>(entries.Select(h=>Tuple.Create(h.kind,h.before,h.after)));
        int added=0;
        foreach(var hint in incoming) {
            if(!seen.Add(Tuple.Create(hint.kind,hint.before,hint.after))) continue;
            if(entries.Count==5) entries.Dequeue();
            entries.Enqueue(hint);
            if(++added==limit) break;
        }
        return added>0;
    }
}

class Engine : IDisposable {
    readonly Process proc;
    readonly StreamWriter input;
    readonly JavaScriptSerializer json = new JavaScriptSerializer();
    int sequence;
    public Engine() {
        string directory = AppDomain.CurrentDomain.BaseDirectory;
        string runtime=RuntimePaths.Node();
        proc = Process.Start(new ProcessStartInfo(runtime, "check.mjs") {
            WorkingDirectory = Path.Combine(directory, "engine"), UseShellExecute = false,
            CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true,
            RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 });
        proc.BeginErrorReadLine();
        input = new StreamWriter(proc.StandardInput.BaseStream, new UTF8Encoding(false)) { AutoFlush = true };
    }
    public Reply Check(string text, int start, bool idle, int polishFrom) {
        int id = ++sequence;
        input.WriteLine(json.Serialize(new { id = id, text = text, start = start, idle = idle, polishFrom = polishFrom }));
        var work = proc.StandardOutput.ReadLineAsync();
        if (!work.Wait(12000) || work.Result == null) throw new IOException("Engine interrupted");
        var result = json.Deserialize<Reply>(work.Result);
        if (result.id != id || result.error) throw new IOException("Engine failed");
        return result;
    }
    public void Dispose() {
        try { if (!proc.HasExited) proc.Kill(); } catch (InvalidOperationException) {}
        try { input.Dispose(); } catch (IOException) {} proc.Dispose();
    }
}

class Bubble : Form {
    const int Header = 38, Grip = 14, MinimumPanel = 98;
    const TextFormatFlags Wrap = TextFormatFlags.NoPadding | TextFormatFlags.WordBreak |
        TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping;
    Bitmap portrait;
    readonly Font heading, main, caption;
    readonly Color paper = Color.FromArgb(255,248,252), ink = Color.FromArgb(66,48,49),
        muted = Color.FromArgb(110,86,95), line = Color.FromArgb(225,207,210);
    public Action TogglePause, ToggleGpt, Quit, Settings;
    public bool Paused, Busy;
    public volatile bool Gpt;
    Hint[] items = new Hint[0];
    Rectangle noticeBounds;
    string notice="";
    string status="", detail="";
    int contentHeight, scroll, manualHeight, startHeight, startScroll;
    bool placed;
    enum Gesture { None, Move, Resize, Scroll }
    Gesture gesture;
    Point origin, initialLocation;
    class Row {
        public Rectangle Label, Change, Note, Copy;
        public string Text;
    }
    readonly List<Row> rows = new List<Row>();
    Rectangle GptBox { get { return new Rectangle(Width-149,5,65,26); } }
    Rectangle PauseBox { get { return new Rectangle(Width-81,5,43,26); } }
    Rectangle CloseBox { get { return new Rectangle(Width-33,5,25,26); } }
    int ViewHeight { get { return Height-Header-Grip; } }
    int MaxScroll { get { return Math.Max(0,contentHeight-ViewHeight); } }
    Rectangle Track { get { return new Rectangle(Width-13,Header,8,ViewHeight); } }
    Rectangle Thumb {
        get {
            var t=Track;
            int h=Math.Min(t.Height,Math.Max(22,(int)((long)t.Height*t.Height/Math.Max(1,contentHeight))));
            return new Rectangle(t.X,t.Y+(MaxScroll==0?0:(int)((long)scroll*(t.Height-h)/MaxScroll)),t.Width,h);
        }
    }
    public string PetTitle {get;private set;}
    public void SetPet(string title,Bitmap image) {PetTitle=title;portrait=image;LayoutContent();}
    public Bubble(Bitmap portrait,string title) {
        PetTitle=title;
        this.portrait=portrait; AutoScaleMode=AutoScaleMode.None; FormBorderStyle=FormBorderStyle.None;
        ShowInTaskbar=false; TopMost=true; DoubleBuffered=true; StartPosition=FormStartPosition.Manual;
        BackColor=paper; heading=new Font("Microsoft YaHei UI",8.5f,FontStyle.Bold);
        main=new Font("Microsoft YaHei UI",10.5f,FontStyle.Bold); caption=new Font("Microsoft YaHei UI",8.5f);
        Size=new Size(370,MinimumPanel);
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    public void Reveal() { Native.SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x0001|0x0002|0x0010|0x0040); }
    protected override CreateParams CreateParams { get { var p=base.CreateParams; p.ExStyle|=0x08000000|0x80; return p; } }
    protected override void WndProc(ref Message msg) {
        if(msg.Msg==0x21) { msg.Result=new IntPtr(3); return; }
        base.WndProc(ref msg);
    }
    static GraphicsPath Round(Rectangle r) {
        var p=new GraphicsPath(); const int d=22;
        p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);
        p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
    }
    static int TextHeight(string text,Font font,int width) {
        return string.IsNullOrEmpty(text)?0:TextRenderer.MeasureText(text,font,new Size(width,int.MaxValue),Wrap).Height;
    }
    public void SetStatus(string message,string note) {
        items=new Hint[0]; status=message; detail=note; notice=""; scroll=0; LayoutContent();
    }
    public void SetHints(Hint[] suggestions,string message="") {
        // Keep the row the writer is reading anchored when other suggestions change.
        int anchor=scroll==0?-1:rows.FindLastIndex(row=>row.Label.Top<=scroll);
        Hint visible=anchor>=0 && anchor<items.Length?items[anchor]:null;
        int offset=visible==null?0:scroll-rows[anchor].Label.Top;
        items=suggestions; notice=message; scroll=0; LayoutContent();
        int index=visible==null?-1:Array.IndexOf(items,visible);
        if(index>=0) ScrollTo(rows[index].Label.Top+offset);
    }
    void LayoutContent() {
        rows.Clear(); int y=7;
        bool list=items.Length>0;
        int x=list?44:18, w=Width-x-22;
        noticeBounds=new Rectangle(16,y,Width-36,TextHeight(notice,caption,Width-36));
        if(notice.Length>0) y=noticeBounds.Bottom+7;
        var names=new List<string>();
        for(int i=0;i<Math.Max(1,items.Length);i++) {
            Hint item=list?items[i]:null;
            bool gpt=list && item.kind=="GPT 润色";
            string change=list?(gpt?item.after:item.before+"  →  "+item.after):status;
            string note=list?item.note:detail;
            var row=new Row{Text=change};
            if(list){row.Label=new Rectangle(x,y,w,TextHeight(item.kind,heading,w));y=row.Label.Bottom+2;}
            row.Change=new Rectangle(x,y,w,TextHeight(change,main,w)); y=row.Change.Bottom+3;
            row.Note=new Rectangle(x,y,w,TextHeight(note,caption,w)); y=row.Note.Bottom;
            if(gpt) {row.Copy=new Rectangle(x,y+2,48,22);y=row.Copy.Bottom;}
            rows.Add(row); names.Add((list?(i+1)+". ":"")+change); y+=i+1<items.Length?19:6;
        }
        AccessibleName=Text=PetTitle+"  "+(notice.Length>0?notice+"  ":"")+string.Join("  ",names);
        AccessibleDescription=list?string.Join("\n",items.Select(v=>v.note)):detail;
        contentHeight=y; var area=placed?Screen.FromControl(this).WorkingArea:Screen.FromHandle(Native.GetForegroundWindow()).WorkingArea;
        int autoHeight=Math.Min(Header+Grip+contentHeight, Math.Max(MinimumPanel,(int)(area.Height*.72)));
        SetHeight(list && manualHeight>0?manualHeight:autoHeight,area);
        if(!placed) {
            Location=new Point(area.Right-Width-20,Math.Max(area.Top,area.Bottom-Height-125));placed=true;
        }
        Invalidate();
    }
    void SetHeight(int requested,Rectangle area) {
        Height=Math.Min(area.Height,Math.Max(MinimumPanel,requested));
        if(placed) Location=new Point(Math.Max(area.Left,Math.Min(Left,area.Right-Width)),Math.Max(area.Top,Math.Min(Top,area.Bottom-Height)));
        using(var shape=Round(ClientRectangle)){var old=Region;Region=new Region(shape);if(old!=null)old.Dispose();}
        ScrollTo(scroll);
    }
    void ScrollTo(int value) {scroll=Math.Max(0,Math.Min(MaxScroll,value));Invalidate();}
    protected override void OnMouseWheel(MouseEventArgs e) {
        ScrollTo(scroll-(int)Math.Round(e.Delta*0.55));base.OnMouseWheel(e);
    }
    protected override void OnMouseDown(MouseEventArgs e) {
        base.OnMouseDown(e); if(e.Button!=MouseButtons.Left)return;
        if(e.X<46 && e.Y<Header){Settings();return;}
        if(GptBox.Contains(e.Location)){ToggleGpt();return;}
        if(PauseBox.Contains(e.Location)){TogglePause();return;}
        if(CloseBox.Contains(e.Location)){Quit();return;}
        origin=PointToScreen(e.Location); initialLocation=Location;startHeight=Height;startScroll=scroll;
        if(e.Y>=Height-Grip){gesture=Gesture.Resize;}
        else if(MaxScroll>0 && Track.Contains(e.Location)){
            if(!Thumb.Contains(e.Location)) ScrollTo(scroll+(e.Y<Thumb.Top?-ViewHeight:ViewHeight));
            startScroll=scroll;gesture=Gesture.Scroll;
        } else {
            if(e.Y>=Header){
                var point=new Point(e.X,e.Y-Header+scroll);
                for(int i=0;i<rows.Count;i++) if(rows[i].Copy.Contains(point)) {
                    try{Clipboard.SetText(items[i].after);}catch(ExternalException){} return;
                }
            }
            gesture=Gesture.Move;
        }
        Capture=true;
    }
    protected override void OnMouseMove(MouseEventArgs e) {
        base.OnMouseMove(e);
        var p=PointToScreen(e.Location); int dy=p.Y-origin.Y;
        if(Capture && gesture==Gesture.Resize) {
            var area=Screen.FromControl(this).WorkingArea;
            manualHeight=Math.Max(MinimumPanel, Math.Min(area.Bottom-Top,startHeight+dy)); SetHeight(manualHeight,area);
        } else if(Capture && gesture==Gesture.Move) {
            var area=Screen.FromPoint(p).WorkingArea;
            Location=new Point(Math.Max(area.Left,Math.Min(initialLocation.X+p.X-origin.X,area.Right-Width)),
                Math.Max(area.Top,Math.Min(initialLocation.Y+dy,area.Bottom-Height)));
        } else if(Capture && gesture==Gesture.Scroll){
            ScrollTo(startScroll+(int)((long)dy*MaxScroll/Math.Max(1,Track.Height-Thumb.Height)));
        }
        Cursor=e.Y>=Height-Grip||gesture==Gesture.Resize?Cursors.SizeNS:Cursors.Default;
    }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e);gesture=Gesture.None;Capture=false; }
    protected override void OnMouseCaptureChanged(EventArgs e) {base.OnMouseCaptureChanged(e);if(!Capture)gesture=Gesture.None;}
    protected override void OnPaint(PaintEventArgs e) {
        var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var path=Round(new Rectangle(0,0,Width-1,Height-1)))
        using(var pen=new Pen(Color.FromArgb(207,183,168),2)) g.DrawPath(pen,path);
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        g.DrawImage(portrait,new Rectangle(10,3,31,31),new Rectangle(0,0,portrait.Width,portrait.Height),GraphicsUnit.Pixel);
        var center=TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding;
        TextRenderer.DrawText(g,PetTitle,heading,new Rectangle(46,5,Width-198,27),muted,TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g,Busy?"GPT …":Gpt?"GPT 开":"GPT 关",caption,GptBox,Gpt?Color.DarkGreen:muted,center);
        TextRenderer.DrawText(g,Paused?"继续":"暂停",caption,PauseBox,muted,center);
        TextRenderer.DrawText(g,"×",main,CloseBox,muted,center);
        using(var pen=new Pen(line)) g.DrawLine(pen,12,Header-1,Width-12,Header-1);
        var saved=g.Save();
        g.SetClip(new Rectangle(2,Header,Width-4,ViewHeight));
        if(notice.Length>0){var r=noticeBounds;r.Offset(0,Header-scroll);TextRenderer.DrawText(g,notice,caption,r,muted,Wrap);}
        for(int i=0;i<rows.Count;i++) {
            Row row=rows[i]; int shift=Header-scroll;
            var change=row.Change; change.Offset(0,shift);
            var note=row.Note;note.Offset(0,shift);
            bool list=items.Length!=0;
            if(list){
                var label=row.Label;label.Offset(0,shift);
                if(i>0) using(var pen=new Pen(line))g.DrawLine(pen,16,label.Top-10,Width-23,label.Top-10);
                TextRenderer.DrawText(g,(i+1)+".",heading,new Rectangle(10,label.Y,29,label.Height),muted,Wrap|TextFormatFlags.Right);
                TextRenderer.DrawText(g,items[i].kind,heading,label,muted,Wrap);
            }
            TextRenderer.DrawText(g,row.Text,main,change,ink,Wrap);
            TextRenderer.DrawText(g,list?items[i].note:detail,caption,note,muted,Wrap);
            if(!row.Copy.IsEmpty){ var copy=row.Copy;copy.Offset(0,shift);TextRenderer.DrawText(g,"复制",caption,copy,muted,Wrap); }
        }
        g.Restore(saved);
        if(MaxScroll>0) using(var brush=new SolidBrush(Color.FromArgb(186,157,167))) g.FillRectangle(brush,Thumb);
        using(var pen=new Pen(line,2)) g.DrawLine(pen,Width/2-14,Height-7,Width/2+14,Height-7);
    }
    protected override void Dispose(bool disposing) {
        if(disposing){heading.Dispose();main.Dispose();caption.Dispose();}base.Dispose(disposing);
    }
}

class Assistant : ApplicationContext {
    readonly Bubble bubble;
    PetProfile profile;
    Bitmap portrait;
    Icon icon;
    readonly NotifyIcon tray;
    readonly ToolStripMenuItem pause;
    readonly System.Windows.Forms.Timer signals = new System.Windows.Forms.Timer();
    readonly IntPtr[] allowedWindows;
    volatile bool enabled = true, closing;
    int epoch;
    readonly SuggestionHistory history = new SuggestionHistory();
    CancellationTokenSource request;
    string lastSentence;
    IntPtr requestWindow;

    public Assistant(EventWaitHandle toggle, IntPtr[] allowedWindows = null, EventWaitHandle resume = null, EventWaitHandle stop = null) {
        this.allowedWindows = allowedWindows;
        profile=PetProfile.Load(PetProfile.Folder);
        portrait=profile.Picture(); icon=MakeIcon(portrait);
        bubble=new Bubble(portrait,profile.Title); var handle=bubble.Handle; bubble.Settings=EditPet;
        bubble.ToggleGpt=()=>{
            if (!enabled) return;
            bubble.Gpt=!bubble.Gpt; Interlocked.Increment(ref epoch);
            CancelPolish(); Ready();
        };
        bubble.TogglePause=Toggle; bubble.Quit=ExitThread;
        pause = new ToolStripMenuItem("暂停提示",null,(s,e)=>Toggle());
        var menu = new ContextMenuStrip();
        menu.Items.Add("伙伴设置…",null,(s,e)=>EditPet()); menu.Items.Add(pause); menu.Items.Add("退出",null,(s,e)=>ExitThread());
        tray = new NotifyIcon { Icon = icon, ContextMenuStrip = menu, Visible = true, Text = profile.Title+" · 开启" };
        tray.MouseClick += (s,e)=>{ if (e.Button == MouseButtons.Left) Toggle(); };
        Ready();
        var thread = new Thread(Watch) { IsBackground = true }; thread.SetApartmentState(ApartmentState.MTA); thread.Start();
        IntPtr lastFront=IntPtr.Zero;
        signals.Interval=240;
        signals.Tick += (s,e)=>{
            if (stop != null && stop.WaitOne(0)) { ExitThread(); return; }
            if (resume != null && resume.WaitOne(0)) { if (!enabled) Toggle(); bubble.Reveal(); }
            if (toggle.WaitOne(0)) Toggle();
            IntPtr front=Native.GetForegroundWindow();
            if (front!=lastFront) { lastFront=front; if(request!=null && requestWindow!=front) CancelPolish(); bubble.Reveal(); }
        };
        signals.Start();
    }
    void Status(string change,string note,bool announce=false) {
        if(history.Count==0) bubble.SetStatus(change,note);
        else bubble.SetHints(history.ToArray(),announce?change+"。"+note:"");
        bubble.Reveal();
    }
    void Ready() { Status("在这里陪你写",bubble.Gpt?"句末通过你的 Codex 账号润色。":"本机校对中。点「GPT 关」开启句末润色。"); }
    static Icon MakeIcon(Bitmap image) {
        using(var small=new Bitmap(image,32,32)) {
            IntPtr handle=small.GetHicon();
            try { using(var wrapper=Icon.FromHandle(handle)) return (Icon)wrapper.Clone(); }
            finally { Native.DestroyIcon(handle); }
        }
    }
    void EditPet() {
        using(var dialog=new PetSettings(profile)) {
            if(dialog.ShowDialog()!=DialogResult.OK) return;
            profile=dialog.Edited;
        }
        var oldPicture=portrait; var oldIcon=icon;
        portrait=profile.Picture(); icon=MakeIcon(portrait);
        bubble.SetPet(profile.Title,portrait); tray.Icon=icon;
        tray.Text=profile.Title+(enabled?" · 开启":" · 已暂停");
        oldIcon.Dispose(); oldPicture.Dispose();
    }
    void Toggle() {
        enabled=!enabled; Interlocked.Increment(ref epoch); bubble.Paused=!enabled; CancelPolish();
        pause.Text=enabled?"暂停提示":"继续提示"; tray.Text=enabled?profile.Title+" · 开启":profile.Title+" · 已暂停";
        if(enabled) Ready(); else Status("已暂停","点右上角「继续」，即可接着校对。",true);
    }
    void RecordHints(IEnumerable<Hint> incoming,int limit) {
        if(history.AddRange(incoming,limit)) {bubble.SetHints(history.ToArray()); bubble.Reveal();}
    }
    void RecordPolish(string sentence,Polish.Result result) {
        var additions=result.suggestions.Where(s=>s!=null && PolishPolicy.KeepsAnchors(sentence,s.revised))
            .Select(s=>new Hint{before=sentence,after=s.revised.Trim(),note=s.reason,kind="GPT 润色"});
        RecordHints(additions,2);
    }
    void Post(int generation, Action action) {
        if (closing) return;
        try { bubble.BeginInvoke((Action)(()=>{ if (!closing && generation == epoch) action(); })); }
        catch (InvalidOperationException) {}
    }
    void CancelPolish() {
        if(request!=null) { var old=request; request=null; old.Cancel(); }
        lastSentence=null; bubble.Busy=false; bubble.Invalidate();
    }
    void StartPolish(string sentence,IntPtr front,int generation) {
        if(!bubble.Gpt || !enabled || request!=null || lastSentence==sentence || string.IsNullOrWhiteSpace(sentence)) return;
        lastSentence=sentence; requestWindow=front;
        var current=new CancellationTokenSource(); var token=current.Token; request=current;
        bubble.Busy=true; bubble.Invalidate();
        Task.Run(()=>{
            Polish.Result result=null; string problem=null;
            try { result=Polish.Run(sentence,token); }
            catch(OperationCanceledException) {}
            catch(InvalidOperationException e) { problem=e.Message.StartsWith("请在")||e.Message.StartsWith("Codex 当前")?e.Message:"请检查 Codex 登录和网络后再打开 GPT。"; }
            catch(Exception) { problem="请检查 Codex 登录和网络后再打开 GPT。"; }
            Post(generation,()=>{
                if(request!=current) return;
                request=null; bubble.Busy=false; bubble.Invalidate();
                if(token.IsCancellationRequested || !bubble.Gpt || Native.GetForegroundWindow()!=front) return;
                if(problem!=null) { bubble.Gpt=false; Status("GPT 已关闭 · 本地校对继续",problem,true); return; }
                if(result==null) return;
                RecordPolish(sentence,result);
            });
        });
    }
    void Watch() {
        Engine engine=null;
        try {
            int generation=-1; Reading previous=null; long changedAt=0; bool idlePending=false;
            var clock=Stopwatch.StartNew();
            while (!closing) {
                Thread.Sleep(150);
                int current=Volatile.Read(ref epoch);
                if (generation!=current) { generation=current; previous=null; idlePending=false; }
                if (!enabled) continue;
                IntPtr front=Native.GetForegroundWindow();
                Reading now=null;
                if (allowedWindows==null || Array.IndexOf(allowedWindows,front)>=0) {
                    try { now=Reading.AtCaret(front); } catch (Exception) { /* The focused provider can disappear during a read. */ }
                }
                if (now==null || previous==null || previous.Window!=front || now.Field!=previous.Field) {
                    if(previous!=null) Post(generation,()=>{CancelPolish();Ready();});
                    previous=now; idlePending=false; continue;
                }
                var prior=previous;
                bool changed=now.Text!=previous.Text;
                int start=changed?Reading.ChangedFrom(previous.Text,now.Text):now.Text.Length;
                previous=now;
                if(changed) {
                    changedAt=clock.ElapsedMilliseconds; idlePending=true;
                    if (now.Text.Length==0) { idlePending=false; Post(generation,()=>{CancelPolish();Ready();}); continue; }
                    Post(generation,()=>{
                        if(lastSentence==null) return;
                        string anchor=lastSentence.Length<=320?lastSentence:lastSentence.Substring(lastSentence.Length-160);
                        if(!now.Text.Contains(anchor)) CancelPolish();
                    });
                    if (!now.Text.Skip(start).Any(c=>!char.IsLetterOrDigit(c))) continue;
                } else {
                    if(!idlePending || clock.ElapsedMilliseconds-changedAt<1250) continue;
                    idlePending=false;
                    if(!char.IsLetter(now.Text[now.Text.Length-1])) continue;
                }
                Reply reply;
                bool incomplete=false;
                try {
                    if(engine==null) engine=new Engine();
                    int polishFrom=bubble.Gpt && changed ? PolishPolicy.AppendedFrom(prior.Text,now.Text,prior.After,now.After,prior.Clipped || now.Clipped,start) : -1;
                    reply=engine.Check(now.Text,start,!changed,polishFrom);
                    if(reply.polishFirst && now.Clipped) {
                        // Expand the local sample only when the sentence start fell outside the fast window.
                        Reading wide=null;
                        try { wide=Reading.AtCaret(front,8192); } catch(Exception) {}
                        if(wide!=null && wide.Field==now.Field && wide.Text.EndsWith(now.Text,StringComparison.Ordinal)) {
                            int extra=wide.Text.Length-now.Text.Length;
                            reply=engine.Check(wide.Text,extra+start,!changed,extra+polishFrom);
                            incomplete=wide.Clipped && reply.polishFirst;
                        } else incomplete=true;
                    }
                }
                catch(Exception) {
                    if (engine!=null) { engine.Dispose(); engine=null; }
                    Post(generation,()=>{ if(enabled) Toggle(); Status("校对引擎未能启动","请安装 Node.js 22 或更新版，再点「继续」。",true); });
                    continue;
                }
                if(!enabled || Native.GetForegroundWindow()!=front) continue;
                Reading verified=null;
                try { verified=Reading.AtCaret(front); } catch(Exception) {}
                if(verified==null || verified.Field!=now.Field || !(verified.Text==now.Text ||
                    (changed && verified.Text.StartsWith(now.Text,StringComparison.Ordinal)))) continue;
                Post(generation,()=>{
                    if(Native.GetForegroundWindow()!=front) return;
                    if(reply.hints.Length>0) RecordHints(reply.hints,int.MaxValue);
                    else if(reply.sentence) Status("这句已检查","暂时没有修改建议。");
                    if(!incomplete && !string.IsNullOrEmpty(reply.polish))
                        StartPolish(reply.polish,front,generation);
                });
            }
        } finally { if(engine!=null) engine.Dispose(); }
    }
    protected override void ExitThreadCore() {
        closing=true; CancelPolish(); signals.Dispose(); tray.Visible=false; tray.ContextMenuStrip.Dispose(); tray.Dispose();
        bubble.Dispose(); icon.Dispose(); portrait.Dispose(); base.ExitThreadCore();
    }
}

static class Program {
    [STAThread] static void Main(string[] args) {
        Native.SetProcessDPIAware(); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        bool first;
        using (var toggle = new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\WritingPetPublicToggle_1",out first))
        using (var resume = new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\WritingPetPublicResume_1"))
        using (var stop = new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\WritingPetPublicStop_1")) {
            if (args.Contains("/off")) { if (!first) stop.Set(); return; }
            if (!first) { if (args.Contains("/on")) resume.Set(); else toggle.Set(); return; }
            Application.Run(new Assistant(toggle,null,resume,stop));
        }
    }
}
