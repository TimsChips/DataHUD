using System.Collections.Generic; using System;using System.Linq;using DataHUD;
int bad=0; void T(string want,Func<int,Sample> f){var g=Logic.Judge(Enumerable.Range(0,5).Select(f).ToList()).Title;bool ok=g==want;if(!ok)bad++;Console.WriteLine($"{(ok?"ok  ":"FAIL")} {want} <- {g}");}
Sample N(double cpu=20,double core=40,double gpu=30,double ct=60,double gt=60,double vram=8,double ram=16,double disk=5)=>new(){CpuLoad=cpu,CpuCoreMax=core,GpuLoad=gpu,CpuTemp=ct,GpuTemp=gt,VramUsed=vram,VramTotal=16,RamUsed=ram,RamTotal=32,DiskActive=disk};
T("Running Smoothly",_=>N()); T("GPU at Full Power",_=>N(gpu:98)); T("CPU at its Limit",_=>N(core:97,gpu:60)); T("CPU at its Limit",_=>N(cpu:99,core:100,gpu:0));
T("Running Smoothly",_=>N(core:97,gpu:5)); T("CPU is Overheating",_=>N(ct:94,gpu:99)); T("GPU is Overheating",_=>N(gt:86)); T("GPU is Running Warm",_=>N(gt:80));
T("Video Memory is Full",_=>N(vram:15.6)); T("RAM is Nearly Full",_=>N(ram:30)); T("Drive at its Limit",_=>N(disk:99));
T("Running Smoothly",i=>N(ct:i==2?96:60)); T("CPU is Throttling",_=>N() with{CpuThrottle=true}); T("Some Readings are Missing",_=>new Sample());
T("GPU at Full Power",_=>N(gpu:80,core:95) with{FrameMs=10,GpuBusy=9.6});
T("CPU at its Limit",_=>N(gpu:60,core:95) with{FrameMs=10,GpuBusy=5});
T("Drive D: is Running Hot",_=>{var s=N();s.Drives["D:"]=82;return s;});
T("Video Memory is Overheating",_=>N() with{GpuMemTemp=106});
void C(string n,bool ok){if(!ok)bad++;Console.WriteLine((ok?"ok   ":"FAIL ")+n);}
var log=new SessionLog(args[0]); var t=new DateTime(2026,12,24,20,0,0);
void Run(int secs,string app,double fps,double gpu,double ct){for(int i=0;i<secs;i++){t=t.AddSeconds(1);var s=N(gpu:gpu,ct:ct) with{Fps=fps,FpsLow=fps*.7};log.Add(s,Logic.Judge(new[]{s}),app,t);}}
Run(60,"chrome",144,60,60); C("browser is not recorded",log.Current==null);
Run(60,"RuneLite",50,5,60); C("light load is not auto-recorded",log.Current==null);
Run(9,"Cyberpunk2077",120,97,70); C("not before 10 s",log.Current==null);
Run(600,"Cyberpunk2077",120,97,70); C("game recorded",log.Current?.App=="Cyberpunk2077");
Run(60,"chrome",30,10,99); C("alt-tab ignored",log.Current?.MaxCpu==70&&log.Current.Events.Count==0);
Run(2,"Cyberpunk2077",40,97,70); Run(10,"Cyberpunk2077",120,97,70); C("2 s dip ignored",log.Current!.Events.Count==0);
Run(5,"Cyberpunk2077",40,97,70); C("5 s drop logged once",log.Current!.Events.Count==1);
Run(90,"Cyberpunk2077",118,97,94); C("overheat logged per minute",log.Current!.Events.Count==3);
Run(125,"chrome",144,5,60); C("ends after 2 min away",log.Current==null&&log.Past.Count==1);
log.Begin("short",t); Run(20,"short",60,5,60); log.Finish(); C("under a minute is dropped",log.Past.Count==1);
log.Begin("RuneLite",t); Run(300,"RuneLite",50,5,72); log.Finish(); C("manual recording",log.Past.Count==2);
var re=new SessionLog(args[0]); C("reload from disk",re.Past.Count==2&&re.Past[0].Events.Count==3&&Math.Abs(re.Past[0].AvgFps-119)<2);
C("a dip barely moves the slowest 1%",re.Past[0].UsualLow is 84 or 83&&re.Past[0].WorstLow==28);
log.Begin("lows",t); for(int i=0;i<50;i++){t=t.AddSeconds(1);log.Add(N() with{Fps=100,FpsLow=i<24?5:i<49?70:80},Logic.Judge(new[]{N()}),"lows",t);} C("slowest 1% is the middle second",log.Current!.UsualLow==70&&log.Current.WorstLow==5);
log.Begin("lows",t); log.Add(N() with{Fps=100,FpsLow=double.NaN},Logic.Judge(new[]{N()}),"lows",t); C("a reading that is no number is skipped, and each game starts fresh",log.Current!.UsualLow==null&&log.Current.WorstLow==null);
// leave the eventful one newest so the screenshot shows its details
var lines=System.IO.File.ReadAllLines(args[0]+"/sessions.jsonl");Array.Reverse(lines);System.IO.File.WriteAllLines(args[0]+"/sessions.jsonl",lines);
T("Unstable Connection",_=>N() with{Loss=5});
var use=new[]{new AppUse("python",35,16,0),new AppUse("chrome",4,2,0)};
C("blames busiest app",Logic.Blame(new(Level.Warn,"CPU at its Limit",""),use).Detail.Contains("python, 35%"));
C("no blame when fine",Logic.Blame(new(Level.Good,"Running Smoothly","x"),use).Detail=="x");
log.Begin("RuneLite",t); for(int i=0;i<90;i++){t=t.AddSeconds(1);log.Add(N() with{Fps=50},new(Level.Good,"Running Smoothly",""),"RuneLite",t,use);} log.Finish();
C("session names background app",log.Past[^1].Background=="python, 35% CPU");
var am=new AppMonitor(); am.Read(true); System.Threading.Thread.Sleep(2000);
var sw=System.Diagnostics.Stopwatch.StartNew(); var r1=am.Read(true); long full=sw.ElapsedMilliseconds; 
C("apps found",r1.Count>40); C("cpu total sane",r1.Sum(x=>x.Cpu) is >0 and <=101); { using var self=System.Diagnostics.Process.GetCurrentProcess(); double gb=1073741824.0, all=r1.Sum(x=>x.Ram), own=r1.FirstOrDefault(x=>x.Name==self.ProcessName)?.Ram??0; self.Refresh(); C($"ram of all apps fits this PC ({all:0.0} GB)",all>0.3&&all<GC.GetGCMemoryInfo().TotalAvailableMemoryBytes/gb); C($"ram of one app agrees with Windows ({own*1024:0} MB)",own>0.01&&own<=self.WorkingSet64/gb*1.1); }
Console.WriteLine($"app scan with GPU: {full} ms; top "+string.Join(", ",r1.OrderByDescending(x=>x.Cpu).Take(3).Select(x=>$"{x.Name} {x.Cpu:0.0}%")));
var ps=new PingStats(); foreach(var m in new double?[]{10,20,null,10,null,null,null,null,40,10}) ps.Add(m); var nn=ps.Now();
C("ping low/avg/high",nn.Low==10&&nn.Average==18&&nn.High==40);
C("ping lost and sent",nn.Lost==5&&nn.Sent==10&&nn.LossPercent==50);
C("one dropout, single loss ignored",nn.Dropouts==1);
C("jitter skips gaps",nn.Jitter==20);
for(int k=0;k<200;k++)ps.Add(12); nn=ps.Now(); C("loss % is last 5 min, totals stay",nn.LossPercent==0&&nn.Lost==5&&nn.Jitter==0);
ps.Clear(); nn=ps.Now(); C("reset",nn.Sent==0&&nn.Low==null&&nn.Average==null&&nn.Dropouts==0);
string PP(uint ty,string se,string la)=>string.Join("+",Logic.Parts.Where(p=>Logic.IsAbout(p,ty,se,la)));
C("part: cpu fan",PP(3,"ASUS ROG (Nuvoton)","CPU")=="CPU+Board"); C("part: case fan",PP(3,"ASUS ROG (Nuvoton)","Chassis")=="Board"); C("part: used ram",PP(8,"System: ASUS","Physical Memory Used")=="RAM");
C("part: dimm",PP(1,"DDR5 DIMM [#1]: Corsair","SPD Hub Temperature")=="RAM"); C("part: dram bandwidth",PP(8,"CPU [#0]: AMD: Enhanced","DRAM Read Bandwidth")=="CPU+RAM"); C("part: gpu memory",PP(6,"dGPU [#0]: NVIDIA","GPU Memory Clock")=="GPU");
C("part: intel gpu",PP(1,"GPU [#0]: Intel Arc","GPU Temperature")=="GPU"); C("part: drive",PP(1,"S.M.A.R.T.: Samsung [C:]","Drive Temperature")=="Storage"); C("part: net",PP(8,"Network: Intel","Total DL")=="Network"); C("part: fps",PP(8,"PresentMon [x.exe]","GPU Busy (avg)")=="Game"); C("part: unknown",PP(5,"Corsair HX1000i","Total Power")=="Board");
if(args.Length>1) { string se=""; var n=Logic.Parts.ToDictionary(p=>p,_=>0); int none=0; foreach(var l in System.IO.File.ReadAllLines(args[1])) { if(l.StartsWith("[")) { se=l[(l.IndexOf(']')+2)..l.LastIndexOf('(')].Trim(); continue; }
  foreach(var x in l.Split('|').Select(x=>x.Trim()).Where(x=>x.Length>2&&x[1]==':')) { var hit=Logic.Parts.Where(p=>Logic.IsAbout(p,(uint)(x[0]-'0'),se,x[2..])).ToList(); if(hit.Count==0) none++; foreach(var q in hit) n[q]++; } }
  Console.WriteLine("PARTS "+string.Join(", ",n.Select(k=>k.Key+" "+k.Value))+", in none "+none); }
