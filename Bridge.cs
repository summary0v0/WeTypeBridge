using System;
using System.IO;
using System.Diagnostics;
using System.Windows.Forms;
using System.Reflection;
using System.Threading;

[assembly: AssemblyTitle("微信语音空格助手 4.1")]
[assembly: AssemblyDescription("仅在 Codex 空聊天框使用微信输入法原快捷键")]
[assembly: AssemblyVersion("4.1.0.0")]

namespace WeTypeBridge {
    internal static class Program {
        [STAThread] static void Main(string[] args){
            using(var session=new Session(Session.Instance,args)){
                if(!session.First){
                    if(!session.Background && session.Legacy)
                        MessageBox.Show("旧版助手正在运行。请先在托盘中退出旧版，再打开设置。","WeTypeBridge");
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using(var bridge=new Bridge(session)){Application.Run();}
            }
        }
    }
    internal static class Login {
        internal static readonly string Folder=Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        internal static readonly string Link=Path.Combine(Folder,"WeTypeBridge-Codex.lnk");
        internal static bool Enabled(){return Access(null);}
        internal static void Change(bool enable){Access(enable);}
        static bool Access(bool? enable){
            if(String.IsNullOrEmpty(Folder)||!Directory.Exists(Folder))throw new IOException();
            bool exists=File.Exists(Link);
            if(!exists&&enable!=true)return false;
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic shortcut=shell.CreateShortcut(Link);
            if(exists&&!Preferences.OwnsShortcut((string)shortcut.TargetPath,(string)shortcut.Arguments,Application.ExecutablePath))
                throw new InvalidOperationException();
            if(!enable.HasValue)return exists&&String.Equals((string)shortcut.Arguments,Session.BackgroundArg,StringComparison.OrdinalIgnoreCase);
            if(enable.Value){
                shortcut.TargetPath=Application.ExecutablePath;
                shortcut.Arguments=Session.BackgroundArg;
                shortcut.WorkingDirectory=Path.GetDirectoryName(Application.ExecutablePath);
                shortcut.Description="微信语音空格助手 · 仅适配 Codex 空聊天框";
                shortcut.Save();
            }else if(exists){
                File.Delete(Link);
            }
            return enable.Value;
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
        internal void Reset(){Dispose();retry=0;}
        public void Dispose(){if(key!=null)key.Dispose();key=null;}
    }
    internal sealed class Bridge : IDisposable {
        readonly Session session;
        readonly KeyWindow hot=new KeyWindow();
        readonly string preferences=Path.Combine(Log.Folder,"settings.ini");
        SettingsWindow settings;
        internal bool Paused {get;private set;}
        internal bool Automatic {get;private set;}
        internal bool PrepareOnly {get;private set;}
        internal bool Direct {get;set;}
        internal string Status {get;private set;}
        readonly Gate gate=new Gate();
        readonly VoiceStatus voice=new VoiceStatus();
        readonly Chord chord=new Chord();
        volatile Signal source;
        volatile bool live;
        bool inApp;
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();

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
        internal Bridge(Session appSession){
            session=appSession;
            hot.Pressed=OnKey;
            Status="已就绪";
            string[] saved=new string[0];
            try{if(File.Exists(preferences))saved=File.ReadAllLines(preferences);}
            catch(IOException){}catch(UnauthorizedAccessException){}
            Automatic=Preferences.Read(saved,"automatic",true);
            PrepareOnly=Preferences.Read(saved,"prepareOnly",false);
            Log.Add("READY version=4.1 mode="+(session.Background?"background":"settings"));
            Thread w=new Thread(Worker);w.IsBackground=true;w.SetApartmentState(ApartmentState.MTA);w.Start();
            timer.Interval=60;timer.Tick+=(s,e)=>Tick();timer.Start();
        }
        internal void SetOptions(bool automatic,bool prepareOnly){
            Automatic=automatic;PrepareOnly=prepareOnly;
            epoch++;chord.Reset();gate.Reset();
            try{
                Directory.CreateDirectory(Log.Folder);
                File.WriteAllLines(preferences, Preferences.Encode(Automatic,PrepareOnly));
                Notice("设置已保存");
            }catch(IOException){Notice("无法保存，仅本次生效");}
            catch(UnauthorizedAccessException){Notice("无法保存，仅本次生效");}
        }
        internal void SetPaused(bool value){
            epoch++;Unbind();gate.Reset();chord.Reset();voice.Reset();
            window=IntPtr.Zero;pid=0;cached=null;inApp=false;Paused=value;
            timer.Interval=90;
            Notice(value?"适配已暂停":"已恢复适配");
            Log.Add(value?"PAUSE":"RESUME");
        }
        void OpenSettings(){
            if(settings==null||settings.IsDisposed)settings=new SettingsWindow(this);
            if(!settings.Visible)settings.Show();
            if(settings.WindowState==FormWindowState.Minimized)settings.WindowState=FormWindowState.Normal;
            settings.Activate();
        }
        internal void Notice(string text){
            Status=text;
            if(settings!=null&&!settings.IsDisposed)settings.UpdateStatus();
        }
        void Unbind(){if(registered)Native.UnregisterHotKey(hot.Handle,KeyWindow.Id);registered=false;}
        void Tick(){
            if(closed)return;
            if(session.ShowRequested())OpenSettings();
            if(Paused)return;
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
                Notice(msg.TrimStart('!'));
            }else if(job!=null&&job.Time>3250&&job.Time<3380){
                Log.Add("TIMEOUT stage="+job.stage);
                Notice("未完成，可打开设置选择简易模式。请先确认空框。");
            }
            if(!inApp||!Automatic||window!=Native.GetForegroundWindow())return;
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
                    if(!closed&&!Paused&&ed!=null)cached=ed;
                    Log.Add("EDITOR ready="+(ed!=null)+" elapsedMs="+sw.ElapsedMilliseconds);
                }catch(Exception ex){Log.Add("EDITOR error="+ex.GetType().Name);}
                finally{warming=false;}
            }));
            w.IsBackground=true;w.SetApartmentState(ApartmentState.MTA);w.Start();
        }
        void OnKey(){
            if(closed||Paused||conflict||!registered||pending!=null||time.ElapsedMilliseconds-lastPress<700)return;
            if(Native.GetForegroundWindow()!=window||Native.Pid(window)!=pid||!Native.Codex(pid))return;
            lastPress=time.ElapsedMilliseconds;
            int version=epoch;
            source=Signal.None;only=PrepareOnly;bypass=Direct;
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
                    case Outcome.NotEditor:completion="!未确认聊天框，请点进空框或在设置中选择简易模式";break;
                    case Outcome.Held:completion="!请短按并松开所有组合键";break;
                    default:completion="!未完成，请检查焦点和空格。可试简易模式";break;
                }
            }
        }
        public void Dispose(){
            closed=true;epoch++;signal.Set();timer.Stop();Unbind();
            if(settings!=null&&!settings.IsDisposed)settings.Dispose();
            voice.Dispose();timer.Dispose();hot.Dispose();
            Log.Add("EXIT");
        }
    }
}
