using System;using System.Collections.Generic;using System.Diagnostics;using System.Linq;using System.Text;using System.Threading;using System.Windows.Forms;
namespace GreekFix{ static class Tests{
 // keys δίνονται ως US πληκτρολόγιο
 static List<Key> K(string s){var r=new List<Key>();foreach(char c in s){bool up=char.IsUpper(c);
  if(char.IsLetter(c))r.Add(new Key{Vk=char.ToUpper(c),Shift=up,Upper=up});
  else if(c==';'||c==':')r.Add(new Key{Vk=0xBA,Shift=c==':'});
  else r.Add(new Key{Vk=1,Other=c});}return r;}
 static int bad,Gap=30;static bool Off;
 static string Phrase(Detector d,string keys,bool greek){ d.ResetRun();string screen="";
  foreach(var w in keys.Split(' ')){var k=K(w);var f=d.Word(k,greek);string t=Keys2.Text(k,greek);
   if(f!=null){string all=screen+t; if(!all.EndsWith(f.Old))throw new Exception("old mismatch "+all+"|"+f.Old);
    screen=all.Substring(0,all.Length-f.Old.Length)+f.New;greek=f.ToGreek;} else screen+=t; screen+=" ";}
  return screen.TrimEnd();}
 static void T(Detector d,string keys,bool greek,string want){var sw=Stopwatch.StartNew();string got=Phrase(d,keys,greek);
  bool ok=got==want;if(!ok)bad++;Console.WriteLine((ok?"ok   ":"FAIL ")+(greek?"EL ":"EN ")+keys+" => "+got+(ok?"":"   [want "+want+"]")+"  "+sw.ElapsedMilliseconds+"ms");}
 static void Check(string name,bool ok){if(!ok)bad++;Console.WriteLine((ok?"ok   ":"FAIL ")+name);}
 static void Press(int vk,bool shift){var a=new List<N.INPUT>();Action<int,uint> p=(v,f)=>{var i=new N.INPUT();i.type=1;i.ki.vk=(ushort)v;i.ki.flags=f;a.Add(i);};
  if(shift)p(0x10,0);p(vk,0);p(vk,2);if(shift)p(0x10,2);var th=new Thread(()=>N.SendInput((uint)a.Count,a.ToArray(),40));th.Start();while(th.IsAlive){Application.DoEvents();Thread.Sleep(1);}}
 static void Pump(int ms){var s=Stopwatch.StartNew();while(s.ElapsedMilliseconds<ms){Application.DoEvents();Thread.Sleep(2);}}
 [System.Runtime.InteropServices.DllImport("user32")] static extern bool SetForegroundWindow(IntPtr h);
 [System.Runtime.InteropServices.DllImport("user32",CharSet=System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder s,int n);
 [System.Runtime.InteropServices.DllImport("user32",CharSet=System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p,IntPtr a,string c,string t);
 static string Title(IntPtr h){var s=new StringBuilder(512);GetWindowText(h,s,512);return s.ToString();}
 // Γράφει μόνο σε παράθυρο που ο τίτλος του περιέχει το marker
 static int App(Detector d,string marker,string[] phrases){
  IntPtr w=IntPtr.Zero;var sw=Stopwatch.StartNew();
  while(sw.ElapsedMilliseconds<12000&&w==IntPtr.Zero){IntPtr x=IntPtr.Zero;while((x=FindWindowEx(IntPtr.Zero,x,null,null))!=IntPtr.Zero)if(Title(x).Contains(marker)){w=x;break;}Pump(100);}
  if(w==IntPtr.Zero){Console.WriteLine("window not found");return 98;}
  for(int i=0;i<10&&N.GetForegroundWindow()!=w;i++){Press(0x87,false);SetForegroundWindow(w);Pump(200);}
  if(N.GetForegroundWindow()!=w){Console.WriteLine("could not focus; front window is another one");return 99;}
  Pump(1200);
  using(var eng=new Engine(new Brain(new string[0]))){eng.AcceptInjected=true;eng.Enabled=!Off;
   foreach(var ph in phrases){uint pid;var g=new N.GUITHREADINFO();g.cb=System.Runtime.InteropServices.Marshal.SizeOf(g);N.GetGUIThreadInfo(0,ref g);IntPtr h=g.focus==IntPtr.Zero?w:g.focus;
    Console.WriteLine("focus="+g.focus+" layout="+N.GetKeyboardLayout(N.GetWindowThreadProcessId(h,out pid)).ToInt64().ToString("X"));
    N.PostMessage(h,0x50,IntPtr.Zero,Engine.FindLayout(9));Pump(300);Engine.Diag="(no boundary seen)";
    foreach(char ch in ph){if(N.GetForegroundWindow()!=w){uint fp;N.GetWindowThreadProcessId(N.GetForegroundWindow(),out fp);string fn="none";try{fn=Process.GetProcessById((int)fp).ProcessName;}catch{}Console.WriteLine("ABORT: focus lost to "+fn+" same-title="+Title(N.GetForegroundWindow()).Contains(marker));return 97;}
     Press(char.IsLetter(ch)?char.ToUpper(ch):ch=='<'?8:ch==' '?0x20:ch==';'?0xBA:ch=='|'?0x0D:ch=='>'?9:ch=='.'?0xBE:0,char.IsUpper(ch));Pump(Gap);
     if(ch==' '||ch=='|')Console.WriteLine("  "+Engine.Diag);}
    Pump(1500);Console.WriteLine("  title: "+Title(w));}
   Action<int> ctrl=v=>{var a=new N.INPUT[4];int[] k={0x11,v,v,0x11};for(int i=0;i<4;i++){a[i].type=1;a[i].ki.vk=(ushort)k[i];a[i].ki.flags=(uint)(i>1?2:0);}N.SendInput(4,a,40);Pump(500);};
   if(N.GetForegroundWindow()==w&&marker.StartsWith("gfnote")){ctrl('S');ctrl('W');}}
  return 0;}
 [STAThread] static int Main(string[] args){Console.OutputEncoding=Encoding.UTF8;
  var d=new Detector(new Speller("el-GR"),new Speller("en-US","en-GB"));
  foreach(var o in args.Where(x=>x.StartsWith("--")).ToArray()){if(o.StartsWith("--pace="))Engine.Pace=int.Parse(o.Substring(7));if(o=="--off")Off=true;if(o.StartsWith("--gap="))Gap=int.Parse(o.Substring(6));}args=args.Where(x=>!x.StartsWith("--")).ToArray();
  if(args.Length>=3&&args[0]=="app")return App(d,args[1],args.Skip(2).ToArray());
  if(args.Length==2){int n=0;var h=new SortedSet<string>();foreach(var line in System.IO.File.ReadAllLines(args[1])){d.ResetRun();foreach(var w in line.Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries)){n++;var f=d.Word(K(w),false);if(f!=null)h.Add(f.Old+"->"+f.New);}}Console.WriteLine(n+" words, wrong fixes: "+h.Count+"  "+string.Join(" | ",h));return 0;}
  if(args.Length==0){
  T(d,"kalhm;era ti k;aneiw",false,"καλημέρα τι κάνεις");
  T(d,"kalhmera ti kaneiwq",false,"καλημερα τι κανεις;");
  T(d,"to paid;i e;inai ed;v",false,"το παιδί είναι εδώ");
  T(d,"KALHMERA SAS",false,"ΚΑΛΗΜΕΡΑ ΣΑΣ");
  T(d,"Eyxarist;v pol;y.",false,"Ευχαριστώ πολύ.");
  T(d,"den jerv kai den uelv",false,"δεν ξερω και δεν θελω");T(d,"kai",false,"και");T(d,"This is fine. Den jerv",false,"This is fine. Δεν ξερω");
  T(d,"hello how are you",true,"hello how are you");
  T(d,"I don't know, thanks!",true,"I don't know, thanks!");
  T(d,"please send the question",true,"please send the question");
  T(d,"what is this",true,"what is this");
  T(d,"hello this is a normal English sentence, with me and you.",false,"hello this is a normal English sentence, with me and you.");
  T(d,"please email john@test.com or visit https://test.com/kai today",false,"please email john@test.com or visit https://test.com/kai today");
  T(d,"the API and SQL and USB and HTML for js",false,"the API and SQL and USB and HTML for js");
  T(d,"kalhm;era ti k;aneiw s;hmera",true,"καλημέρα τι κάνεις σήμερα");
  T(d,"den jervq aytoi oi anurvpoi moy eipan na pav sto grafeio",true,"δεν ξερω; αυτοι οι ανθρωποι μου ειπαν να παω στο γραφειο");
  T(d,"h etair;ia maw kai to proi;on",false,"η εταιρία μας και το προιόν");
  T(d,"stelnv to arxeio sto email",false,"στελνω το αρχειο στο email");
  T(d,"exv mia vra kai oloi einai edv",false,"εχω μια ωρα και ολοι ειναι εδω");T(d,"Our test kit has a meta analysis and poly buffer",false,"Our test kit has a meta analysis and poly buffer");T(d,"site more are note same time pane",true,"site more are note same time pane");
  // αγγλική λέξη μέσα σε ελληνική φράση: οι προηγούμενες λέξεις μένουν ελληνικές
  T(d,"to email moy",true,"το email μου");T(d,"o server epese",true,"ο server επεσε");T(d,"kane restart",true,"κανε restart");T(d,"o covid",true,"ο covid");T(d,"toy giannh",true,"του γιαννη");
  // δεύτερη αγγλική λέξη: ήταν όλη η φράση αγγλική
  T(d,"to send me the file",true,"to send me the file");
  // εξαιρέσεις: μόνο από τη δεύτερη αναίρεση, χωρίς να μετράνε στίξη και κεφαλαία
  {var u=new UndoCounter();Check("1η αναίρεση: δεν εξαιρείται",!u.Add("kalhmera"));Check("άλλη λέξη: δεν εξαιρείται",!u.Add("kai"));Check("2η αναίρεση: εξαιρείται",u.Add("Kalhmera"));
   d.ResetRun();var x=d.Word(K("kalhmera,"),false);Check("η λέξη της αναίρεσης δεν έχει στίξη",x!=null&&x.Word=="kalhmera");
   d.Ignored.Add("kalhmera");foreach(var v in new[]{"kalhmera","Kalhmera","kalhmera,","KALHMERA."}){d.ResetRun();Check("εξαιρείται: "+v,d.Word(K(v),false)==null);}d.Ignored.Clear();}
  // συνέχεια άλλου κειμένου
  Check("κολλητά σε URL",Detector.IsGlued("/kai","kai"));Check("κολλητά σε λέξη",Detector.IsGlued("akai","kai"));Check("μετά από κενό",!Detector.IsGlued(" kai","kai"));Check("μετά από παρένθεση",!Detector.IsGlued("(kai","kai"));
  Check("αρχή πεδίου",!Detector.IsGlued("kai","kai"));Check("άγνωστο κείμενο",!Detector.IsGlued(null,"kai"));Check("άλλο κείμενο",!Detector.IsGlued("/abc","kai"));
  // κοινές αγγλικές λέξεις/όροι: καμία διόρθωση
  foreach(var w in "the be to of and in that have it for not on with he as you do at this but his by from they we say her she or an will my one all would there their what so up out if about who get which go me when make can like time no just him know take people into year your good some could them see other than then now look only come its over think also back after use two how our work first well way even new want because any these give day most us kit elisa biotech lateral flow assay buffer sample pdf app login wifi laptop online meeting invoice google excel".Split(' ')){
   d.ResetRun();if(d.Word(K(w),false)!=null){bad++;Console.WriteLine("FAIL false positive EN "+w);} }
  // Ελληνικές λέξεις: πρέπει να μένουν ως έχουν σε EL και να διορθώνονται σε EN
  int n=0,hit=0;var miss=new List<string>();
  foreach(var w in "kai gia apo den einai ayto poy mia ua mazi otan alla prepei exv exei exoyme mporv mporeiw uelv ueleiw shmera ayrio xuew para poly kala kalow mera nyxta doyleia spiti paidi anurvpow xronia vra lepto gramma mhnyma thlefvno ergasthrio deigma deigmata apotelesma apotelesmata parakalv eyxaristv kalhspera nai oxi isvw giati pvw edv ekei meta prin tvra panta pote tipota kati kapoiow olow oloi emeiw eseiw aytoi".Split(' ')){
   n++;d.ResetRun();if(d.Word(K(w),true)!=null){bad++;Console.WriteLine("FAIL false positive EL "+Keys2.Text(K(w),true)+" -> "+w);}
   d.ResetRun();if(d.Word(K(w),false)!=null)hit++;else miss.Add(w+"="+Keys2.Text(K(w),true)+new Speller("en-US").Score(w)+new Speller("en-GB").Score(w)+new Speller("el-GR").Score(Keys2.Text(K(w),true))); }
  Console.WriteLine("EL words fixed "+hit+"/"+n+"  not fixed: "+string.Join(" ",miss));
  {var ks=new byte[256];ks[0x14]=1;var q=new StringBuilder(8);int z=N.ToUnicodeEx(0x57,0x11,ks,q,8,4,Engine.FindLayout(8));Console.WriteLine("Caps+W EL: "+z+" "+q);}var l=new IntPtr[32];int c=N.GetKeyboardLayoutList(32,l);Console.WriteLine("Layouts: "+string.Join(" ",l.Take(c).Select(x=>x.ToInt64().ToString("X"))));
  IntPtr g=Engine.FindLayout(8);
  if(g!=IntPtr.Zero)for(int vk='A';vk<='Z';vk++){var sb=new StringBuilder(8);int r=N.ToUnicodeEx((uint)vk,0,new byte[256],sb,8,4,g);if(r!=1||sb[0]!=Keys2.Text(new[]{new Key{Vk=vk}},true)[0]){bad++;Console.WriteLine("FAIL layout map "+(char)vk+" "+r+" "+sb);}}
  Console.WriteLine("Failures: "+bad);return bad;}
  // --- πραγματικό παράθυρο ---
  using(var eng=new Engine(new Brain(new string[0]))){eng.AcceptInjected=true;
   var f=new Form{Text="GreekFix test",Width=500,Height=160,TopMost=true,StartPosition=FormStartPosition.CenterScreen};
   var tb=new TextBox{Multiline=true,Height=60,Dock=DockStyle.Top};var pw=new TextBox{Dock=DockStyle.Bottom,UseSystemPasswordChar=true};f.Controls.Add(tb);f.Controls.Add(pw);
   f.Show();f.Activate();Pump(500);
   Action<TextBox,string,bool,string> E=(box,keys,greek,want)=>{
    box.Text="";box.Focus();eng.Clear();InputLanguage.CurrentInputLanguage=InputLanguage.InstalledInputLanguages.Cast<InputLanguage>().First(x=>N.Lang(x.Handle)==(greek?8:9));Pump(150);
    foreach(char ch in keys){if(N.GetForegroundWindow()!=f.Handle){Console.WriteLine("ABORT: focus lost");Environment.Exit(99);}
     bool sh=char.IsUpper(ch);int vk=char.IsLetter(ch)?char.ToUpper(ch):ch==' '?0x20:ch=='\n'?0x0D:ch==';'?0xBA:ch=='<'?8:ch=='.'?0xBE:0;Press(vk,sh);Pump(25);}
    Pump(1500);bool ok=box.Text==want;if(!ok)bad++;Console.WriteLine((ok?"ok   ":"FAIL ")+(eng.LastError==""?"":"["+eng.LastError.Substring(0,40)+"] ")+keys+" => '"+box.Text+"'"+(ok?"":" want '"+want+"'")+" layout now "+N.Lang(InputLanguage.CurrentInputLanguage.Handle));};
   E(tb,"kalhm;era ",false,"καλημέρα ");
   E(tb,"to paid;i moy k;anei ",false,"το παιδί μου κάνει ");
   E(tb,"Hello how are you ",true,"Hello how are you ");
   E(tb,"kalg<hm;era ",false,"καλημέρα ");
   E(tb,"kalhm;e<era ",false,"καλημέρα ");
   E(tb,"hello <<<<<<kalhm;era ",false,"καλημέρα ");
   E(tb,"hello world ",false,"hello world ");
   E(tb,"eyxaristv <",false,"eyxaristv ");
   E(tb,"to paid;i\n",false,"το παιδί\r\n");
   eng.FixOnEnter=false;E(tb,"to paid;i\n",false,"to paid;i\r\n");eng.FixOnEnter=true;
   E(tb,"kalhm <;era ",false,"καλημέρα ");
   E(tb,"to email moy ",true,"το email μου ");
   E(tb,"kalhm;e<era ",true,"καλημέρα ".Replace("έ","ε"));
   E(pw,"parakalv ",false,"parakalv ");
  }
  Console.WriteLine("Failures: "+bad);return bad;}
}}