C("warm names busiest app",Logic.Blame(new(Level.Warn,"CPU is Running Warm","90 °C."),use).Detail=="90 °C. Busiest app: python, 35%.");
foreach(var (n,l) in new[]{("AMD Ryzen 7 9800X3D 8-Core Processor",95.0),("AMD Ryzen 7 7800X3D 8-Core Processor",89),("AMD Ryzen 7 5800X3D 8-Core Processor",90),("AMD Ryzen 5 5600X 6-Core Processor",90),("AMD Ryzen 7 5800H with Radeon Graphics",95),("AMD Ryzen 5 3600 6-Core Processor",95),("13th Gen Intel(R) Core(TM) i7-13700K",100),("",95)}) C("limit "+n,Logic.LimitFor(n)==l);
C("impossible readings are ignored",Logic.Believable(72.5)&&Logic.Believable(-12)&&Logic.Believable(0)&&!Logic.Believable(double.NaN)&&!Logic.Believable(double.PositiveInfinity)&&!Logic.Believable(1e308));
C("tray text is never too long",Logic.TrayText(new string('x',400)).Length==127&&Logic.TrayText("CPU 60")=="CPU 60");
C("text sizes",Logic.TextSize(null)==100&&Logic.TextSize(130)==130&&Logic.TextSize(118)==115&&Logic.TextSize(int.MaxValue)==130&&Logic.TextSize(int.MinValue)==100);
{ string df=System.IO.Path.Combine(args[0],"mend"),sf=System.IO.Path.Combine(df,"settings.json"); System.IO.Directory.CreateDirectory(df);
  System.IO.File.WriteAllText(sf,"{\"Layout\":{\"Order\":null,\"Off\":null,\"Added\":[null,\"x\"],\"StripAdded\":[null,{\"Id\":null},{\"Id\":\"+1|a|b\",\"Name\":\"A\"},{\"Id\":\"+1|a|b\",\"Name\":\"B\"}],\"CardEdits\":{\"Overview/CPU\":null,\"Overview/GPU\":{\"Off\":null,\"Added\":null}}},\"Windows\":[null],\"HeatLevels\":{\"CPU\":null}}");
  var ms=Settings.Load(sf); var ml=ms.Layout!; C("settings with holes are mended",ml.Order.Count==0&&ml.Off.Count==0&&ml.Added.Count==1&&ml.StripAdded.Count==1&&ml.CardEdits.Count==1&&ml.CardEdits["Overview/GPU"].Off.Count==0&&ms.Windows!.Count==0&&ms.HeatLevels!.Count==0&&ml.Sort("Strip",ml.StripIds()).Count==ml.StripIds().Count);
  System.IO.File.WriteAllText(sf,"{\"Theme\":\"Moss\"}"); Settings.Load(sf); System.IO.File.WriteAllText(sf,"{\"Theme\":\"Mo"); C("a cut settings file falls back to the last good one",Settings.Load(sf).Theme=="Moss");
  System.IO.File.Delete(sf); C("deleted settings start fresh",Settings.Load(sf+"x").Theme==null); }
var cs=Layout.Cards(new[]{(false,50.0),(true,80),(true,60),(true,40),(false,30)},408,8);
C("half cards pair up",cs[1]==(0,58,200,80)&&cs[2]==(208,58,200,80)); C("lone half card fills the row",cs[3]==(0,146,408,40)&&cs[4].y==194);
var ch=Layout.Chips(new[]{(50.0,20.0),(50,20),(50,20)},110,6); C("chips wrap",ch[1].x==56&&ch[2]==(0,26,50,20));
var lay=new Layout(); C("standard layout",lay.IsStandard); C("extras start off",!lay.IsOn("Strip/VRAM")&&lay.IsOn("Strip/FPS"));
var std=new[]{"A","B","C","D"}; lay.Order["T"]=new(){"D","Gone","A","A"}; C("sort keeps saved order, drops unknown, adds new by its neighbor",string.Join("",lay.Sort("T",std))=="DABC");
C("moved is not standard",!lay.IsStandard); var l2=new Layout(); l2.Off.Add("Strip/FPS"); C("hidden is not standard",!l2.IsStandard); l2.Off.Remove("Strip/FPS"); C("shown again is standard",l2.IsStandard);
var js=System.Text.Json.JsonSerializer.Deserialize<Layout>(System.Text.Json.JsonSerializer.Serialize(lay))!; C("layout survives saving",string.Join("",js.Sort("T",std))=="DABC"&&js.Off.Count==lay.Off.Count);
C("util label",Layout.StripLabel("CPU %","CPU")=="UTIL"&&Layout.StripLabel("CPU %","FPS")=="CPU %");
Func<System.Collections.Generic.IReadOnlyList<int>,(double,double,double,double)[]> sl=o=>Layout.Cards(o.Select(h=>(false,(double)h)).ToList(),100,8);
C("small move stays",Layout.Best(new[]{50,51,52},0,50,30,sl)==0); C("far move goes last",Layout.Best(new[]{50,51,52},0,50,150,sl)==2);
C("old titles tidied",Logic.Tidy("8:01 PM  CPU Is Overheating (CPU 94 °C)")=="8:01 PM  CPU is Overheating (CPU 94 °C)");
foreach(var f in new[]{false,true}) { Degrees.Use(f);
C($"degrees {Degrees.Unit}", Degrees.Say(80)==(f?"176 °F":"80 °C") && Degrees.Write(80,"0","°")==(f?"176":"80","°") && Degrees.Write(80,"0","W")==("80","W"));
C($"raw in {Degrees.Unit}", AllData.Nice(50,"°C","GPU")==(f?("122","°F"):("50","°C")) && AllData.Nice(122,"°F","GPU")==(f?("122","°F"):("50","°C")) && AllData.Nice(10,"°C","Core 0 Distance to TjMAX")==(f?("18","°F"):("10","°C")) && Layout.Tiny(62.4,"°C")==(f?"144":"62","°"));
C($"sentences in {Degrees.Unit}", Degrees.Words("5 to 20 °C above it, above 80 °C (CPU 94 °C)")==(f?"9 to 36 °F above it, above 176 °F (CPU 201 °F)":"5 to 20 °C above it, above 80 °C (CPU 94 °C)"));
C($"levels kept exactly in {Degrees.Unit}", Enumerable.Range(30,91).All(c=>Degrees.Typed(Degrees.Level(c),c,50)==c && Degrees.Typed(Degrees.Level(c),50,c)==c) && Degrees.Typed("x",1,2)==null && Degrees.Typed(f?"195":"91",92,80)==(f?90.56:91));
C($"what is typed stays in {Degrees.Unit}", Enumerable.Range(86,163).All(x=>!f || Degrees.Level(Degrees.Typed(x.ToString(),0,0)!.Value)==x.ToString()));
C($"headline in {Degrees.Unit}", Logic.Judge(new[]{N(gt:86)}).Detail.StartsWith(f?"187 °F":"86 °C") && Logic.Judge(new[]{N(gt:86)}).Level==Level.Hot); }
Degrees.Use(false);
foreach (var (id,b) in new (string,string?)[]{("","Windows Services"),("System","Windows System"),("System\\IPv6 Control Message","Windows System"),("SpotifyAB.SpotifyMusic_zpdnekdrzrea0","Spotify Music"),("Claude_pzs8sxrjxfjjc","Claude"),("MicrosoftWindows.Client.CBS_cw5n1h2txyewy","Windows Features"),("windows.immersivecontrolpanel_cw5n1h2txyewy","Windows Features"),("\\device\\harddiskvolume3\\a\\steam.exe",null)}) C("traffic name "+id, Traffic.Known(id)==b);
C("the right card's hot spot", Sensors.Mine(new(){("iGPU [#1]: AMD Radeon",50),("dGPU [#0]: NVIDIA GeForce RTX 5080 Ti",60),("dGPU [#2]: NVIDIA GeForce RTX 5080: Asus",70)},"GeForce RTX 5080")==70 && Sensors.Mine(new(){("GPU [#0]: X",50)},"GeForce RTX 5080")==50 && Sensors.Mine(new(),"")==null);
C("names of windows", Panel.NameOf(new("Look",1,0,0))=="Gaming" && Panel.NameOf(new("Inspect",2,0,0))=="Inspect GPU" && Panel.NameOf(new("Glance",9,0,0))=="Glance");
var left = new System.Drawing.Rectangle(-3840,0,3840,2080); var big = new System.Drawing.Size(300,200);
C("a menu stays on its monitor", DarkMenu.Within(new(-150,40),big,left)==new System.Drawing.Point(-450,40) && DarkMenu.Within(new(-2000,2070),big,left)==new System.Drawing.Point(-2000,1870) && DarkMenu.Within(new(5,5),big,new(0,0,3840,2080))==new System.Drawing.Point(5,5) && DarkMenu.Within(new(100,5),big,new(0,0,350,300)).X==0);
C("traffic sizes", Traffic.Size(0.01)=="–"&&Traffic.Size(2.34)=="2.3\u2009MB"&&Traffic.Size(420.4)=="420\u2009MB"&&Traffic.Size(2048)=="2.0\u2009GB");
C("two versions of an app add up", Traffic.Sum(new[]{("a",1.0,2.0),("b",3.0,4.0),("c",5.0,6.0)}, id=>id=="c"?"Other":id=="a"?"Chat":"chat")["CHAT"]==(4,6));
C("saved games stay in Celsius", re.Past.All(p=>p.Events.All(e=>!e.Contains("°F"))));
C("short sensor names",Layout.ShortSensor("S.M.A.R.T.: Samsung SSD (S5) [C:]")=="C:"&&Layout.ShortSensor("DDR5 DIMM [#1]: Corsair X (P0/DIMM 1)")=="Corsair X"&&Layout.ShortSensor("PresentMon")=="PresentMon");
var ad=new Layout(); ad.Added.Add(Layout.ReadingId(2,"+12V","Board")); C("added is not standard",!ad.IsStandard);
C("added survives saving",System.Text.Json.JsonSerializer.Deserialize<Layout>(System.Text.Json.JsonSerializer.Serialize(ad))!.Added[0]=="+2|+12V|Board"); C("older settings still load",System.Text.Json.JsonSerializer.Deserialize<Layout>("{\"Order\":{},\"Off\":[]}")!.Added.Count==0);
foreach(var (a,b) in new[]{("GPU Fan2","FAN2"),("+12V","+12V"),("Core 0 Clock","CORE"),("CPU VDDCR_SOC Voltage (SVI3 TFN)","VDDCR"),("Read Rate","READ"),("Drive Temperature 2","DRIVE"),("Temperature","TEMPE")}) C("short name "+a,Layout.ShortName(a)==b);
foreach(var (v,u,b) in new[]{(1262.0,"RPM","1262"),(11.98,"V","12.0"),(1.253,"V","1.25"),(5225,"MHz","5.23"),(62.4,"°C","62°"),(38.9,"%","39%"),(20378,"MB","19.9"),(0,"W","0"),(106.4,"W","106"),(45210,"MB/s","45k"),(1,"Yes/No","Yes"),(9.999,"V","10.0"),(99.97,"W","100")}) {var q=Layout.Tiny(v,u); C($"tiny {v} {u} = {q.num}{q.unit}",q.num+q.unit==b);}
var sa=new Layout(); sa.StripAdded.Add(new("+3|GPU Fan2|X","FAN")); var sb=System.Text.Json.JsonSerializer.Deserialize<Layout>(System.Text.Json.JsonSerializer.Serialize(sa))!;
C("strip reading survives saving",sb.StripAdded[0]==sa.StripAdded[0]&&!sb.IsStandard&&sb.Sort("Strip",sb.StripIds()).Last()=="+3|GPU Fan2|X");
T("CPU is Running Hot",_=>N(ct:89.9)); T("CPU is Running Hot",_=>N(ct:89.9,gpu:99)); T("CPU is Running Warm",_=>N(ct:82)); T("Running Smoothly",_=>N(ct:79)); T("GPU is Running Hot",_=>N(gt:82));
C("89.9 is orange",Logic.Judge(new[]{N(ct:89.9)}).Level==Level.High);
C("heat scale",Logic.HeatOf(70,80,92)==0&&Logic.HeatOf(75,80,92)==0&&Logic.HeatOf(80,80,92)==1&&Logic.HeatOf(86,80,92)==2&&Logic.HeatOf(92,80,92)==3&&Logic.HeatOf(99,80,92)==3&&Logic.HeatOf(null,80,92)==0);
C("heat on verdict",Logic.Judge(new[]{N(ct:86)}).Heat==2&&Logic.Judge(new[]{N()}).Heat==0&&Logic.Judge(new[]{N() with{CpuThrottle=true}}).Heat==3);
var ce=new Layout(); ce.CardEdits["Overview/CPU"]=new CardEdit{Order=new(){"Speed","Load"},Off=new(){"Power"},Added=new(){new("+2|V|X","Volts")}}; var cj=System.Text.Json.JsonSerializer.Deserialize<Layout>(System.Text.Json.JsonSerializer.Serialize(ce))!;
C("card edit survives saving",!cj.IsStandard&&cj.NeedsRaw&&cj.CardEdits["Overview/CPU"] is {} cx&&cx.Off[0]=="Power"&&cx.Added[0].Name=="Volts"&&string.Join(",",Layout.Merge(cx.Order,new[]{"Temperature","Load","Speed"}))=="Temperature,Speed,Load");
C("empty card edit",new CardEdit().Empty&&!new Layout().NeedsRaw);
C("automatic levels",Logic.LevelsFor("CPU")==new Logic.Levels(80,92)&&Logic.LevelsFor("Drive C:")==new Logic.Levels(70,80));
Logic.Own=new(){["CPU"]=new(60,70),["Drives"]=new(40,50),["GPU"]=new(90,80)};
T("CPU is Overheating",_=>N(ct:72)); T("CPU is Running Hot",_=>N(ct:66)); T("CPU is Running Warm",_=>N(ct:61)); T("Drive D: is Running Hot",_=>{var s=N(ct:40);s.Drives["D:"]=52;return s;});
C("own level wording",Logic.Judge(new[]{N(ct:72)}).Detail.Contains("you set")); C("nonsense level ignored",Logic.LevelsFor("GPU")==Logic.Automatic("GPU")); Logic.Own=new();
var cd=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"datahud-"+Guid.NewGuid().ToString("N")); System.IO.Directory.CreateDirectory(cd); System.IO.File.WriteAllText(System.IO.Path.Combine(cd,"sessions.jsonl"),"{\"App\":\"a\"}\n{\"App\":\"b\"}\n");
var cl=new SessionLog(cd); int had=cl.Past.Count; cl.Begin("Game",DateTime.Now); bool okc=cl.Clear(false); C("cleared sessions",had==2&&okc&&cl.Past.Count==0&&cl.Current!=null&&new SessionLog(cd).Past.Count==0&&cl.Clear(false)); System.IO.Directory.Delete(cd,true);
{ var ini=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"datahud-"+Guid.NewGuid().ToString("N")+".ini"); void W()=>System.IO.File.WriteAllText(ini,"[Settings]\r\nSensorsSM=0\r\nSensorsOnly=0\r\nShowWelcomeAndProgress=1\r\nMinimalizeSensors=0\r\nTheirOwn=7\r\n"); bool H(string l)=>System.IO.File.ReadAllLines(ini).Contains(l);
  W(); HwinfoSetup.Apply(ini,true,true); C("restarts minimized",H("SensorsSM=1")&&H("MinimalizeSensors=1")&&H("MinimalizeMainWnd=1")&&H("ShowWelcomeAndProgress=0")&&H("SensorsOnly=0")&&H("TheirOwn=7"));
  W(); HwinfoSetup.Apply(ini,true); C("setup keeps their own windows",H("SensorsSM=1")&&H("MinimalizeSensors=0")&&H("ShowWelcomeAndProgress=1")); System.IO.File.Delete(ini); }
{ var sig=new Signal(); int rang=0; var keep=new object(); sig.On(keep,()=>rang++); sig.On(keep,()=>rang+=10); [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] WeakReference Brief(){ var o=new object(); sig.On(o,()=>{ if(o!=null) rang+=100; }); return new(o); }
  var gone=Brief(); GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); sig.Fire(); C("a closed window is let go",!gone.IsAlive&&rang==11); GC.KeepAlive(keep); }
{ var gd=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"datahud-"+Guid.NewGuid().ToString("N")); System.IO.Directory.CreateDirectory(gd); var gf=System.IO.Path.Combine(gd,"sessions.jsonl"); string L1(string n)=>"{\"App\":\""+n+"\",\"Start\":\"2026-01-01T10:00:00\",\"End\":\"2026-01-01T10:30:00\",\"New\":5}"; System.IO.File.WriteAllText(gf,L1("A")+"\n"+L1("B")+"\nnot json\n"+L1("a")+"\n"+L1("B")+"\n");
  var gl=new SessionLog(gd); int told=0; gl.NeverChanged+=()=>told++; var at0=new DateTime(2026,1,2); void Play(string n){ gl.Begin(n,at0); for(int i=0;i<90;i++) gl.Add(N(gpu:90) with{Fps=60},new(Level.Good,"x",""),n,at0.AddSeconds(i)); gl.Finish(); }
  C("games listed once each",gl.Games() is [("A",2,60),("B",2,60)]);
  gl.SetNever("C",true); gl.SetNever("c",true); Play("C"); C("a game left out isn't saved but stays in the list",told==1&&gl.Past.Count==4&&gl.Games() is [_,_,("C",0,_)]&&System.IO.File.ReadAllLines(gf).Length==5);
  gl.Begin("C",at0); C("followed, not saved",gl.Current!=null&&!gl.Saving); gl.SetNever("C",false); C("saved again from that moment",gl.Saving&&gl.Current!.App=="C"&&told==2); Play("C"); C("and written",gl.Past.Count==5);
  C("one game deleted",gl.Delete("A",false)&&gl.Past.Count==3&&System.IO.File.ReadAllText(gf)==string.Join(System.Environment.NewLine,new[]{L1("B"),"not json",L1("B")})+System.Environment.NewLine+System.IO.File.ReadAllLines(gf)[^1]+System.Environment.NewLine&&new SessionLog(gd).Past.Count==3);
  System.IO.File.Move(gf,gf+".new"); C("a delete cut short loses nothing",new SessionLog(gd).Past.Count==3&&System.IO.File.Exists(gf));
  using(System.IO.File.Open(gf,System.IO.FileMode.Open,System.IO.FileAccess.Read,System.IO.FileShare.Read)) C("a file in use stays whole",!gl.Delete("B",false)&&gl.Past.Count==3&&!System.IO.File.Exists(gf+".new")); System.IO.Directory.Delete(gd,true); }
