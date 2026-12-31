// Fake input and editor state, isolated named synchronization objects and in-memory preferences.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
namespace WeTypeBridge {
    sealed class Mock:IPort {
        internal bool focused=true,voice=true,released=true,refuse;
        internal Queue<Shot> sequence=new Queue<Shot>();
        internal List<ActionKey> sent=new List<ActionKey>();
        internal Mock(params Shot[] reads){foreach(Shot s in reads)sequence.Enqueue(s);}
        public bool Active(){return focused;}
        public bool VoiceReady(){return voice;}
        public bool Released(){return released;}
        public Shot Inspect(){return sequence.Count>0?sequence.Dequeue():null;}
        public bool Send(ActionKey k){if(refuse)return false;sent.Add(k);return true;}
        public void Pause(int ms){}
    }
    class Checks {
        static int n;
        static readonly Shot blank=At(Content.Empty),other=At(Content.Other),space=At(Content.Space),
            selected=At(Content.Space,true),changed=At(Content.Space,false,19),highlight=At(Content.Other,true);
        static Shot At(Content c,bool selection=false,int id=8){
            return new Shot{Id=new int[]{42,id},Value=c,Selected=selection};
        }
        static void Assert(bool ok,string title){
            if(!ok)throw new Exception("FAILED "+title);
            Console.WriteLine("OK "+(++n)+" "+title);
        }
        static void Keys(ActionKey a,string names){
            var keys=Native.Make(a);
            List<string> parts=new List<string>();
            HashSet<ushort> down=new HashSet<ushort>();
            foreach(Native.INPUT i in keys){
                var k=i.data.k;
                bool up=(k.flags&2)!=0;
                if(i.type!=1||k.scan==0||k.vk==0x08||k.vk==0x2E||k.vk==0x0D||!(up?down.Remove(k.vk):down.Add(k.vk)))
                    throw new Exception("Invalid key event");
                if(k.vk==0x25&&(k.flags&1)==0)throw new Exception("Left arrow missing extended flag");
                parts.Add(k.vk.ToString("X2")+(up?"-":"+"));
            }
            Assert(String.Join(" ",parts)==names&&down.Count==0,a+" has balanced down/up events");
        }
        static void Case(string label,Mock mock,Outcome expected,string expectedKeys="",bool manual=false,bool only=false){
            Outcome actual=Macro.Run(mock,manual,only);
            Assert(actual==expected && String.Join(",",mock.sent)==expectedKeys,label);
        }
        static void Main(){
            var g=new Gate();
            var idle=new Voice(100,150);
            var on=new Voice(200,0);
            Assert(!new Voice(0,0).Known&&!idle.Active&&on.Active,"Windows usage-state classification");
            Assert(g.Check(false,on,0)==Signal.None,"do not act on an already-running session");
            Assert(g.Check(true,on,3000)==Signal.None,"stop key ignored while microphone active");
            Assert(g.Check(false,idle,3200)==Signal.None,"idle transition ignored");
            Assert(g.Check(false,new Voice(400,0),4200)==Signal.VoiceStart,"fresh voice signal without hotkey");
            Assert(g.Check(true,new Voice(400,0),4240)==Signal.None,"deduplicate physical key");
            Assert(g.Check(false,new Voice(400,0),15800)==Signal.None,"long active session");
            g.Reset();
            Assert(g.Check(false,idle,0)==Signal.None&&g.Check(true,idle,100)==Signal.Combo,"combo while idle");
            Assert(g.Check(false,on,210)==Signal.None,"deduplicate Windows signal");
            g.Reset();
            Assert(g.Check(true,default(Voice),2300)==Signal.Combo,"fallback on missing registry");
            Assert(g.Check(false,on,2400)==Signal.None,"no duplicate after observer recovery");
            Assert(Rules.Composer("随心输入","ProseMirror",""),"home composer");
            Assert(Rules.Composer("和 Codex 一起工作","ProseMirror",""),"observed local composer");
            var c=new Chord();
            Assert(!c.Step(7),"switching in while chord is held");
            Assert(!c.Step(0)&&!c.Step(1)&&!c.Step(3)&&c.Step(7),"first physical chord");
            Assert(!c.Step(7)&&!c.Step(3)&&!c.Step(7),"auto repeat ignored");
            Assert(!c.Step(0)&&!c.Step(2)&&c.Step(7),"second physical chord");
            Assert(!c.Step(0)&&!c.Step(15)&&!c.Step(7),"extra modifiers disarm");
            c.Reset();Assert(!c.Step(3)&&!c.Step(7),"activation cannot complete stale chord");
            string p=@"D:\WindowsApps\OpenAI.Codex_26.1218.14179.0_x64__2p2nqsd0c76g0\app\ChatGPT.exe";
            Assert(Rules.CodexPath(p),"desktop package");
            Assert(!Rules.CodexPath(p.Replace("OpenAI.Codex","OpenAI.ChatGPT")),"unrelated package");
            Assert(!Rules.CodexPath(p.Replace("ChatGPT.exe","Codex.exe")),"CLI excluded");
            Assert(!Rules.CodexPath(@"C:\Other\ChatGPT.exe"),"unpackaged application");
            Assert(Rules.Composer("提出后续变更要求","",""),"localized follow-up");
            Assert(Rules.Composer("向 Codex 下达任意指令\u200b","ProseMirror",""),"zero width label marker");
            Assert(Rules.Composer("要求提供后续变更或 @ 提及智能体","ProseMirror",""),"agent label");
            Assert(Rules.Composer("Ask for follow-up changes","ProseMirror",""),"English label");
            Assert(!Rules.Composer("搜索","ProseMirror",""),"search field");
            Assert(!Rules.Composer("","ProseMirror",""),"unknown rich text editor");
            Assert(!Rules.Composer("提出后续变更要求","xterm-input",""),"terminal");
            Assert(!Rules.Composer("提出后续变更要求","cm-content",""),"code editor");
            Assert(Rules.Classify("")==Content.Empty&&Rules.Classify("\n")==Content.Empty&&Rules.Classify("\r\n")==Content.Empty,"empty renderer variants");
            Assert(Rules.Classify(" ")==Content.Space&&Rules.Classify(" \r\n")==Content.Space,"space is never empty");
            Assert(Rules.Classify("\n\n")==Content.Other&&Rules.Classify("　")==Content.Other&&Rules.Classify("\t")==Content.Other,"preserve user whitespace");
            Assert(Rules.Classify(null)==Content.Unknown,"missing text");
            Assert(Rules.Composer("和 Codex 一起工作","ProseMirror",""),"actual composer");
            const string full="Space,SelectSpace,WeType",pair="Space,SelectSpace";
            Case("explicit launch",new Mock(blank,space),Outcome.Forwarded,full);
            Case("manual macro",new Mock(),Outcome.Forwarded,full,true);
            Case("manual preparation",new Mock(),Outcome.Prepared,pair,true,true);
            Case("outside codex",new Mock(){focused=false},Outcome.Ignored);
            Case("outside codex manual",new Mock(){focused=false},Outcome.Ignored,"",true);
            Case("changed frame",new Mock(blank,changed),Outcome.Changed,"Space");
            Case("existing text",new Mock(other),Outcome.Forwarded,"WeType");
            Case("selection protected",new Mock(highlight),Outcome.NotEditor);
            Case("selected space",new Mock(selected),Outcome.NotEditor);
            Case("no focus",new Mock(),Outcome.NotEditor);
            Case("wrong inserted character",new Mock(blank,other),Outcome.Changed,"Space");
            Case("delayed update",new Mock(blank,blank,space),Outcome.Forwarded,full);
            Case("missing WeType",new Mock(){voice=false},Outcome.Unavailable);
            Case("refused send",new Mock(blank){refuse=true},Outcome.NotSent);
            Case("held",new Mock(){released=false},Outcome.Held);
            Case("only prepare",new Mock(blank,space),Outcome.Prepared,pair,false,true);
            Case("only prepare if nonempty",new Mock(other),Outcome.Ignored,"",false,true);
            var auto=new Mock(blank,blank);
            Assert(Macro.Auto(auto,true)==Outcome.Prepared&&String.Join(",",auto.sent)=="Prime","observer does not issue another dictation shortcut");
            Assert(Macro.Auto(new Mock(other),true)==Outcome.Ignored,"existing draft is left alone");
            Assert(Macro.Auto(new Mock(blank,changed),true)==Outcome.Changed,"different editor rejected");
            Assert(Macro.Auto(new Mock(blank,other),true)==Outcome.Changed,"transcript arrived during release");
            Assert(Macro.Auto(new Mock(blank,blank){voice=false},false)==Outcome.Unavailable,"no voice software");
            Assert(Macro.Auto(new Mock(blank,blank){focused=false},true)==Outcome.Ignored,"other program");
            Keys(ActionKey.Prime,"20+ 20- A0+ 25+ 25- A0-");
            Assert(Marshal.SizeOf(typeof(Native.INPUT))==40,"x64 INPUT size");
            Keys(ActionKey.Space,"20+ 20-");
            Keys(ActionKey.SelectSpace,"A0+ 25+ 25- A0-");
            Keys(ActionKey.WeType,"A2+ A4+ 31+ 31- A4- A2-");
            CheckSession();
            CheckPreferences();
            Console.WriteLine("PASS "+n+" checks, no desktop interaction");
        }
        static void CheckSession(){
            string[] manual=new string[0],login=new[]{"--background"};
            Assert(!Session.IsBackground(manual),"manual launch opens settings");
            Assert(Session.IsBackground(login)&&Session.IsBackground(new[]{"--BACKGROUND"}),"background flag");
            Assert(!Session.IsBackground(new[]{"--background","extra"})&&!Session.IsBackground(new[]{"--unknown"}),"reject other argument lists");
            string name=@"Local\WeTypeBridge_Test_"+Guid.NewGuid().ToString("N");
            using(var primary=new Session(name,login)){
                Assert(primary.First&&primary.Background&&!primary.Legacy&&!primary.ShowRequested(),"silent first login");
                using(var duplicate=new Session(name,login)){
                    Assert(!duplicate.First&&!duplicate.Legacy&&!primary.ShowRequested(),"duplicate login stays silent");
                }
                using(var second=new Session(name,manual)){
                    Assert(!second.First&&!second.Legacy&&!second.ShowRequested(),"secondary launch cannot consume request");
                }
                Assert(primary.ShowRequested()&&!primary.ShowRequested(),"manual launch signals running instance once");
                using(var third=new Session(name,manual)){
                    Assert(primary.ShowRequested()&&!primary.ShowRequested(),"settings can be reopened again");
                }
            }
            using(var manualFirst=new Session(name,manual)){
                Assert(manualFirst.First&&!manualFirst.Background&&manualFirst.ShowRequested()&&!manualFirst.ShowRequested(),"manual first instance after clean exit");
            }
            // Older versions only held the mutex. Never touch the production instance name.
            using(var old=new System.Threading.Mutex(true,name)){
                try{
                    using(var newcomer=new Session(name,manual)){
                        Assert(!newcomer.First&&newcomer.Legacy&&!newcomer.ShowRequested(),"detect mutex-only legacy version");
                    }
                }finally{old.ReleaseMutex();}
            }
        }
        static void CheckPreferences(){
            foreach(bool automatic in new[]{true,false})foreach(bool prepare in new[]{true,false}){
                string[] values=Preferences.Encode(automatic,prepare);
                Assert(Preferences.Read(values,"automatic",!automatic)==automatic&&
                       Preferences.Read(values,"prepareOnly",!prepare)==prepare,
                       "round trip automatic="+automatic+", prepareOnly="+prepare);
            }
            Assert(Preferences.Read(new string[0],"automatic",true),"missing preference uses default");
            Assert(!Preferences.Read(new[]{"prepareOnlyExtra=True","prepareOnly=invalid"},"prepareOnly",false),"invalid preference uses default");
            const string exe=@"C:\Test Folder\WeTypeBridge.exe";
            Assert(Preferences.OwnsShortcut(exe,"",exe)&&Preferences.OwnsShortcut(exe,null,exe),"recognize legacy shortcut");
            Assert(Preferences.OwnsShortcut(exe.ToLowerInvariant(),"--BACKGROUND",exe),"recognize background shortcut");
            Assert(!Preferences.OwnsShortcut(exe,"--background extra",exe),"preserve custom shortcut arguments");
            Assert(!Preferences.OwnsShortcut(@"C:\Other\WeTypeBridge.exe","--background",exe),"preserve shortcut to another executable");
        }
    }
}
