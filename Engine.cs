// Windows 11 x64. Original shortcut observer plus explicit hotkey 4. No keyboard hook, audio or clipboard.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

namespace WeTypeBridge {
    internal enum Content { Unknown, Empty, Space, Other }
    internal enum ActionKey { Space, SelectSpace, WeType, Prime }
    internal enum Signal { None, Combo, VoiceStart }
    internal struct Voice {
        internal readonly bool Known,Active;
        internal readonly long Session;
        internal Voice(long start,long stop){
            Known=start>0&&stop>=0;
            Active=Known&&stop==0;
            Session=Active?start:0;
        }
    }
    internal sealed class Gate {
        bool initialized;
        Voice previous;
        long last=-9999;
        internal void Reset(){initialized=false;previous=default(Voice);last=-9999;}
        internal Signal Check(bool pressed, Voice now, long elapsed) {
            bool began=initialized&&previous.Known&&now.Active&&previous.Session!=now.Session;
            bool ended=initialized&&previous.Active&&now.Known&&!now.Active;
            if(now.Known){previous=now;initialized=true;}
            if(ended||elapsed-last<1300)return Signal.None;
            if(began){last=elapsed;return Signal.VoiceStart;}
            if(pressed&&!now.Active){last=elapsed;return Signal.Combo;}
            return Signal.None;
        }
    }
    internal sealed class Chord {
        bool armed;
        internal void Reset(){armed=false;}
        // Bits 1,2,4 are left Ctrl, left Alt and main-keyboard 1. Bit 8 disqualifies extra modifiers.
        internal bool Step(int mask) {
            if(mask==0){armed=true;return false;}
            if((mask&8)!=0){armed=false;return false;}
            if(!armed || mask!=7)return false;
            armed=false;return true;
        }
    }
    internal sealed class Shot {
        internal int[] Id;
        internal Content Value;
        internal bool Selected;
        internal bool Blank { get { return Value==Content.Empty&&!Selected; } }
    }
    internal static class Rules {
        internal static bool CodexPath(string exe) {
            if(String.IsNullOrEmpty(exe))return false;
            string app=Path.GetDirectoryName(exe);
            if(app==null || !String.Equals(Path.GetFileName(exe),"ChatGPT.exe",StringComparison.OrdinalIgnoreCase)
                || !String.Equals(Path.GetFileName(app),"app",StringComparison.OrdinalIgnoreCase))return false;
            string pkg=Path.GetDirectoryName(app);
            if(String.IsNullOrEmpty(pkg))return false;
            string name=Path.GetFileName(pkg);
            return String.Equals(Path.GetFileName(Path.GetDirectoryName(pkg)),"WindowsApps",StringComparison.OrdinalIgnoreCase)
                &&name.StartsWith("OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)
                &&name.EndsWith("__2p2nqsd0c76g0",StringComparison.OrdinalIgnoreCase);
        }
        // Restrict the match to chat-specific labels. A generic ProseMirror class alone is insufficient.
        internal static bool Composer(string name,string cls,string id) {
            name=(name??"").Replace("\u200B","").Trim();
            cls=cls??"";
            if(cls.IndexOf("xterm",StringComparison.OrdinalIgnoreCase)>=0 ||
               cls.IndexOf("cm-content",StringComparison.OrdinalIgnoreCase)>=0)return false;
            switch(name) {
                case "提出后续变更要求":case "要求提供后续变更或 @ 提及智能体":
                case "随心输入":case "Do anything":case "处理中…":case "Working…":
                case "描述你的任务以生成套餐…":case "描述你的目标，并设定可衡量的预期成果，以取得最佳效果":
                case "向 Codex 下达任意指令":case "和 Codex 一起工作":case "使用 ChatGPT 工作":
                case "可向 Codex 询问任何问题。输入 @ 使用插件或提及文件":
                case "可向 ChatGPT 询问任何问题。输入 @ 使用插件或提及文件":
                case "询问 ChatGPT":case "发送消息以唤醒 Codex":case "发送消息以唤醒 ChatGPT":
                case "Ask for follow-up changes":case "Ask for follow-up changes or @mention agents":
                case "Ask for follow-up changes or @ mention agents":case "Ask Codex to do anything":
                case "Work with Codex":case "Work with ChatGPT":case "Ask ChatGPT":
                case "Ask Codex anything. Type @ for plugins or to mention files":
                case "Ask ChatGPT anything. Type @ for plugins or to mention files":
                    return true;
            }
            return name.Length==0 && cls.IndexOf("ProseMirror",StringComparison.OrdinalIgnoreCase)>=0
                &&(id=="prompt-textarea"||id=="composer-input");
        }
        internal static Content Classify(string s) {
            if(s==null)return Content.Unknown;
            if(s==""||s=="\n"||s=="\r"||s=="\r\n")return Content.Empty;
            if(s==" "||s==" \n"||s==" \r"||s==" \r\n")return Content.Space;
            return Content.Other;
        }
        internal static bool Same(Shot a,Shot b) {
            if(a==null||b==null||a.Id==null||b.Id==null||a.Id.Length==0||a.Id.Length!=b.Id.Length)return false;
            for(int i=0;i<a.Id.Length;i++)if(a.Id[i]!=b.Id[i])return false;
            return true;
        }
    }
    internal static class Native {
        [DllImport("user32.dll")]internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]internal static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
        [DllImport("user32.dll")]internal static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")]internal static extern bool RegisterHotKey(IntPtr hwnd,int id,uint flags,uint key);
        [DllImport("user32.dll")]internal static extern bool UnregisterHotKey(IntPtr hwnd,int id);
        [DllImport("user32.dll")]internal static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll",SetLastError=true)]static extern uint SendInput(uint count,INPUT[] keys,int size);
        [StructLayout(LayoutKind.Sequential)]internal struct INPUT {internal uint type;internal UNION data;}
        [StructLayout(LayoutKind.Explicit)]internal struct UNION {
            [FieldOffset(0)]internal KBD k;
            [FieldOffset(0)]internal MOUSE m; // Ensures native INPUT size. No mouse packets are sent.
        }
        [StructLayout(LayoutKind.Sequential)]internal struct KBD {
            internal ushort vk,scan; internal uint flags,time; internal UIntPtr extra;
        }
        [StructLayout(LayoutKind.Sequential)]internal struct MOUSE {
            internal int x,y;internal uint data,flags,time;internal UIntPtr extra;
        }
        static bool Down(int key){return GetAsyncKeyState(key)<0;}
        internal static int Mask() {
            int mask=(Down(0xA2)?1:0)|(Down(0xA4)?2:0);
            if(mask==0)return 0;
            if(mask==3 && Down(0x31))mask|=4;
            if(ExtraModifiers())mask|=8;
            return mask;
        }
        static bool ExtraModifiers(){return Down(0x10)||Down(0x5B)||Down(0x5C)||Down(0xA3)||Down(0xA5);}
        static INPUT Key(ushort vk,ushort scan,bool up,bool ext) {
            INPUT i=new INPUT();
            i.type=1;i.data.k.vk=vk;i.data.k.scan=scan;i.data.k.flags=(up?2u:0u)|(ext?1u:0u);return i;
        }
        internal static INPUT[] Make(ActionKey key) {
            const ushort space=0x20,left=0x25,shift=0xA0,ctrl=0xA2,alt=0xA4,one=0x31;
            if(key==ActionKey.Prime){
                var combo=new INPUT[6];
                Make(ActionKey.Space).CopyTo(combo,0);Make(ActionKey.SelectSpace).CopyTo(combo,2);
                return combo;
            }
            if(key==ActionKey.Space)return new INPUT[]{Key(space,0x39,false,false),Key(space,0x39,true,false)};
            if(key==ActionKey.SelectSpace)return new INPUT[]{Key(shift,0x2A,false,false),Key(left,0x4B,false,true),
                                                            Key(left,0x4B,true,true),Key(shift,0x2A,true,false)};
            if(key!=ActionKey.WeType)throw new ArgumentException();
            return new INPUT[]{Key(ctrl,0x1D,false,false),Key(alt,0x38,false,false),Key(one,0x02,false,false),
                              Key(one,0x02,true,false),Key(alt,0x38,true,false),Key(ctrl,0x1D,true,false)};
        }
        internal static bool Send(ActionKey k) {
            INPUT[] keys=Make(k);
            int size=Marshal.SizeOf(typeof(INPUT));
            uint count=SendInput((uint)keys.Length,keys,size);
            if(count==keys.Length)return true;
            if(count>0 && count<keys.Length) {
                if(k==ActionKey.Prime){
                    if(count==2)return false;
                    if(count==1)keys=Make(ActionKey.Space);
                    else{keys=Make(ActionKey.SelectSpace);count-=2;}
                }
                // Only finish key-up events of an interrupted synthetic sequence.
                int held=Math.Min((int)count,keys.Length-(int)count);
                INPUT[] release=new INPUT[held];
                Array.Copy(keys,keys.Length-held,release,0,held);
                SendInput((uint)held,release,size);
            }
            return false;
        }
        internal static int Pid(IntPtr hwnd){int pid;GetWindowThreadProcessId(hwnd,out pid);return pid;}
        internal static bool Codex(int pid) {
            if(pid<=0)return false;
            try{using(Process p=Process.GetProcessById(pid)){
                return String.Equals(p.ProcessName,"ChatGPT",StringComparison.OrdinalIgnoreCase)&&Rules.CodexPath(p.MainModule.FileName);
            }}catch{return false;}
        }
    }
    internal sealed class Editor {
        internal AutomationElement Field;
        internal ValuePattern Text;
        internal int[] Id;
        internal IntPtr Window;
        internal int Pid;
        internal static Editor Load(AutomationElement e,IntPtr hwnd,int pid){
            if(e==null)return null;
            var info=e.Current;
            if(info.ProcessId!=pid || info.ControlType!=ControlType.Edit||info.IsPassword||info.IsOffscreen||!info.IsEnabled)return null;
            if(!Rules.Composer(info.Name,info.ClassName,info.AutomationId))return null;
            object val;
            if(!e.TryGetCurrentPattern(ValuePattern.Pattern,out val))return null;
            var text=(ValuePattern)val;
            if(text.Current.IsReadOnly)return null;
            return new Editor{Field=e,Text=text,Id=e.GetRuntimeId(),Window=hwnd,Pid=pid};
        }
        internal static Editor Lookup(IntPtr hwnd,int pid){
            if(hwnd==IntPtr.Zero||Native.GetForegroundWindow()!=hwnd||Native.Pid(hwnd)!=pid)return null;
            var root=AutomationElement.FromHandle(hwnd);
            var filter=new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Edit);
            var list=root.FindAll(TreeScope.Descendants,filter);
            Editor candidate=null;
            foreach(AutomationElement e in list){
                if(Native.GetForegroundWindow()!=hwnd)return null;
                var ed=Load(e,hwnd,pid);
                if(ed!=null){
                    if(e.Current.HasKeyboardFocus)return ed;
                    if(candidate==null)candidate=ed;
                }
            }
            return candidate;
        }
    }
    internal enum Outcome { Ignored, Unavailable, Held, NotEditor, Changed, NotSent, Forwarded, Prepared }
    internal interface IPort {
        bool Active();
        bool VoiceReady();
        bool Released();
        Shot Inspect();
        bool Send(ActionKey action);
        void Pause(int ms);
    }
    internal static class Macro {
        internal static Outcome Auto(IPort p,bool live){
            if(!p.Active())return Outcome.Ignored;
            if(!live&&!p.VoiceReady())return Outcome.Unavailable;
            var before=p.Inspect();
            if(before==null)return Outcome.NotEditor;
            if(!before.Blank)return Outcome.Ignored;
            if(!p.Released()||!p.Active())return Outcome.Held;
            var after=p.Inspect();
            if(!Rules.Same(before,after)||!after.Blank||!p.Active())return Outcome.Changed;
            return p.Send(ActionKey.Prime)?Outcome.Prepared:Outcome.NotSent;
        }
        internal static Outcome Run(IPort p,bool direct,bool prepareOnly){
            if(!p.Active())return Outcome.Ignored;
            if(!prepareOnly&&!p.VoiceReady())return Outcome.Unavailable;
            if(!p.Released())return Outcome.Held;
            if(!p.Active())return Outcome.Ignored;
            Shot first=null;
            if(!direct){
                first=p.Inspect();
                if(first==null||!Rules.Same(first,first)||first.Value==Content.Unknown||first.Selected)return Outcome.NotEditor;
                if(!p.Active())return Outcome.Changed;
                if(!first.Blank){
                    if(prepareOnly)return Outcome.Ignored;
                    return p.Send(ActionKey.WeType)?Outcome.Forwarded:Outcome.NotSent;
                }
            }
            if(!p.Active()||!p.Send(ActionKey.Space))return Outcome.NotSent;
            p.Pause(42);
            if(!p.Active())return Outcome.Changed;
            if(!direct){
                Shot after=p.Inspect();
                for(int retry=0;retry<5&&Rules.Same(first,after)&&after.Blank&&p.Active();retry++){
                    p.Pause(28);after=p.Inspect();
                }
                if(!Rules.Same(first,after)||after.Value!=Content.Space||after.Selected)return Outcome.Changed;
            }
            if(!p.Active()||!p.Send(ActionKey.SelectSpace))return Outcome.NotSent;
            p.Pause(105);
            if(!p.Active())return Outcome.Changed;
            if(prepareOnly)return Outcome.Prepared;
            return p.Send(ActionKey.WeType)?Outcome.Forwarded:Outcome.NotSent;
        }
    }
    internal sealed class Port:IPort {
        readonly IntPtr hwnd;
        readonly int pid;
        readonly Func<bool> valid;
        readonly Stopwatch time=Stopwatch.StartNew();
        readonly bool direct;
        internal Editor editor;
        internal volatile string stage="begin";
        internal string sent="";
        internal long Time {get{return time.ElapsedMilliseconds;}}
        readonly bool auto;
        internal Port(IntPtr w,int p,Func<bool> current,Editor previous,bool skipChecks,bool automatic){
            hwnd=w;pid=p;valid=current;editor=previous;direct=skipChecks;auto=automatic;
        }
        public bool Active(){
            return Time<(auto?850:3000)&&valid()&&hwnd!=IntPtr.Zero&&Native.GetForegroundWindow()==hwnd&&Native.Pid(hwnd)==pid;
        }
        public bool VoiceReady(){
            stage="WeType";
            Process[] ps=Process.GetProcessesByName("wetype_server");
            try{return ps.Length!=0;}finally{foreach(Process p in ps)p.Dispose();}
        }
        static bool Held(){
            foreach(int key in new[]{0x11,0x12,0x34,0x10,0x5B,0x5C,0x31,0x20,0x25})
                if(Native.GetAsyncKeyState(key)<0)return true;
            return false;
        }
        public bool Released(){
            stage="release";
            while(Held()){
                if(!Active()||Time>=1800)return false;
                Thread.Sleep(10);
            }
            Thread.Sleep(auto?8:28);
            return !Held();
        }
        public void Pause(int ms){Thread.Sleep(ms);}
        public Shot Inspect(){
            if(!Active())return null;
            stage="focus";
            bool found=false;
            if(editor!=null&&editor.Window==hwnd&&editor.Pid==pid){
                try{found=editor.Field.Current.HasKeyboardFocus;}catch(ElementNotAvailableException){}
            }
            if(!found){
                stage="lookup";editor=Editor.Lookup(hwnd,pid);
                if(editor==null||!editor.Field.Current.HasKeyboardFocus)return null;
            }
            stage="value";
            Content content=Rules.Classify(editor.Text.Current.Value);
            Shot sample=new Shot{Id=editor.Id,Value=content,Selected=false};
            stage="value-"+content;
            return Active()?sample:null;
        }
        public bool Send(ActionKey k){
            stage="check-"+k;
            if(!direct&&(editor==null||!editor.Field.Current.HasKeyboardFocus))return false;
            if(Held()||!Active())return false;
            stage="send-"+k;
            bool ok=Native.Send(k);
            if(ok)sent+=k+"@"+Time+" ";
            return ok;
        }
    }
}