Sample Off(bool ok){var s=N();s.CpuTemp=null;s.HwinfoOk=ok;return s;}
C("missing readings",Logic.Judge(Enumerable.Range(0,5).Select(_=>Off(false)).ToList()).Title=="Some Readings are Missing"); C("short gap is ignored",Logic.Judge(new[]{Off(true),Off(false),Off(false),Off(false),Off(false)}).Level==Level.Good);
var no=new Dictionary<string,double>(); Dictionary<string,double> D(params (string,double)[] p)=>p.ToDictionary(x=>x.Item1,x=>x.Item2);
C("AMD real limit",Logic.RealLimit(76.1,80.11,no,no)==95&&Logic.RealLimit(68,80,no,no)==85); C("Intel real limit",Logic.RealLimit(null,null,D(("Core 0",70),("Core 1",75),("Core 2",60)),D(("Core 0",30),("Core 1",25),("Core 2",40),("Core 9",3)))==100);
C("nonsense limit ignored",Logic.RealLimit(76,5,no,no)==null&&Logic.RealLimit(30,99,no,no)==null&&Logic.RealLimit(null,80,no,no)==null);
Logic.StartLimit("AMD Ryzen 7 9800X3D 8-Core Processor"); int took=0; for(int i=0;i<9;i++) if(Logic.TakeLimit(95)) took++; C("limit taken once",took==1&&Logic.LimitRead);
Logic.TakeLimit(70); C("one odd reading ignored",Logic.CpuLimit==95); for(int i=0;i<5;i++) Logic.TakeLimit(85); C("lower BIOS limit",Logic.CpuLimit==85&&Logic.CpuHot==92&&Logic.CpuWarm==80);
Logic.StartLimit("13th Gen Intel(R) Core(TM) i7-13700K"); C("back to the model",Logic.CpuLimit==100&&!Logic.LimitRead&&Logic.CpuHot==97); for(int i=0;i<5;i++) Logic.TakeLimit(105); C("higher real limit",Logic.CpuHot==102);
C("newer version",Logic.Newer("8.70","8.60-6120")&&Logic.Newer("8.100","8.70")&&Logic.Newer("9.0","8.70-6200")&&!Logic.Newer("8.60","8.60-6120")&&!Logic.Newer("8.50","8.60")&&!Logic.Newer("x","8.60"));
C("version found",Logic.FindVersion("Found HWiNFO [REALiX.HWiNFO]\r\nVersion: 8.70\r\nPublisher: x\r\n")=="8.70"&&Logic.FindVersion("Gefunden\nVersi\u00f3n: 8.70\n")=="8.70"&&Logic.FindVersion("No package found")==null);
string sh=new string('a',64); string Rel(string tag,string name,string url,string dig)=>$"{{\"tag_name\":\"{tag}\",\"assets\":[{{\"name\":\"{name}\",\"browser_download_url\":\"{url}\",\"size\":5,\"digest\":\"{dig}\"}}]}}"; const string From="https://github.com/me/x/releases/download/", Zip="DataHUD-Setup.zip";
C("release read",SelfUpdate.Read(Rel("v1.2.0",Zip,From+"v1.2.0/"+Zip,"sha256:"+sh),From) is {Version:"1.2.0",Size:5}&&Logic.Newer("1.10.0","1.9.0")&&!Logic.Newer("1.0.0","1.0.0"));
C("release from elsewhere refused",SelfUpdate.Read(Rel("v1.2.0",Zip,"https://example.com/"+Zip,"sha256:"+sh),From)==null);
C("release after a rename read",new[]{"TimsChips","Some-One2"}.All(o=>SelfUpdate.Read(Rel("v1.2.0",Zip,$"https://github.com/{o}/DataHUD/releases/download/v1.2.0/{Zip}","sha256:"+sh),"")?.Version=="1.2.0"));
C("odd release address refused",new[]{"https://github.com/me/Other/releases/download/v1.2.0/","https://github.com.evil.com/me/DataHUD/releases/download/v1.2.0/","http://github.com/me/DataHUD/releases/download/v1.2.0/","https://github.com/me/DataHUD/raw/main/","https://github.com/me/DataHUD/releases/download/../../x/","https://evil.com/?https://github.com/me/DataHUD/releases/download/v1.2.0/"}.All(u=>SelfUpdate.Read(Rel("v1.2.0",Zip,u+Zip,"sha256:"+sh),"")==null));
{ using var k=System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256); var pub=Convert.ToBase64String(k.ExportSubjectPublicKeyInfo());
  string Sg(string s)=>Convert.ToBase64String(k.SignData(System.Text.Encoding.UTF8.GetBytes(s),System.Security.Cryptography.HashAlgorithmName.SHA256)); var good=Sg("DataHUD 1.2.0 "+sh);
  C("signed release accepted",SelfUpdate.Signed("1.2.0",sh,good+"\n",pub)&&SelfUpdate.Signed("1.2.0",sh.ToUpper(),good,pub));
  C("other version, file, key or no signature refused",!SelfUpdate.Signed("1.3.0",sh,good,pub)&&!SelfUpdate.Signed("1.2.0",new string('b',64),good,pub)&&!SelfUpdate.Signed("1.2.0",sh,good)&&new string?[]{null,"","x","AAAA"}.All(x=>!SelfUpdate.Signed("1.2.0",sh,x,pub)));
  string Two(string sig)=>$"{{\"tag_name\":\"v1.2.0\",\"assets\":[{{\"name\":\"{Zip}.sig\",\"browser_download_url\":\"{sig}\"}},{{\"name\":\"{Zip}\",\"browser_download_url\":\"{From}v1.2.0/{Zip}\",\"digest\":\"sha256:{sh}\"}}]}}";
  C("signature found only beside the release",SelfUpdate.Read(Two(From+"v1.2.0/"+Zip+".sig"),From)?.Signature==From+"v1.2.0/"+Zip+".sig"&&SelfUpdate.Read(Two("https://example.com/"+Zip+".sig"),From) is {Signature:null}); }
