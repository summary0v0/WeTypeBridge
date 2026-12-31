using System;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
using System.Reflection;
using System.Threading;

[assembly: AssemblyTitle("微信语音空格助手 4")]
[assembly: AssemblyDescription("仅在 Codex 空聊天框使用微信输入法原快捷键")]
[assembly: AssemblyVersion("4.0.0.0")]

namespace WeTypeBridge {
    internal static class Program {
        [STAThread] static void Main(){
            bool first;
            using(var mutex=new Mutex(true,@"Local\CodexWeTypeSpaceHelper_d48a69a4",out first)) {
                if(!first){
                    MessageBox.Show("助手已在运行。如果仍是旧版，请先从任务栏托盘退出旧版。","微信语音空格助手 4");
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                try{using(Tray tray=new Tray()){Application.Run();}}
                finally{mutex.ReleaseMutex();}
            }
        }
    }
    internal static class Login {
        internal static readonly string Folder=Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        internal static readonly string Link=Path.Combine(Folder,"WeTypeBridge-Codex.lnk");
        internal static bool Enabled(){return File.Exists(Link);}
        internal static void Change(){
            if(String.IsNullOrEmpty(Folder)||!Directory.Exists(Folder))throw new IOException();
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic shortcut=shell.CreateShortcut(Link);
            if(Enabled()){
                if(!String.Equals((string)shortcut.TargetPath,Application.ExecutablePath,StringComparison.OrdinalIgnoreCase)
                    ||!String.IsNullOrEmpty((string)shortcut.Arguments))throw new InvalidOperationException();
                File.Delete(Link);
            }else{
                shortcut.TargetPath=Application.ExecutablePath;
                shortcut.WorkingDirectory=Path.GetDirectoryName(Application.ExecutablePath);
                shortcut.Description="微信语音空格助手 · 仅适配 Codex 空聊天框";
                shortcut.Save();
            }
        }
    }
    internal static class Log {
        internal static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WeTypeBridge");
        internal static readonly string FileName=Path.Combine(Folder,"status.log");
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.Synchronized)]
        internal static void Add(string status) {
            try {
                Directory.CreateDirectory(Folder);
                if(File.Exists(FileName)&&new FileInfo(FileName).Length>24000)File.WriteAllText(FileName,"");
                File.AppendAllText(FileName,DateTime.Now.ToString("MM-dd HH:mm:ss.fff")+" "+status+Environment.NewLine,
                    new System.Text.UTF8Encoding(false));
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    internal sealed class KeyWindow : NativeWindow,IDisposable {
        internal Action Pressed;
        internal const int Id=7631;
        internal KeyWindow(){CreateHandle(new CreateParams(){Parent=new IntPtr(-3)});}
        protected override void WndProc(ref Message msg){
            if(msg.Msg==0x0312&&msg.WParam.ToInt32()==Id){if(Pressed!=null)Pressed();return;}
            base.WndProc(ref msg);
        }
        public void Dispose(){DestroyHandle();}
    }
    // Only read Windows' on/off metadata for the currently installed WeType component.
    // No microphone API is opened. Session values never leave this process.
    internal sealed class VoiceStatus:IDisposable {
        Microsoft.Win32.RegistryKey key;
        long retry;
        internal Voice Sample(long clock){
            try {
                if(clock>=retry) {
                    retry=clock+15000;
                    Dispose();
                    Process[] processes=Process.GetProcessesByName("wetype_update");
                    try{
                        foreach(var p in processes){
                            string path=p.MainModule.FileName;
                            if(path.IndexOf(@"\Tencent\WeType\",StringComparison.OrdinalIgnoreCase)<0 ||
                                !String.Equals(Path.GetFileName(path),"wetype_update.exe",StringComparison.OrdinalIgnoreCase))continue;
                            string branch=@"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone\NonPackaged\"+path.Replace('\\','#');
                            key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(branch,false);
                            if(key!=null)break;
                        }
                    }finally{foreach(var p in processes)p.Dispose();}
                }
                if(key==null)return default(Voice);
                long stop=Convert.ToInt64(key.GetValue("LastUsedTimeStop",-1L));
                long start=Convert.ToInt64(key.GetValue("LastUsedTimeStart",0L));
                return new Voice(start,stop);
            }catch{Dispose();return default(Voice);}
        }
        public void Dispose(){if(key!=null)key.Dispose();key=null;}
    }
    internal sealed class Tray:IDisposable {
        const string Title="微信语音空格助手 4";
        readonly KeyWindow hot=new KeyWindow();
        readonly NotifyIcon icon=new NotifyIcon();
        readonly ContextMenuStrip menu=new ContextMenuStrip();
        readonly ToolStripMenuItem note=new ToolStripMenuItem("Ctrl + Alt + 4 启动，原键结束");
        readonly ToolStripMenuItem login=new ToolStripMenuItem("Windows 登录时启动");
        readonly ToolStripMenuItem direct=new ToolStripMenuItem("简易模式 · 手动确认空框");
        readonly ToolStripMenuItem prep=new ToolStripMenuItem("只选中空格，我自己按原键");
        readonly ToolStripMenuItem automatic=new ToolStripMenuItem("原快捷键 Ctrl + Alt + 1 自动补位");
        readonly Gate gate=new Gate();
        readonly VoiceStatus voice=new VoiceStatus();
        readonly Chord chord=new Chord();
        volatile Signal source;
        volatile bool live;
        bool inApp;
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
        readonly Icon logo;
        readonly Stopwatch time=Stopwatch.StartNew();
        readonly AutoResetEvent signal=new AutoResetEvent(false);
        volatile bool closed;
        volatile int epoch;
        volatile Port pending;
        volatile string completion;
        volatile bool only;
        volatile bool bypass;
        volatile Editor cached;
        volatile bool warming;
        IntPtr window=IntPtr.Zero;
        int pid;
        bool registered,conflict;
        long lastPress=-3000;
        internal Tray(){
            logo=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            hot.Pressed=OnKey;
            note.Enabled=false;menu.Items.Add(note);
            menu.Items.Add("说明和诊断记录",null,(s,e)=>Help());
            menu.Items.Add(new ToolStripSeparator());
            direct.CheckOnClick=true;prep.CheckOnClick=true;
            direct.Click+=(s,e)=>{
                if(direct.Checked&&MessageBox.Show("仅在你确认 Codex 聊天框完全为空时按 Ctrl + Alt + 4。此模式不检查框内文字和焦点控件，在 Codex 其他位置使用可能覆盖选区。仅本次运行启用？",Title,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)direct.Checked=false;
                Log.Add("direct="+direct.Checked);
            };
            automatic.CheckOnClick=true;automatic.Checked=true;
            automatic.CheckedChanged+=(s,e)=>{epoch++;chord.Reset();gate.Reset();Log.Add("auto="+automatic.Checked);};
            menu.Items.Add(automatic);menu.Items.Add(direct);menu.Items.Add(prep);menu.Items.Add(login);
            menu.Opening+=(s,e)=>{login.Checked=Login.Enabled();};
            login.Click+=(s,e)=>{
                try{Login.Change();login.Checked=Login.Enabled();
                   Notice(login.Checked?"已启用登录时启动":"已关闭登录时启动，本次仍在运行");}
                catch{Notice("请在 Windows 启动文件夹检查 WeTypeBridge-Codex.lnk");}
            };
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出助手",null,(s,e)=>Application.ExitThread());
            icon.Icon=logo;icon.Text=Title+" · Ctrl+Alt+4";icon.ContextMenuStrip=menu;
            icon.DoubleClick+=(s,e)=>Help();icon.Visible=true;
            Log.Add("READY version=4.0 auto+manual");
            Thread w=new Thread(Worker);w.IsBackground=true;w.SetApartmentState(ApartmentState.MTA);w.Start();
            timer.Interval=60;timer.Tick+=(s,e)=>Tick();timer.Start();Tick();
        }
        void Notice(string s){note.Text=s;icon.BalloonTipTitle=Title;icon.BalloonTipText=s;icon.ShowBalloonTip(3800);}
        void Help(){
            string tail="";
            try{string[] lines=File.ReadAllLines(Log.FileName,System.Text.Encoding.UTF8);int n=Math.Min(7,lines.Length);tail=String.Join(Environment.NewLine,lines,lines.Length-n,n);}catch{}
            MessageBox.Show("原键左 Ctrl + 左 Alt + 1 仍由微信响应。助手看到语音启动时只在空聊天框补位。\n\n备用方式是短按 Ctrl + Alt + 主键盘 4 并全部松开，等微信浮窗出现后说话。两种方式均用左 Ctrl + 左 Alt + 1 结束。\n\n"+
            "助手不会接管原快捷键。如果微信没有自动启动，看到空格已选中后，亲自按原键即可开始。右键可选“只选中空格”。\n\n"+
            note.Text+"\n\n"+tail+"\n\n"+Log.FileName,Title);
        }
        void Unbind(){if(registered)Native.UnregisterHotKey(hot.Handle,KeyWindow.Id);registered=false;}
        void Tick(){
            if(closed)return;
            IntPtr hwnd=Native.GetForegroundWindow();
            int current=Native.Pid(hwnd);
            if(window!=hwnd||pid!=current){
                epoch++;Unbind();window=hwnd;pid=current;conflict=false;gate.Reset();chord.Reset();
                inApp=hwnd!=IntPtr.Zero&&Native.Codex(pid);
                timer.Interval=inApp?14:90;
                if(inApp){
                    registered=Native.RegisterHotKey(hot.Handle,KeyWindow.Id,0x4003u,0x34u);
                    if(!registered){conflict=true;Notice("Ctrl + Alt + 4 已被占用，请检查快捷键冲突");Log.Add("CONFLICT");}
                    if(!warming&&(cached==null||cached.Window!=hwnd||cached.Pid!=current)){
                        warming=true;Warm(hwnd,current);
                    }
                }
            }
            var job=pending;
            if(job!=null&&completion!=null){
                string msg=completion;completion=null;pending=null;
                if(msg.StartsWith("!")&&source==Signal.None)Notice(msg.Substring(1));else note.Text=msg.TrimStart('!');
                icon.Text=Title+" · "+note.Text;
            }else if(job!=null&&job.Time>3250&&job.Time<3380){
                Log.Add("TIMEOUT stage="+job.stage);
                Notice("未完成，右键可选简易模式。请先确认空框。");
            }
            if(!inApp||!automatic.Checked||window!=Native.GetForegroundWindow())return;
            var v=voice.Sample(time.ElapsedMilliseconds);
            if(window!=Native.GetForegroundWindow())return;
            var why=gate.Check(chord.Step(Native.Mask()),v,time.ElapsedMilliseconds);
            if(why==Signal.None||pending!=null||time.ElapsedMilliseconds-lastPress<1900)return;
            int version=epoch;
            source=why;live=v.Active;only=false;bypass=false;
            pending=new Port(window,pid,()=>!closed&&epoch==version,cached,false,true);
            signal.Set();
        }
        void Warm(IntPtr hwnd,int app){
            Thread w=new Thread(new ThreadStart(delegate{
                var sw=Stopwatch.StartNew();
                try{
                    var ed=Editor.Lookup(hwnd,app);
                    if(!closed&&ed!=null)cached=ed;
                    Log.Add("EDITOR ready="+(ed!=null)+" elapsedMs="+sw.ElapsedMilliseconds);
                }catch(Exception ex){Log.Add("EDITOR error="+ex.GetType().Name);}
                finally{warming=false;}
            }));
            w.IsBackground=true;w.SetApartmentState(ApartmentState.MTA);w.Start();
        }
        void OnKey(){
            if(closed||conflict||!registered||pending!=null||time.ElapsedMilliseconds-lastPress<700)return;
            if(Native.GetForegroundWindow()!=window||Native.Pid(window)!=pid||!Native.Codex(pid))return;
            lastPress=time.ElapsedMilliseconds;
            int version=epoch;
            source=Signal.None;only=prep.Checked;bypass=direct.Checked;
            pending=new Port(window,pid,()=>!closed&&version==epoch,cached,bypass,false);
            signal.Set();
        }
        void Worker(){
            while(true){
                signal.WaitOne();
                if(closed)return;
                Port job=pending;
                if(job==null)continue;
                bool auto=source!=Signal.None;
                Log.Add("BEGIN "+(auto?source.ToString():"hotkey4")+" cached="+(job.editor!=null)+" direct="+bypass+" prepareOnly="+only);
                Outcome outcome;
                string err="";
                try{outcome=auto?Macro.Auto(job,live):Macro.Run(job,bypass,only);}
                catch(Exception e){outcome=Outcome.NotEditor;err=" error="+e.GetType().Name;}
                if(!bypass)cached=outcome==Outcome.NotEditor?null:job.editor;
                Log.Add("result="+outcome+" stage="+job.stage+" elapsedMs="+job.Time+" sent="+job.sent+err);
                switch(outcome){
                    case Outcome.Forwarded:completion="已触发语音键 · 原键结束";break;
                    case Outcome.Prepared:completion=auto?"已发出补位动作":"已发出选中动作 · 请按原键";break;
                    case Outcome.Ignored:completion="已有输入或焦点改变 · 已跳过";break;
                    case Outcome.Unavailable:completion="!请先启动微信输入法";break;
                    case Outcome.NotEditor:completion="!未确认聊天框，请点进空框或右键选择简易模式";break;
                    case Outcome.Held:completion="!请短按并松开所有组合键";break;
                    default:completion="!未完成，请检查焦点和空格。可试简易模式";break;
                }
            }
        }
        public void Dispose(){
            closed=true;epoch++;signal.Set();timer.Stop();Unbind();icon.Visible=false;
            voice.Dispose();icon.Dispose();menu.Dispose();timer.Dispose();hot.Dispose();logo.Dispose();
            Log.Add("EXIT");
        }
    }
}