C("release without fingerprint refused",SelfUpdate.Read(Rel("v1.2.0",Zip,From+Zip,""),From)==null);
C("odd release refused",SelfUpdate.Read(Rel("latest",Zip,From+Zip,"sha256:"+sh),From)==null&&SelfUpdate.Read("{\"message\":\"Not Found\"}",From)==null&&SelfUpdate.Read(Rel("v2.0","other.zip",From+Zip,"sha256:"+sh),From)==null);
{ var dir=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"datahud-"+Guid.NewGuid().ToString("N")); var games=new SessionLog(dir); var at=new DateTime(2026,1,1); var idle=new Verdict(Level.Good,"x","");
  for(int i=0;i<20;i++) games.Add(N(gpu:8) with{Fps=140},idle,"LightGame",at.AddSeconds(i)); C("light game in a window isn't guessed",games.Current==null);
  for(int i=20;i<40;i++) games.Add(N(gpu:8) with{Fps=140},idle,"LightGame",at.AddSeconds(i),null,true); C("light full-screen game is recorded",games.Current?.App=="LightGame");
  for(int i=40;i<140;i++) games.Add(N(gpu:8) with{Fps=140},idle,"LightGame",at.AddSeconds(i)); games.Finish();
  for(int i=0;i<20;i++) games.Add(N(gpu:8) with{Fps=140},idle,"LightGame",at.AddMinutes(9).AddSeconds(i)); C("known game is recorded again",games.Current?.App=="LightGame"); games=new SessionLog(dir);
  for(int i=0;i<20;i++) games.Add(N(gpu:90) with{Fps=60},idle,"chrome",at.AddSeconds(i),null,true); C("full-screen video is not a game",games.Current==null); System.IO.Directory.Delete(dir,true); }
{ var dir=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"datahud-"+Guid.NewGuid().ToString("N")); var file=System.IO.Path.Combine(dir,"sessions.jsonl"); var at=new DateTime(2026,1,1); var idle=new Verdict(Level.Good,"x",""); var h=new SessionLog(dir){Keep=false};
  void Play(string app,int secs){for(int i=0;i<secs;i++){at=at.AddSeconds(1);h.Add(N(gpu:90) with{Fps=60},idle,app,at);}}
  Play("Big",200); C("history off: a game is still followed",h.Current?.App=="Big"); h.Finish(); C("history off: nothing is saved",h.Past.Count==0&&!System.IO.File.Exists(file));
  Play("Big",300); h.Keep=true; C("turned on during a game it counts from then",h.Current is {} c&&c.App=="Big"&&c.Start==at); Play("Big",90); h.Finish(); C("and saves only that part",h.Past.Count==1&&(h.Past[0].End-h.Past[0].Start).TotalSeconds==90&&System.IO.File.ReadAllLines(file).Length==1);
  Play("Big",100); h.Keep=false; h.Finish(); C("turned off during a game it isn't saved",h.Past.Count==1&&System.IO.File.ReadAllLines(file).Length==1); h.Keep=true;
  Play("Big",100); h.Skip(); Play("Big",300); C("a skipped game stays skipped",h.Current==null&&h.Past.Count==1&&h.Skipped=="Big"); Play("Other",20); C("another game is still saved",h.Current?.App=="Other"); h.Skip(); h.Forgive(); Play("Big",20); C("after it closed it is saved again",h.Current?.App=="Big");
  h.Skip(); h.Begin("Big",at); C("Save This Game undoes it",h.Current?.App=="Big"&&h.Skipped==""); System.IO.Directory.Delete(dir,true); }
foreach(var th in Theme.All.Append(Theme.Secret)) { var low=new System.Collections.Generic.List<string>(); void Read(string ink,string on,double need) { double c=Theme.Contrast(th[ink],th[on]); if(c<need) low.Add($"{ink} on {on} {c:0.0}"); }
  foreach(var on in new[]{"Back","Card","Raised","Tip","Lit"}) { Read("Text",on,7); Read("Dim",on,4.5); } foreach(var on in new[]{"Button","Danger"}) Read("Text",on,4.5);
  foreach(var ink in new[]{"Accent","AccentSoft","Cpu","Gpu","Ram","Game","Good","Info","Warn","High","Hot"}) Read(ink,"Card",4.5); foreach(var s in new[]{"Soft","Words"}) Read(s,"Card",7);
  double B(string ink,bool card)=>th.Behind().Min(p=>Theme.Contrast(th[ink],card?p.card:p.back)); void Scene(string ink,bool card,double need) { if(th.Motion!=null&&B(ink,card)<need) low.Add($"{ink} over the {(card?"cards":"scene")} {B(ink,card):0.0}"); }
  Scene("Text",false,7); Scene("Dim",false,4.5); Scene("Text",true,7); Scene("Dim",true,4.5); foreach(var ink in new[]{"Accent","Cpu","Gpu","Ram","Game","Good","Info","Warn","High","Hot"}) Scene(ink,true,4.5);
  C("theme "+th.Name+" is readable"+(low.Count>0?": "+string.Join(", ",low):""),low.Count==0); }
{ var at=Enumerable.Range(0,25).Select(i=>Logic.Drift(i*3)).ToList(); C("strip drifts a pixel at a time and comes back",at.Zip(at.Skip(1)).All(p=>Math.Abs(p.First.X-p.Second.X)+Math.Abs(p.First.Y-p.Second.Y)==1)&&at[0]==(0,0)&&at[8]==(0,0)&&at.All(p=>p.X is >=0 and <=2&&p.Y is >=0 and <=2)); }
C("glow rests only after ten cool minutes",Logic.Glow(0)==1&&Logic.Glow(9.9)==1&&Logic.Glow(10)<1);
{ bool ok=true; var rnd=new Random(3); for(int i=0;i<3000;i++) { double lo=rnd.NextDouble()*100,hi=lo+rnd.NextDouble()*60; bool z=i%2==0; var (a,b)=Logic.Fit(lo,hi,z?3:4,z?10:30,z); ok&=a<=lo&&b>=hi&&b-a>=(z?10:30)&&a>=0&&(b-a)<=Math.Max(z?10:30,(z?hi:hi-lo)*3)+1e-6; } C("chart scale always holds the data and stays close",ok); }
C("chart scale uses round numbers",Logic.Fit(57,85,4,30) is var ft&&ft.Min%5==0&&(ft.Max-ft.Min)%30==0&&Logic.Fit(0,7,3,10,true)==(0,10));
C("small graphs zoom in, but not too far",Logic.Zoom(5.1,5.2,"GHz") is var zg&&zg.Min>4&&zg.Max-zg.Min>0.7&&Logic.Zoom(3,8,"%")==(0,25)&&Logic.Zoom(0,99,"%")==(0,100)&&Logic.Zoom(0,40,"Mbps").Min==0&&Logic.Zoom(0,0,"Mbps").Max>0);
C("smoothing keeps gaps and level",Logic.Smooth(new double?[]{50,51,50,null,50}) is var sm&&sm[3]==null&&sm.Count==5&&sm.Where(x=>x!=null).All(x=>x>=50&&x<=51));
C("position survives saving",Spot.Named.All(n=>Spot.Read(n.At.Write())==n.At)&&Spot.Read(new Spot(false,0.3127,0.42).Write())==new Spot(false,0.3127,0.42));
C("odd position goes by the clock",new[]{null,"","x","taskbar","taskbar 7","taskbar NaN","screen 0.5","screen -1 0","screen a b"}.All(x=>Spot.Read(x)==Spot.Clock));
C("dropping near an end or the middle snaps",Logic.Share(110,100,900,20,true)==0&&Logic.Share(885,100,900,20,true)==1&&Logic.Share(510,100,900,20,true)==0.5&&Logic.Share(510,100,900,20,false)==0.5125&&Logic.Share(5,100,50,20,true)==1);
C("strip takes the first free gap",Logic.Gap(0,1000,200,new[]{(400.0,500.0),(0.0,150.0)})==156&&Logic.Gap(0,1000,300,new[]{(0.0,150.0),(400.0,500.0)})==506&&Logic.Gap(0,1000,600,new[]{(400.0,500.0)})==null&&Logic.Gap(0,1000,200,new (double,double)[0])==0&&Logic.Gap(0,300,200,new[]{(200.0,900.0)})==0);
{ bool ok=true; var rm=(0.0,0.0,2194.0,1194.0); foreach(var h in new[]{400.0,900,1180}) foreach(var x in new[]{8.0,900,1780}) foreach(var y in new[]{8.0,500,1146}) { var p=Logic.Beside(rm,(x,y,400,40),620,h); ok&=p.X>=0&&p.X+620<=2194&&p.Y>=0&&p.Y+h<=1194&&!(p.X<x+400&&p.X+620>x&&p.Y<y+40&&p.Y+h>y); } C("panel opens on the screen without covering the strip",ok); }
C("panel never fades away",Logic.Solid(0)==40&&Logic.Solid(-5)==40&&Logic.Solid(70)==70&&Logic.Solid(900)==100);
C("everyday apps are never taken for games",new[]{"SnippingTool","snippingtool","Notepad","excel","chrome"}.All(a=>!SessionLog.IsGame(a))&&SessionLog.IsGame("RuneLite")&&SessionLog.IsGame("League of Legends"));
// room on a full taskbar
{ var it=new (string,double)[]{("FPS",40),("CPU",40),("GPU",40),("RAM",40),("DOWN",40),("own",40)};
  C("nothing steps aside while there is room",Logic.Tuck(it,240,18).Count==0);
  C("the least important steps aside first",Logic.Tuck(it,239,18).SetEquals(new[]{"DOWN"})&&Logic.Tuck(it,190,18).SetEquals(new[]{"DOWN","RAM"}));
  C("temperatures always stay",Logic.Tuck(it,0,18) is var none&&!none.Contains("CPU")&&!none.Contains("GPU")&&none.Count==4);
  C("room ends at the last button left of the clock",Logic.Room(0,1000,new[]{(0.0,300.0),(1000.0,1100.0)})==700&&Logic.Room(0,1000,new (double,double)[0])==1000); }
// crumbs
C("every critter is drawn",Fun.All.Where(a=>Fun.IsCritter(a.Name)).All(a=>Sprites.Names.Contains(a.Name)&&Sprites.Whole(a.Name))&&Sprites.Names.All(n=>Fun.All.Any(a=>a.Name==n)));
{ string d=System.IO.Path.Combine(args[0],"fun"), file=System.IO.Path.Combine(d,Fun.Name); var f1=Fun.Load(d); for(int i=0;i<500;i++) f1.Earn(1); f1.Turn("Hamster",true); f1.Save();
  C("fun is off until someone turns it on",!f1.Playing&&f1.Crumbs==0&&f1.Critters.Count==0&&!f1.Uses("Hamster")&&!System.IO.File.Exists(file));
  f1.On.Clear(); f1.Start(0); C("turned on, there is a hamster and something odd now and then",f1.Has("Hamster")&&!f1.Has("Duck")&&f1.Critters.SequenceEqual(new[]{"Hamster"})&&f1.Uses(Fun.Antics)); f1.On.Clear();
  f1.Turn("Hamster",true); f1.Turn(Fun.Chaos,true); f1.Save(); var f2=Fun.Load(d); C("crumbs survive a restart",f2.Playing&&f2.Crumbs==15&&f2.Critters.SequenceEqual(new[]{"Hamster"})&&!f2.Uses(Fun.Chaos));
  f2.Stop(); f2.Save(); f2=Fun.Load(d); f2.Earn(50); C("turned off, everyone leaves and the crumbs stay",!f2.Playing&&f2.Crumbs==15&&f2.Critters.Count==0); f2.Start(9); C("turning it on again gives nothing extra",f2.Crumbs==15);
  System.IO.File.WriteAllText(file,"{\"Crumbs\":-5,\"On\":[null,\"x\"]}"); var f3=Fun.Load(d); C("odd crumbs are harmless",f3.Crumbs==0&&f3.Critters.Count==0);
  System.IO.File.WriteAllText(file,"nope"); var f4=Fun.Load(d); f4.Start(3); var f5=new Fun(); f5.Start(999); C("games already played give a head start",f4.Crumbs==60&&f5.Crumbs==300); }
{ var src=System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory.Split("tests")[0],"src","Logic.cs")); var titles=System.Text.RegularExpressions.Regex.Matches(src,"new\\(Level\\.\\w+, \"([^\"]+)\"").Select(m=>m.Groups[1].Value).Distinct().ToList();
  C($"every headline has a silly one ({titles.Count})",titles.Count>10&&titles.All(t=>Fun.Headline(t)!=t)); C("a real problem is still named in it",titles.Where(t=>t.Contains("Overheating")||t.Contains("Throttling")).All(t=>Fun.Headline(t).Contains(t.Split(' ').Last()))); }
C("every critter has acts, and nobody jumps when one starts or ends",Sprites.Names.All(Acts.Of.ContainsKey)&&Acts.Of.SelectMany(a=>a.Value).Concat(Acts.Any).All(a=>new[]{0.0,1}.All(p=>Acts.At(a.act,p) is var o&&Math.Abs(o.W-1)<0.01&&Math.Abs(o.H-1)<0.01&&Math.Abs(o.Turn%360)<0.5&&Math.Abs(o.Up)<0.5&&o.Solid>0.99)));
{ bool ok=true; foreach(var (w,h) in new[]{(480.0,900.0),(780,985),(480,420),(200,200)}) { double all=Loop.Length(w,h); var was=Loop.At(0,w,h); for(double s=1;s<=all+5;s++){ var at=Loop.At(s,w,h); double turn=Math.Abs(at.Turn-was.Turn)%360; ok&=Math.Sqrt(Math.Pow(at.X-was.X,2)+Math.Pow(at.Y-was.Y,2))<1.1&&Math.Min(turn,360-turn)<2.2&&at.X>=-0.01&&at.X<=w+0.01&&at.Y>=-0.01&&at.Y<=h+0.01; was=at; } ok&=Loop.At(100,w,h).Y==h&&Loop.At(-1,w,h).X<Loop.Bend; }
  C("the way around the panel has no jumps and stays inside",ok); C("small parts are drawn whole",new[]{"Cow","Ufo","Weed","Rocket"}.All(Sprites.Whole)); }
C("critters always have something to say",Sprites.Names.All(n=>Enumerable.Range(-20,60).All(i=>Fun.Say(n,new Sample(),i).Length>0&&Fun.Say(n,N(),i).Length<60)));
{ string d=System.IO.Path.Combine(args[0],"place"); var it=new Installer(d,"none"); System.IO.Directory.CreateDirectory(d); bool was=it.Desktop; it.Desktop=true; bool on=it.Desktop&&System.IO.File.Exists(System.IO.Path.Combine(d,"DataHUD.lnk")); it.Desktop=false; it.Desktop=false; C("desktop shortcut comes and goes",!was&&on&&!it.Desktop); }
// how a game went
{ var tr=new Trail(); int made=0; for(int i=0;i<20000;i++) { tr.Add(i<10000?100:50,null,60,i%2==0?double.NaN:70); made++; } double secs=tr.Minutes*60;
  C($"a long game keeps its shape in few points ({tr.Fps.Count})",tr.Whole&&tr.Fps.Count is >=120 and <Trail.Most&&Math.Abs(secs-20000)<=tr.Step&&tr.Fps[0]==100&&tr.Fps[^1]==50&&tr.Low.All(x=>x==-1)&&tr.Gpu.All(x=>x==70));
  var back=System.Text.Json.JsonSerializer.Deserialize<Trail>(System.Text.Json.JsonSerializer.Serialize(tr))!; C("it survives saving, in little room",back.Whole&&back.Fps.SequenceEqual(tr.Fps)&&back.Step==tr.Step&&System.Text.Json.JsonSerializer.Serialize(tr).Length<5000);
  C("damaged ones are not drawn",!new Trail().Whole&&!System.Text.Json.JsonSerializer.Deserialize<Trail>("{\"Step\":0,\"Fps\":null,\"Low\":[1]}")!.Whole);
  C("the game in the log has one",re.Past.Any(s=>s.Trail is {Whole:true} x&&x.Fps.Contains((short)120))); }
{ var d0=new DateTime(2026,1,1); Session P(string app,int day,double fps,double low,double cpu,int min=60)=>new(){App=app,Start=d0.AddDays(day),End=d0.AddDays(day).AddMinutes(min),AvgFps=fps,UsualLow=low,MaxCpu=cpu};
  var ps1=new[]{P("A",1,100,80,70),P("B",2,60,50,60),P("A",3,120,81,76),P("A",4,60,40,70,180)}; C("compared with the time before",Plays.Before(ps1,ps1[2])==ps1[0]&&Plays.Before(ps1,ps1[1])==null&&Plays.Before(ps1,ps1[3])==ps1[2]);
  var cm=Plays.Compare(ps1[2],ps1[0]); C("better, worse and the same",cm.Count==3&&cm[0]==("Average","+20 FPS",1)&&cm[1].Good==0&&cm[2].Good==-1&&cm[2].Text.StartsWith("+6"));
  var gm=Plays.Games(ps1); C("games are summed by time played",gm.Count==2&&gm[0].App=="A"&&gm[0].Times==3&&Math.Abs(gm[0].Average-80)<0.01&&gm[0].Minutes==300); C("lengths in words",Plays.Long(0.2)=="1 min"&&Plays.Long(59)=="59 min"&&Plays.Long(125)=="2 h 5 min"&&Plays.Long(119.7)=="2 h 0 min"); }
{ var lim=new Session{Limits=new(){["GPU at Full Power"]=700,["Running Smoothly"]=295,["Drive at its Limit"]=5,["x"]=-9}}; var h1=Plays.Held(lim); C("shares of a game",h1.Count==2&&h1[0].Title=="GPU at Full Power"&&Math.Abs(h1[0].Share-0.7)<1e-9&&Plays.Held(new Session()).Count==0&&Plays.Held(new Session{Limits=new()}).Count==0);
  var ap=new[]{new AppUse("Game",60,1,0),new AppUse("updater",31,1,0),new AppUse("DataHUD",40,1,0)};
  C("what else was going on",Plays.Meanwhile(new(Level.Warn,"CPU at its Limit",""),ap,"Game")==". Meanwhile: CPU at its Limit, updater using 31% CPU"&&Plays.Meanwhile(new(Level.Info,"GPU at Full Power",""),null,"Game")=="");
  C("the log keeps the shares",re.Past.Any(s=>s.Limits is {Count:>0} l&&l.Values.Sum()>500)); }
// readings that outlive an update
{ string d=System.IO.Path.Combine(args[0],"carry"); var old=Enumerable.Range(0,400).Select(i=>N(cpu:i%100) with{Fps=i,Cores=new[]{1.0,2},Drives=new(){["C:"]=40},Server="1.2.3.4",App="x"}).ToList();
  Carry.Save(d,old,"a",new(){1,null,3}); var k=Carry.Load(d); C("charts and peaks carry on after an update",k!=null&&k.Shape=="a"&&k.Peaks.SequenceEqual(new double?[]{1,null,3})&&k.History.Count is >=400 and <=405&&k.History[399].Fps==399&&k.History[399].Drives["C:"]==40&&k.History[399].Cores!.Length==2);
  C("peaks only return to the same numbers",Carry.Fits("a,b","a,b")&&Carry.Fits("a,b,c","a,b")&&Carry.Fits("a","a,b")&&!Carry.Fits("a,b","a,c")&&!Carry.Fits("ab","a")); C("no server address is kept",k!.History.All(s=>s.Server=="")&&old[0].Server=="1.2.3.4"); C("they are used only once",Carry.Load(d)==null);
  System.IO.File.WriteAllText(System.IO.Path.Combine(d,Carry.Name),"junk"); C("a damaged file is skipped",Carry.Load(d)==null&&!System.IO.File.Exists(System.IO.Path.Combine(d,Carry.Name))); }
// settings between versions
{ string file=System.IO.Path.Combine(args[0],"between.json"); System.IO.File.WriteAllText(file,"{\"Theme\":\"Aurora\",\"Opacity\":\"eighty\",\"TextSize\":115,\"FromTheFuture\":{\"a\":1}}"); var bs=Settings.Load(file);
  C("one unreadable setting doesn't reset the rest",bs.Theme=="Aurora"&&bs.TextSize==115&&bs.Opacity==null); bs.Save(); C("settings of a newer version are kept",System.IO.File.ReadAllText(file).Contains("FromTheFuture")&&Settings.Load(file).Theme=="Aurora"); }
C("themes have different names",Theme.All.Select(x=>x.Name).Distinct().Count()==Theme.All.Length&&Theme.Find("nope").Name=="Graphite"&&Theme.Find(null).Name=="Graphite");
Theme.Use("Neon"); C("theme recolors shared brushes",((System.Windows.Media.SolidColorBrush)Theme.Back).Color==Theme.Find("Neon")["Back"]&&((System.Windows.Media.SolidColorBrush)Theme.Status[Level.Hot]).Color==Theme.Now["Hot"]); Theme.Use(null);
{ var calm=N(gpu:50) with{Fps=100,FrameMs=10,FrameMsHigh=14}; Level[] Ev(Sample s)=>Logic.Events(s);
  C("lanes stay empty when nothing is wrong",Ev(N(gpu:10)).Skip(1).All(x=>x==Level.Good)&&Ev(new Sample()).All(x=>x==Level.Good));
  C("lanes mark both limits",Ev(calm with{CpuCoreMax=95,GpuLoad=50})[1]==Level.Warn&&Ev(calm with{GpuLoad=97,CpuCoreMax=20,CpuLoad=20})[2]==Level.Info&&Ev(calm with{CpuCoreMax=95,CpuLoad=20,GpuLoad=5})[1]==Level.Good);
  C("lanes mark stutter and slow ping",Ev(calm with{FrameMsHigh=40})[5]==Level.High&&Ev(calm)[5]==Level.Good&&Ev(calm with{Ping=120})[6]==Level.High&&Ev(calm with{Ping=40})[6]==Level.Good);
  C("lanes mark full memory and heat",Ev(calm with{RamUsed=31,RamTotal=32})[3]==Level.Warn&&Ev(calm with{CpuTemp=130})[0]==Level.Hot&&Ev(calm with{CpuThrottle=true})[0]==Level.Hot);
  var blip=Enumerable.Range(0,20).Select(i=>calm with{GpuLoad=i==9?99:50,CpuCoreMax=10,CpuLoad=10,FrameMsHigh=i==9?50:14}).ToList(); var story=Logic.Story(blip);
  C("one busy second is no limit, one stutter still shows",story.Count==20&&story.All(e=>e[2]==Level.Good)&&story[9][5]==Level.High&&story.Count(e=>e[5]!=Level.Good)==1); }
{ var all=Enumerable.Range(0,3600).Select(i=>(double?)(i==3000?900:10)).ToList(); Reach.Total=3600;
  foreach(var (s,n) in new[]{(60,60),(300,300),(900,300),(3600,300)}) { Reach.Seconds=s; C($"span {s} s has {n} points",Reach.Cut(all).Count==s&&Reach.Points==n&&Reach.Thin(Reach.Cut(all)).Count==n); }
  C("a spike survives an hour",Reach.Thin(all,true).Max()==900&&Reach.Thin(all).Max()<100&&Reach.Start=="1 Hour Ago");
  var a1=Reach.Thin(all,true).ToList(); all.Add(10); all.RemoveAt(0); Reach.Total++; var a2=Reach.Thin(all,true).ToList(); C("points don't change while they move",a1.Count(v=>v==900)==1&&a2.Count(v=>v==900)==1&&a2.IndexOf(900)==a1.IndexOf(900));
  var fresh=Enumerable.Range(0,900).ToList(); Reach.Restart(fresh); var few=new List<int>{1,2}; Reach.Restart(few); C("a fresh start keeps the last 5 seconds",fresh.SequenceEqual(new[]{895,896,897,898,899})&&few.Count==2);
  var si=new Since(); Raw Q(string l,double v)=>new(1,"S",l,"W",v,1,99,50); var q1=new List<Raw>{Q("a",9)}; si.Apply(q1); C("before a reset HWiNFO's own values stay",q1[0].Min==1&&q1[0].Max==99&&q1[0].Avg==50);
  si.Start(); foreach(var x in new[]{10.0,20,60}) { q1=new(){Q("a",x),Q("a",x+1)}; si.Apply(q1); } C("since the reset",q1[0].Min==10&&q1[0].Max==60&&q1[0].Avg==30&&q1[1].Max==61);
  q1=new(){Q("new",5),Q("a",30),Q("a",31)}; si.Apply(q1); C("a new sensor doesn't mix values up",q1[0].Min==5&&q1[0].Max==5&&q1[1].Max==60&&q1[2].Max==61); si.Start(); q1=new(){Q("a",7)}; si.Apply(q1); C("a second reset",q1[0].Max==7&&q1[0].Min==7);
  C("gaps stay gaps",Reach.Thin(Enumerable.Repeat((double?)null,50).ToList()).All(v=>v==null)); Reach.Seconds=77; C("unknown span is 5 minutes",Reach.Seconds==300&&Reach.Start=="5 Min Ago"&&Reach.Words=="Last 5 Minutes"); Reach.Total=0; }
{ Level[] L(Level heat,Level stutter)=>new[]{heat,Level.Good,Level.Good,Level.Good,Level.Good,stutter,Level.Good}; var many=Enumerable.Range(0,24).Select(i=>L(i%4==0?Level.Hot:Level.Good,i==5?Level.High:Level.Good)).ToList();
  var few=Logic.Settle(many.ToList(),12,0); C("a long span shows how much, not a solid bar",few.All(e=>e[0]==Level.Good)&&few.Take(12).All(e=>e[5]==Level.High)&&few.Skip(12).All(e=>e[5]==Level.Good)&&few.Count==24&&ReferenceEquals(Logic.Settle(many,1,0),many)); }
{ var calm=Enumerable.Repeat(10.0,300).ToList(); var one=calm.Append(400).ToList(); C("one huge stutter doesn't flatten the chart",Logic.Ceiling(calm)==10&&Logic.Ceiling(one)==50&&Logic.Ceiling(calm.Append(30).ToList())==30&&Logic.Ceiling(new double[0])==10); }
C("busiest app is steady",Logic.Busiest(new string?[]{"x","a","a","b","a","b","b","b",null,"b"},3) is var bz&&bz.Count==10&&bz[0]=="x"&&bz[1]=="a"&&bz[3]=="a"&&bz[6]=="b"&&bz[9]=="b"&&Logic.Busiest(new string?[0],3).Count==0);
C("glance words",Logic.HeatWord(50,80,92).Item1=="Nice and Cool"&&Logic.HeatWord(95,80,92).Item2==Level.Hot&&Logic.HeatWord(null,80,92).Item1=="Not Read"&&Logic.FpsWord(null,null).Item1=="No Game Open"&&Logic.FpsWord(140,20).Item2==Level.Warn&&Logic.FpsWord(140,95).Item1=="Very Smooth"&&Logic.RamWord(0.95).Item2==Level.High&&Logic.PingWord(null,"").Item1=="No Answer"&&Logic.PingWord(12,"Stable").Item1=="Fast");
{ Tcp.Link K(uint who,string ip,int port,bool listening=false)=>new(who,listening,System.Net.IPAddress.Parse(ip),port); var ip=System.Net.IPAddress.Parse("9.9.9.9"); uint[] me={7};
  var links=new[]{K(7,"0.0.0.0",0,true),K(7,"127.0.0.1",5000),K(7,"1.2.3.4",443),K(8,"5.5.5.5",43594),K(7,"9.9.9.9",43594),K(7,"9.9.9.8",7000)};
  C("game server is not a web page or another app",GameServer.Pick(links,me,null)?.ToString()=="9.9.9.9"&&GameServer.Pick(links.Take(4),me,null)==null);
  C("no guessing in games that use UDP",!GameServer.Listed("Marvel-Win64-Shipping",false)&&!GameServer.Listed("Game-WinGDK-Shipping",false)&&!GameServer.Listed("cs2",true)&&GameServer.Listed("OldGame",false)&&GameServer.Listed("RuneLite",true));
  { uint self=(uint)Environment.ProcessId; bool none=!Tcp.Udp(new[]{self}); bool local,open; using(var u=new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback,0)))local=Tcp.Udp(new[]{self}); using(var u=new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Any,0)))open=Tcp.Udp(new[]{self}); using var v=new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.IPv6Any,0)); C("an open UDP socket is seen",none&&!local&&open&&Tcp.Udp(new[]{self})&&!Tcp.Udp(new uint[]{4294967290})); }
  C("game server stays until it closes",GameServer.Pick(links.Reverse(),me,ip)!.Equals(ip)&&GameServer.Pick(links.Reverse(),me,System.Net.IPAddress.Parse("9.9.9.7"))?.ToString()=="9.9.9.8"&&GameServer.Pick(links,me,null,ip)?.ToString()=="9.9.9.8");
  C("Rocket League and Unreal logs name the server",GameLog.After("[1] DevNet: Browse: MENU_Main_p\n[2] DevNet: Browse: 9.9.9.9:9088/MENU_Main_p?Name=A\n",null)?.ToString()=="9.9.9.9"&&GameLog.After("LogNet: Browse: \"8.8.4.4:7796/Game/Maps/X\n",null)?.ToString()=="8.8.4.4");
  C("back in the menu there is no server",GameLog.After("Browse: MENU_Main_p?closed\n",ip)==null&&GameLog.After("Browse: /Game/Maps/Frontend\n",ip)==null&&GameLog.After("Browse: 9.9.9.9:1/x\nLog file closed, today\n",null)==null&&GameLog.After("other words\n",ip)!.Equals(ip)&&GameLog.After("Browse: 127.0.0.1:7777/x\n",null)==null);
  C("where games keep their log",GameLog.Places("RocketLeague","D","L")[0].EndsWith("Launch.log")&&GameLog.Places("FortniteClient-Win64-Shipping","D","L").Contains(System.IO.Path.Combine("L","FortniteGame","Saved","Logs","FortniteGame.log"))&&GameLog.Places("PortalWars-Win64-Shipping","D","L")[0]==System.IO.Path.Combine("L","PortalWars","Saved","Logs","PortalWars.log"));
  string lol="2026-01-02T10-00-00: started\nwords, words\n20000,X,1,2,3,4,0,5,50,0,0,0,0\n30000,X,1,2,3,4,0,5,47,0,0,0,0\n400"; var at=new DateTime(2026,1,2,10,0,0);
  var two=ProcList.Group(new[]{new Proc(7,"edge",1,2,2,60,1,0,3,10,32),new Proc(8,"Edge",2,5,5,70,1,1,4,20,32),new Proc(9,"x",1,1,1,0,0,0,1,1,32)});
  C("an app's processes add up",two.Count==2&&two[0] is {Count:2,Id:8,Cpu:3,Private:7,Gpu:100,Threads:7,Handles:30,Priority:32}&&two[1].Count==1);
  C("where a process was started from",ProcList.FileOf(new Proc(Environment.ProcessId,System.Diagnostics.Process.GetCurrentProcess().ProcessName,0,0,0,0,0,0,0,0,0))==Environment.ProcessPath&&ProcList.FileOf(new Proc(Environment.ProcessId,"other",0,0,0,0,0,0,0,0,0))==null&&ProcList.SearchFor(new Proc(1,"a&b",0,0,0,0,0,0,0,0,0)).EndsWith("a%26b%20Windows%20process"));
  C("why a service stopped",WindowsFacts.Why(1066,7)=="Its own error 7"&&WindowsFacts.Why(5,0).Length>5&&WindowsFacts.Search("O'Neil")==null&&WindowsFacts.Search("A B")!.Contains("Data='A B'"));
  C("one kind of error can be found again",WindowsFacts.Search("O'Neil",7)==null&&WindowsFacts.Search("",7)==null&&WindowsFacts.Read().Events.All(e=>{ using var r=new System.Diagnostics.Eventing.Reader.EventLogReader(new System.Diagnostics.Eventing.Reader.EventLogQuery("System",System.Diagnostics.Eventing.Reader.PathType.LogName,WindowsFacts.Search(e.Provider,e.Id)!){ReverseDirection=true}); using var x=r.ReadEvent(); return x!=null&&x.Id==e.Id&&x.TimeCreated>=e.Last; }));
  { var c=new System.Diagnostics.PerformanceCounter("Processor Information","% Processor Utility","_Total",true); var g=new Sensors("none",false); double far=0; g.Read(); c.NextValue(); for(int i=0;i<3;i++){ System.Threading.Thread.Sleep(1000); var a=g.Read(); var b=Math.Clamp(c.NextValue(),0,100); far=Math.Max(far,Math.Abs(a.CpuLoad!.Value-b)); if(a.Cores!.Length!=Environment.ProcessorCount||a.DiskRate==null||a.NetDown==null||a.CpuClock is not >0.1) far=99; } C($"readings taken together match Windows' own, {far:0.0} apart",far<2); }
  { System.Drawing.Rectangle R(int x,int y,int w,int h)=>new(x,y,w,h); var room=R(-2194,0,2194,1190);
    C("a window let go near an edge or another window lines up", Logic.Snap(R(-2185,300,600,700),new[]{R(0,0,1,1)},room)==(-2194,300) && Logic.Snap(R(-1570,309,600,700),new[]{R(-2194,300,618,700)},room)==(-1570,300) && Logic.Snap(R(-1200,220,600,700),new[]{R(-2194,300,618,700)},room)==(-1200,220));
    var one=R(100,100,600,900); var sc=new[]{R(0,0,2194,1190),room}; var got=new List<System.Drawing.Rectangle>(); for(int i=0;i<6;i++) got.Add(Logic.FreeSpot(one,got.ToList(),sc));
    C("six new windows never cover each other and stay on a screen", got[0]==one && got.All(a=>got.Count(b=>b.IntersectsWith(a))==1 && sc.Any(s=>s.Contains(a))));
    var many=got.ToList(); for(int i=0;i<4;i++) many.Add(Logic.FreeSpot(one,many.ToList(),sc)); C("with every screen full a new window still opens", many.Count==10 && many[^1].Width==600);
    C("a window's size stays usable", Logic.WindowSize(0)==0.5 && Logic.WindowSize(9)==1.6 && Logic.WindowSize(double.NaN)==1); }
  C("without a choice the theme goes with Windows", Theme.Find(Theme.Standard(true)).Name=="Light" && Theme.Find(Theme.Standard(false)).Name=="Graphite");
  { var w=new GameWatch(); IReadOnlySet<string> Now(params string[] n)=>n.ToHashSet(); bool Say(string? rec,params string[] n){ bool r=false; for(int i=0;i<3;i++) r=w.Look(rec,Now(n)); return r; }
    C("no game, no game windows", !Say(null,"chrome") && !Say(null));
    C("they open with the recording and stay while the game runs in the background", Say("Game","chrome","Game") && Say(null,"chrome","Game"));
    w.Look(null,Now("chrome")); C("one missed look doesn't close them", w.On && w.Look(null,Now("Game")));
    C("they close with the game and stay closed", !Say(null,"chrome") && !Say(null,"chrome","Game"));
    C("a game that restarts right away opens them again", Say("Game","Game") && !Say("Game","chrome") && Say("Game","Game"));
    var q=new GameWatch(); var both=Now("Game"); q.Look("Game",both,_=>true); bool first=q.Look("Game",both,_=>false), second=q.Look("Game",both,_=>false), back=q.Look("Game",both,_=>true);
    C("they close two seconds after the game's window, though its program is still ending", first && !second && back);
    C("without an answer about windows the list of programs decides", q.Look("Game",both,_=>null) && q.Look("Game",Now(),_=>null));
    C("a program without a window is told apart", GameWatch.HasWindow("no such program") != true);
    C("another game takes over", Say("Other","Other","Game") && !Say("Other","Game")); }
  C("League's own ping, only while it is new",GameLog.League(lol,at.AddSeconds(35))==47&&GameLog.League(lol,at.AddSeconds(90))==null&&GameLog.League("",at)==null);
  C("ping measured by the game itself",Logic.StripPing(new Sample{GamePing=47,ServerOf="League of Legends"}).Tip.Contains("measured by League"));
  var gs=new GameServer(); gs.Look("",_=>5); C("no game, no game ping",gs.Ping==null&&gs.Name=="");
  using var ear=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,0); ear.Start(); using var end=new System.Net.Sockets.TcpClient(); end.Connect(System.Net.IPAddress.Loopback,((System.Net.IPEndPoint)ear.LocalEndpoint).Port);
  var mine=Tcp.Read().Where(l=>l.Owner==Environment.ProcessId).ToList(); C("Windows' own list is read right",mine.Any(l=>l.Listening)&&mine.Any(l=>!l.Listening&&l.To.Equals(System.Net.IPAddress.Loopback)&&l.Port==((System.Net.IPEndPoint)ear.LocalEndpoint).Port));
  var on=new Sample{Ping=6,GamePing=36.4,Server="world.example.com",ServerOf="Game",PingOn=true,Played=true}; var pg=Logic.StripPing(on); C("in a game the strip shows the game's ping",pg.Value=="36"&&pg.Label=="PING"&&pg.Tip.Contains("world.example.com")); var ph=Logic.StripPing(on with{GamePing=null}); C("a game that hides its server gets a word and no number",ph.Value=="STABLE"&&ph.Label=="INTERNET"&&ph.Tip.StartsWith("Game ping: unknown, Game")&&ph.Tip.Contains("can't be read")&&ph.Tip.Contains("\nInternet ping: 6 ms")); var pn=Logic.StripPing(new Sample{Ping=6,PingOn=true}); C("without a game the strip shows the internet ping",pn.Value=="6"&&pn.Label=="PING"&&Logic.StripPing(new Sample{PingOn=true}) is {Value:"–"} lost&&lost.Tip.Contains("no answer")); C("a program that only might be a game keeps the internet ping",Logic.StripPing(on with{GamePing=null,Played=false}) is {Value:"6",Label:"PING"}); PingHealth Ph(params double?[] x){var h=new PingHealth();foreach(var v in x)h.Add(v);return h;} double?[] Many(int k,double? v)=>System.Linq.Enumerable.Repeat(v,k).ToArray(); string Wd(params double?[] x)=>Ph(x).Now().Word;
  C("one lost or late ping says nothing",Wd(6,null,7,6)=="Stable"&&Wd(6,6,200,6,6)=="Stable"&&Wd(6,6,6,6,6,6,200,200)=="Stable"); C("drops, spikes, slow and down",Wd(6,null,7,null,6)=="Drops"&&Wd(6,6,90,6,90,6,6,90)=="Spikes"&&Wd(120,125,118)=="Slow"&&Wd(6,6,null,null,null)=="Down"); C("a high but normal wobble isn't a spike",Wd(150,170,200,150,190,160,180,155)=="Slow"); C("no answer ever isn't Down",Wd(null,null,null,null)==""&&Wd()==""); C("trouble is over after a minute",Wd(new double?[]{null,6,null}.Concat(Many(30,6)).ToArray())=="Stable"&&Wd(Many(30,6).Concat(Many(30,120)).ToArray())=="Slow");
  var drop=Ph(6,null,6,null,6).Now(); var fine=Ph(1,1,1).Now(); var gd=Logic.StripPing(on with{GameHealth=drop,NetHealth=fine}); C("a game server that drops",gd.Value=="36"&&gd.Label=="PING LOSS"&&Logic.StripPing(on with{GamePing=null,Played=false,NetHealth=Ph(6,6,90,6,90,6,6,90).Now()}).Label=="PING SPIKES"&&gd.Bad&&gd.Tip.Contains("2 of the last 5 pings got lost")&&gd.Tip.Contains("probably the game's server"));
  var nd=Logic.StripPing(on with{GamePing=null,NetHealth=drop,RouterHealth=drop}); C("the router is blamed when it drops too",nd.Value=="DROPS"&&nd.Bad&&nd.Tip.Contains("Wi-Fi")); C("otherwise the provider",Logic.StripPing(on with{GamePing=null,NetHealth=drop,RouterHealth=fine}).Tip.Contains("provider")&&!Logic.StripPing(on with{GamePing=null,NetHealth=drop,RouterHealth=Ph(null,null,null).Now()}).Tip.Contains("router"));
  C("one lost ping keeps the last number",Logic.StripPing(new Sample{NetHealth=Ph(6,7,null).Now(),PingOn=true}) is {Value:"7",Label:"PING",Bad:false}); C("internet down outside a game",Logic.StripPing(new Sample{NetHealth=Ph(6,null,null,null).Now(),PingOn=true}) is {Value:"DOWN",Label:"INTERNET"}); C("glance follows the last minute",Logic.PingWord(null,"Stable").Item1=="Fine"&&Logic.PingWord(6,"Drops").Item1=="Dropping Out"&&Logic.PingWord(null,"").Item1=="No Answer"&&Logic.PingWord(6,"Spikes").Item2==Level.Warn); var used=new System.Collections.Generic.List<string>(); string First(string front,params string[] seen){Logic.LastUsed(used,front,seen);return used[0];} C("the ping follows the game that was last clicked",First("RuneLite","Slay")=="RuneLite"&&First("","Slay","Slay")=="RuneLite"&&First("Slay","Slay")=="Slay"&&First("","Slay")=="Slay"&&First("RuneLite","Slay")=="RuneLite"&&used.Count==2); C("without one a full-screen game counts, and four are kept",new System.Collections.Generic.List<string>() is var u2&&System.Linq.Enumerable.Range(0,6).All(n=>{Logic.LastUsed(u2,"","G"+n);return u2[0]=="G0";})&&u2.Count==4);
  C("numbers show on chosen monitors",Logic.ShowOn(new[]{"m","a","b"},true,new string[0]).Count==3&&string.Join(",",Logic.ShowOn(new[]{"m","a","b"},true,new[]{"a"}))=="m,b"&&string.Join(",",Logic.ShowOn(new[]{"m","a"},true,new[]{"m"}))=="a");
  { var mons=new[]{"m","a"}; var none9=new string[0]; var pick=Logic.PickMonitor(mons,true,true,none9,"m"); C("a tick turns one monitor off",pick.Show&&string.Join(",",pick.Off)=="m"); pick=Logic.PickMonitor(mons,true,true,new[]{"m"},"a"); C("turning off the last monitor hides the numbers and remembers it",!pick.Show&&string.Join(",",pick.Off)=="m"); pick=Logic.PickMonitor(mons,false,true,none9,"a"); C("a tick while hidden shows them on that monitor only",pick.Show&&string.Join(",",pick.Off)=="m"); pick=Logic.PickMonitor(mons,true,false,none9,"a"); C("a tick adds to main monitor only",pick.Show&&pick.Off.Count==0); pick=Logic.PickMonitor(mons,true,true,new[]{"z"},"m"); C("an unplugged monitor keeps its choice",string.Join(",",pick.Off)=="z,m");
    System.Drawing.Rectangle Q(int l,int t2)=>new(l,t2,1920,1080); string N3(params System.Drawing.Rectangle[] r)=>string.Join(",",Logic.MonitorNames(r)); C("monitors are named by where they stand",N3(Q(0,0),Q(-1920,100))=="Right Monitor,Left Monitor"&&N3(Q(0,0),Q(0,-1080))=="Bottom Monitor,Top Monitor"&&N3(Q(0,0),Q(1920,0),Q(-1920,0))=="Middle Monitor,Right Monitor,Left Monitor"&&N3(Q(0,0),Q(1920,0),Q(0,1080))=="Top Left Monitor,Top Right Monitor,Bottom Left Monitor");
    C("odd monitor layouts get clear names",N3(Q(0,0),Q(1920,1080))=="Left Monitor,Right Monitor"&&N3(Q(0,0),Q(700,1080))=="Top Monitor,Bottom Monitor"&&N3(Q(0,0),Q(0,1080),Q(0,-1080))=="Middle Monitor,Bottom Monitor,Top Monitor"
      &&N3(Q(0,0),Q(1920,0),Q(0,1080),Q(1920,1080))=="Top Left Monitor,Top Right Monitor,Bottom Left Monitor,Bottom Right Monitor"&&N3(Q(0,0),Q(-960,-1080),Q(960,-1080))=="Bottom Middle Monitor,Top Left Monitor,Top Right Monitor"
      &&N3(Q(1920,0),Q(0,0),Q(3840,0),Q(5760,0))=="Monitor 2 from Left,Monitor 1 from Left,Monitor 3 from Left,Monitor 4 from Left"&&N3(Q(0,0))=="Monitor 1 from Left");
    var rnd=new Random(7); bool one=true; for(int i=0;i<3000;i++){ var r=Enumerable.Range(0,rnd.Next(1,11)).Select(_=>Q(rnd.Next(-3,4)*960,rnd.Next(-3,4)*540)).Distinct().ToArray(); var n=Logic.MonitorNames(r); one&=n.Distinct().Count()==r.Length&&Logic.MonitorOrder(r).Order().SequenceEqual(Enumerable.Range(0,r.Length)); } C("no two monitors ever share a name",one);
    C("monitors are listed top row first, from the left",string.Join(",",Logic.MonitorOrder(new[]{Q(1920,1080),Q(1920,0),Q(0,1080),Q(0,0)}))=="3,1,2,0"&&string.Join(",",Logic.MonitorOrder(new[]{Q(0,0),Q(-1920,0)}))=="1,0"); }
  C("numbers never vanish with the monitors",string.Join(",",Logic.ShowOn(new[]{"m"},true,new[]{"m"}))=="m"&&string.Join(",",Logic.ShowOn(new[]{"m","a"},false,new[]{"m"}))=="m"&&Logic.ShowOn(new string[0],true,new[]{"m"}).Count==0);
  C("numbers end left of the weather by the clock",Logic.End(1600,new[]{(0.0,700.0),(1380.0,1590.0)},(1380,1590))==1380&&Logic.End(1600,new[]{(0.0,700.0),(1380.0,1590.0),(1400.0,1500.0)},(1380,1590))==1380);
  C("weather on the left end changes nothing",Logic.End(1600,new[]{(0.0,200.0),(700.0,1200.0)},(0,200))==1600&&Logic.End(1600,new[]{(0.0,700.0)},null)==1600&&Logic.End(1600,new (double,double)[0],(1380,1590))==1600);
  C("the weather is found on a monitor with another scale",Logic.Scaled(1650,0,1920,0,2880)==2475&&Logic.Scaled(-270,-1920,0,-2880,0)==-405&&Logic.Scaled(3000,0,3840,0,3840)==3000&&Logic.Scaled(5,0,0,0,9)==5);
  C("a desktop that draws a few frames is no game",!Logic.ShowsFps(3,false)&&Logic.ShowsFps(3,true)&&Logic.ShowsFps(60,false)&&!Logic.ShowsFps(0,true)&&!Logic.ShowsFps(null,true));
  { var st=new Settings{Position=new Spot(false,0.5,0).Write()}; bool same=st.SpotOn("a")==new Spot(false,0.5,0)&&st.SpotOn("b")==st.SpotOn("a"); st.Positions=new(){["a"]=Spot.Clock.Write(),["c"]="nonsense"}; C("each monitor keeps its own spot",same&&st.SpotOn("a")==Spot.Clock&&st.SpotOn("b")==new Spot(false,0.5,0)&&st.SpotOn("c")==Spot.Clock); }
  C("only Windows' own app shortcuts lead somewhere",HwinfoSetup.LeadsTo(Environment.ProcessPath!)==""&&HwinfoSetup.LeadsTo(@"C:\no such file.exe")=="");
  C("a very old HWiNFO64 is noticed, a slightly old one isn't",Logic.FarBehind("6.40-4330","8.70")&&Logic.FarBehind("7.72-5355","8.70")&&!Logic.FarBehind("8.52-5900","8.70")&&!Logic.FarBehind("8.70-6150","8.70")&&!Logic.FarBehind(null,"8.70")&&!Logic.FarBehind("6.40",null)&&!Logic.FarBehind("","8.70"));
  C("numbers dragged to another monitor leave the old one",string.Join(",",Logic.MoveMonitor(new[]{"m","a"},true,new string[0],"a","m"))=="a"&&string.Join(",",Logic.MoveMonitor(new[]{"m","a"},true,new[]{"m"},"a","m"))=="a"&&string.Join(",",Logic.MoveMonitor(new[]{"m","a","b"},false,new[]{"z"},"m","b"))=="z,m,a");
  C("a drag whose release got lost ends by itself",Logic.DragOver(1500,false)&&!Logic.DragOver(1500,true)&&!Logic.DragOver(300,false));
  C("numbers stay over games on one monitor only",Logic.StaysOver(null,1,true,false)&&!Logic.StaysOver(null,2,true,false)&&!Logic.StaysOver(null,1,false,false)&&!Logic.StaysOver(null,1,true,true)&&!Logic.StaysOver(false,1,true,false)&&Logic.StaysOver(true,2,true,false)&&!Logic.StaysOver(true,1,true,true));
  C("older setting for games is kept",Logic.Chosen(null,false)==null&&Logic.Chosen(null,true)==true&&Logic.Chosen(false,true)==false);
  C("the ping server's city",PingPlace.CityOf("fl=1\nip=1.2.3.4\ncolo=DEN\nloc=US\n")=="Denver"&&PingPlace.CityOf("colo=ZZZ")==""&&PingPlace.CityOf("<html>")==""&&Logic.StripPing(new Sample{Ping=6,PingCity="Denver"}).Tip.Contains("near Denver"));
  C("name of the drawing app",Logic.DrawnBy("PresentMon [RuneLite.exe]")=="RuneLite"&&Logic.DrawnBy("PresentMon")==null&&Logic.DrawnBy("PresentMon [a]b]")=="a]b"); }
{ Proc P(long id,string n,double cpu)=>new(id,n,cpu,0,0,0,0,0,1,1,8); var all=new[]{P(5,"b",1),P(3,"a",1),P(9,"chrome",7)};
  C("processes sort and search",ProcList.Pick(all,"",p=>p.Cpu,false).Select(p=>p.Id).SequenceEqual(new long[]{9,3,5})&&ProcList.Pick(all," CHR ",p=>p.Cpu,false).Count==1&&ProcList.Pick(all,"5",p=>p.Cpu,true).Single().Id==5);
  C("priorities use Windows' words",DeepReader.Priority(8)=="Normal"&&DeepReader.Priority(6)=="Below Normal"&&DeepReader.Priority(13)=="High"&&DeepReader.Priority(24)=="Realtime"&&DeepReader.Priority(4)=="Low");
  C("rates stay short",Panel.Many(43512).n=="43.5"&&Panel.Many(43512).u=="K/s"&&Panel.Many(0).n=="0"&&Panel.Many(2.04).n=="2.0"&&Panel.Many(2.5e6).u=="M/s"); }
Console.WriteLine("failures "+bad);
