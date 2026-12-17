using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Markup;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Shapes;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using Path=System.IO.Path;
using Brush=System.Windows.Media.Brush;

class Studio {
 Window w,mini;Settings cfg;string id,tab="Script",latest="正在等待发言",mode,arg,editNotesStatus;bool working,editing,playing,expand,preview;Meeting active;
 MediaPlayer player=new MediaPlayer();double duration;float[] peaks;DispatcherTimer tick=new DispatcherTimer();
 T N<T>(string k)where T:class{return w.FindName(k) as T;}
 Button B(string s){return N<Button>(s);}
 TextBox E(string s){return N<TextBox>(s);}
 TextBlock T(string s){return N<TextBlock>(s);}
 StackPanel feed{get{return N<StackPanel>("Feed");}}
 Canvas wave{get{return N<Canvas>("Wave");}}
 static Brush Color(string s){return (Brush)new BrushConverter().ConvertFromString(s);}
 static TextBlock Label(string s,double size,string c,bool bold=false){
  return new TextBlock{Text=s,FontSize=size,Foreground=Color(c),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
 }
 static StackPanel Row(){return new StackPanel{Orientation=Orientation.Horizontal};}
 static void Show(UIElement c,bool v){c.Visibility=v?Visibility.Visible:Visibility.Collapsed;}
 void Say(string msg){T("Foot").Text=msg;T("Foot").ToolTip=msg;}
 void On(string s,Action action){B(s).Click+=(a,b)=>Safe(action);}
 void Safe(Action fn){try{fn();}catch(Exception e){Say(e.GetBaseException().Message);}}
 static void Shot(FrameworkElement e,string path){
  e.UpdateLayout();if(e is Window)e=(FrameworkElement)((Window)e).Content;e.UpdateLayout();var pic=new RenderTargetBitmap((int)e.ActualWidth*2,(int)e.ActualHeight*2,192,192,PixelFormats.Pbgra32);var dv=new DrawingVisual();using(var dc=dv.RenderOpen()){dc.DrawRectangle(new VisualBrush(e){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(0,0,e.ActualWidth,e.ActualHeight)},null,new Rect(0,0,e.ActualWidth,e.ActualHeight));}pic.Render(dv);
  var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(pic));using(var f=File.Open(Store.Local(path),FileMode.CreateNew))png.Save(f);
 }
 public Studio(string m,string a){mode=m;arg=a;preview=m=="--preview";}
 public void Run(){
  using(var x=typeof(Studio).Assembly.GetManifestResourceStream("Desk.xaml"))w=(Window)XamlReader.Load(x);
  w.Width=Math.Min(w.Width,SystemParameters.WorkArea.Width);w.Height=Math.Min(w.Height,SystemParameters.WorkArea.Height);
  System.Windows.Shell.WindowChrome.SetWindowChrome(w,new System.Windows.Shell.WindowChrome{CaptionHeight=0,ResizeBorderThickness=new Thickness(5),GlassFrameThickness=new Thickness(0),CornerRadius=new CornerRadius(0)});
  cfg=Store.Load();
  On("Close",()=>w.Close());On("Min",()=>w.WindowState=WindowState.Minimized);
  Action maximize=()=>w.WindowState=w.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;
  On("Max",maximize);On("Compact",Compact);
  N<DockPanel>("Drag").MouseLeftButtonDown+=(s,e)=>{if(e.ClickCount==2)maximize();else w.DragMove();};
  On("StartMain",()=>Begin(null,null));On("New",()=>Open(null));On("Import",Import);On("Batch",Analyze);On("Record",()=>Begin(null,null));On("Pause",Pause);On("Stop",Stop);
  On("WebUI",WebOptions);
  On("Config",Options);On("Play",Play);On("Person",Enroll);On("Edit",Edit);
  On("Notes",()=>{if(editing)Edit();Do(()=>{string file=Minutes.Make(id,cfg,null);Minutes.Html(id);return Minutes.Status(Store.Read(file))+"。请对照原文核对。";},true);});
  On("Export",()=>{if(editing)Edit();Do(()=>{
   string file=Store.Export(id,"docx");Store.Export(id,"pdf");
   bool hasNotes=Store.ReadNotes(id).Text!="";if(hasNotes)Minutes.Html(id);
   string label=Path.GetFileName(file).StartsWith(Minutes.Unprocessed+"-",StringComparison.Ordinal)?"（未处理）":"";
   return "已导出"+label+" Word 和 PDF"+(hasNotes?" 及手机版 HTML":"")+"，可打开文件夹查看。";
  },false);});
  foreach(string k in new[]{"Script","Summary","Translation"})On(k,()=>Switch(k));
  On("Folder",()=>Process.Start("explorer.exe","\""+(id==null?Store.Base:Store.D(id))+"\""));
  E("Search").TextChanged+=(s,e)=>Reload();
  player.MediaEnded+=(s,e)=>ResetPlay();player.MediaFailed+=(s,e)=>{ResetPlay();Say("音频无法播放");};
  wave.SizeChanged+=(s,e)=>Wave();wave.MouseLeftButtonDown+=(s,e)=>{if(id!=null&&!working&&duration>0){if(!playing)Play();player.Position=TimeSpan.FromSeconds(duration*e.GetPosition(wave).X/wave.ActualWidth);}};
  tick.Interval=TimeSpan.FromMilliseconds(240);tick.Tick+=(s,e)=>Pulse();tick.Start();
  w.Closing+=(s,e)=>{if(active!=null||working||!Leave()){e.Cancel=true;Say("请先结束录音或等本机任务完成。");return;}tick.Stop();if(mini!=null){mini.Tag=true;mini.Close();}player.Close();};
  w.Loaded+=(s,e)=>{
   Artwork();Open(null);
   if(mode=="--record")Begin(arg,null);
   if(preview)w.Dispatcher.BeginInvoke(new Action(()=>{
    try{
     w.UpdateLayout();Shot(w,arg+"-home.png");
     var key=Store.Ids().FirstOrDefault();
     if(key!=null){Open(key);Shot(w,arg+"-session.png");Switch("Summary");Shot(w,arg+"-notes.png");}
     Compact();Shot(mini,arg+"-mini.png");if(id!=null){active=new Meeting(id,cfg);active.level=42;latest="王莉    今天确定采用第二版首页，下周先在内部试用。";T("Clock").Text="00:12:08";SyncMini();Shot(mini,arg+"-live-demo.png");ToggleCaption();Shot(mini,arg+"-caption-demo.png");active=null;}
    }finally{w.Close();}
   }),DispatcherPriority.ApplicationIdle);
  };
  if(preview){w.Opacity=0;w.ShowInTaskbar=false;}
  new Application().Run(w);
 }
 bool Leave(){return !editing||MessageBox.Show(w,"未保存校订，仍要离开吗？","校订",MessageBoxButton.YesNo)==MessageBoxResult.Yes;}
 void Lock(){
  bool live=active!=null,has=id!=null;
  foreach(var n in new[]{"Actions","History","Config","Right","Controls","Folder"})N<FrameworkElement>(n).IsEnabled=!working;
  Show(N<FrameworkElement>("Right"),has&&!live);Show(N<FrameworkElement>("Controls"),has&&!live);
  B("Notes").Content=cfg.port==0?"规则摘录":"整理纪要";
  Show(B("Record"),false);Show(N<Border>("Strip"),has);N<StackPanel>("Welcome").Margin=new Thickness(0,0,0,45);Show(B("Pause"),live);Show(B("Stop"),live);Show(B("Play"),has&&!live&&duration>0);
  Show(N<FrameworkElement>("Welcome"),!has);B("Compact").IsEnabled=!working||live;
  E("Title").IsReadOnly=has;B("Record").IsEnabled=!working;
  B("Pause").IsEnabled=live&&active.opt.source!="文件";
  B("Play").IsEnabled=!working;
  wave.Cursor=duration>0&&!live?Cursors.Hand:Cursors.Arrow;
 }
 void Reload(){
  string query=E("Search").Text.Trim();Show(T("Hint"),query.Length==0);var p=N<StackPanel>("History");p.Children.Clear();
  foreach(var key in Store.Ids()){
   string title;try{title=Store.Title(key);}catch{continue;}
   if(query!=""&&title.IndexOf(query,StringComparison.OrdinalIgnoreCase)<0)continue;
   var s=new StackPanel{Width=171};var h=Label(title,13,key==id?"#4C3662":"#383341",true);h.TextWrapping=TextWrapping.NoWrap;h.TextTrimming=TextTrimming.CharacterEllipsis;
   s.Children.Add(h);var date=Label(key.Substring(4,2)+" 月 "+key.Substring(6,2)+" 日     "+key.Substring(9,2)+":"+key.Substring(11,2),12,"#827989");date.Margin=new Thickness(0,6,0,0);s.Children.Add(date);
   var b=new Button{Content=s,Padding=new Thickness(10,10,10,10),HorizontalAlignment=HorizontalAlignment.Stretch,Background=key==id?Color("#E7E2EE"):Brushes.Transparent,Margin=new Thickness(0,1,0,1),ToolTip=title};b.Click+=(u,v)=>Safe(()=>Open(key));p.Children.Add(b);
  }
  if(p.Children.Count==0){var t=Label(query==""?"还没有会议记录":"没有匹配的标题",13,"#857D90");t.Margin=new Thickness(6,11,0,0);p.Children.Add(t);}
 }
 void Open(string key){
  if(!Leave())return;editing=false;ResetPlay();player.Close();id=key;duration=0;peaks=null;
  E("Title").Text=key==null?DateTime.Now.ToString("M 月 d 日")+"的会议":Store.Title(id);
  T("State").Text=key==null?"本机就绪":Store.State(key);N<Ellipse>("Dot").Fill=Color("#50927F");
  T("Detail").Text=key==null?cfg.source+"    ·    "+(cfg.engine=="自动"?"自动选择模型":Models.Label(cfg.engine))+"    ·    "+(cfg.port==0?"规则摘录 · 未处理":"本机 AI"):id.Substring(0,4)+" 年 "+id.Substring(4,2)+" 月 "+id.Substring(6,2)+" 日     "+id.Substring(9,2)+":"+id.Substring(11,2)+"    ·    本机记录";
  if(key!=null){
   string file=Store.P(id,"录音.wav");
   if(File.Exists(file)){
    using(var f=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite)){
     duration=Math.Max(0,(f.Length-44)/32000.0);peaks=new float[165];byte[] buf=new byte[1024];
     for(int i=0;i<peaks.Length;i++){f.Position=44+2*((f.Length-44)/2*i/peaks.Length);int count=f.Read(buf,0,buf.Length);for(int j=0;j+1<count;j+=2)peaks[i]=Math.Max(peaks[i],Math.Abs(BitConverter.ToInt16(buf,j)/32768f));}
    }
   }
  }
  T("Clock").Text=Store.Time((int)(duration*1000));Lock();Reload();Switch("Script");Wave();
  Say(key==null?"可编辑上方标题，也可导入已有的 WAV 文件。":"点击波形回听，或校订发言人和原文。");
 }
 void Switch(string k){
  if(!Leave())return;editing=false;tab=k;B("Edit").Content="校订";Show(E("Editor"),false);Show(N<ScrollViewer>("Scroll"),true);
  foreach(string q in new[]{"Script","Summary","Translation"}){
   B(q).Foreground=Color(q==k?"#604779":"#8B8293");B(q).FontWeight=k==q?FontWeights.SemiBold:FontWeights.Normal;
   B(q).BorderThickness=new Thickness(0);B(q).BorderBrush=Color("#765890");
  }
  Show(B("Person"),k=="Script");Show(B("Edit"),k!="Translation");
  feed.Children.Clear();N<ScrollViewer>("Scroll").ScrollToTop();if(id==null)return;
  string st=k=="Script"?Store.Text(id):k=="Summary"?Store.ReadNotes(id).Text:File.Exists(Store.P(id,"译文.txt"))?Store.Read(Store.P(id,"译文.txt")):"";
  if(st.Trim()==""){var t=Label(k=="Summary"?"暂无纪要。此时导出的逐字稿标为「未处理」。":k=="Translation"?"本场暂无译文。可在设置中启用本机实时翻译。":"暂无逐字稿。请检查模型和音量。",14,"#867D90");t.Margin=new Thickness(0,32,0,0);feed.Children.Add(t);}
  else foreach(var text in st.Replace("\r","").Split('\n'))if(text.Trim()!="")Line(text);
 }
 void Line(string text){
  var m=Regex.Match(text,@"^(\d\d:\d\d:\d\d)  (.+?)  (.+)$");
  if(tab=="Script"&&m.Success){
   string who=m.Groups[2].Value;
   var g=new DockPanel{Margin=new Thickness(0,19,0,7)};var badge=Label((who.Replace("候选 ","")+"人").Substring(0,1),14,"#5E4D6B",true);
   badge.HorizontalAlignment=HorizontalAlignment.Center;
   var pal=new[]{"#EDE6F2","#E1EEEB","#F4E9DB","#E4EAF6"};
   g.Children.Add(new Border{Background=Color(pal[Math.Abs(who[0]%4)]),CornerRadius=new CornerRadius(17),Width=34,Height=34,VerticalAlignment=VerticalAlignment.Top,Child=badge,Margin=new Thickness(0,1,15,0)});
   var s=new StackPanel();var row=Row();row.Children.Add(Label(who,13,"#554660",true));var time=Label(m.Groups[1].Value,12,"#908795");time.Margin=new Thickness(14,0,0,0);row.Children.Add(time);s.Children.Add(row);
   var t=Label(m.Groups[3].Value,15,"#34303D");t.Margin=new Thickness(0,6,0,0);t.LineHeight=25;s.Children.Add(t);g.Children.Add(s);feed.Children.Add(g);
  }else{
   bool head=Regex.IsMatch(text,@"^0[1-9]   |^核对记录")||(tab=="Summary"&&text.StartsWith(Minutes.Unprocessed+"   /   ",StringComparison.Ordinal));bool sub=text.StartsWith("负责人")||text.StartsWith("决定  ");
   var t=Label(text,head?17:sub?13:15,head?"#5E4373":sub?"#31705F":"#3C3744",head||sub);
   t.LineHeight=25;t.Margin=new Thickness(0,head?22:9,0,0);feed.Children.Add(t);
  }
 }
 void Edit(){
  if(id==null)return;var e=E("Editor");
  if(!editing){
   if(tab=="Script")e.Text=Store.Text(id);
   else{var notes=Store.ReadNotes(id);e.Text=notes.Text;editNotesStatus=notes.Status;}
   editing=true;Show(e,true);Show(N<ScrollViewer>("Scroll"),false);B("Edit").Content="保存";e.Focus();return;
  }
  if(tab=="Summary")Store.PutNotes(id,e.Text,editNotesStatus);
  else{Store.New(Store.P(id,"校订前-"+Store.Stamp()+".txt"),Store.Text(id));Store.Save(Store.P(id,"逐字稿.txt"),e.Text);}
  editing=false;Switch(tab);Say(tab=="Summary"?"已保存校订 · "+editNotesStatus:"已保存新版。修改逐字稿后，请重新生成纪要。");
 }
 void Artwork(){
  var c=N<Canvas>("Illustration");
  for(int j=0;j<33;j++){
   var l=new Polyline{Stroke=new LinearGradientBrush(System.Windows.Media.Color.FromRgb(122,88,156),System.Windows.Media.Color.FromRgb(65,145,134),0.0),StrokeThickness=.95,Opacity=.2+.45*(j%11)/11};
   for(int i=0;i<=460;i+=2){double x=(i-230)/230.0,a=Math.Pow(Math.Cos(x*1.57),2);l.Points.Add(new Point(i,66+a*(45*Math.Sin(6*x+j*.062)+16*Math.Sin(12*x-j*.10))));}c.Children.Add(l);
  }
 }
 void Wave(){
  var c=wave;c.Children.Clear();double w0=c.ActualWidth;if(w0<5)return;
  int n=(int)(w0/4);double progress=playing&&duration>0?player.Position.TotalSeconds/duration:0;
  for(int i=0;i<n;i++){
   double h=active!=null?2+Math.Min(38,active.level*.44)*(.2+.8*Math.Abs(Math.Sin(i*20+DateTime.Now.Millisecond*.015))):peaks==null?3:3+Math.Min(36,Math.Sqrt(peaks[i*peaks.Length/n])*53);
   var v=new Rectangle{Width=2.1,Height=h,RadiusX=1,RadiusY=1,Fill=Color(i<progress*n?"#57416E":peaks==null&&active==null?"#CFC6D7":i<n*.40?"#A998BB":i<n*.62?"#9A9BB5":i<n*.75?"#90A7AF":"#86ABA3")};
   Canvas.SetLeft(v,i*4);Canvas.SetTop(v,21-h/2);c.Children.Add(v);
  }
 }
 void ResetPlay(){playing=false;player.Stop();B("Play").Content="▶";if(active==null)T("Clock").Text=Store.Time((int)(duration*1000));Wave();}
 void Play(){if(playing){ResetPlay();return;}player.Open(new Uri(Store.P(id,"录音.wav")));player.Play();playing=true;B("Play").Content="Ⅱ";}
 void Pause(){if(active!=null&&!active.stop)active.paused=!active.paused;}
 void Stop(){if(active!=null){active.stop=true;B("Stop").IsEnabled=false;B("Pause").IsEnabled=false;Say("正在结束录音，请等待最后几句写入。");}}
 void Pulse(){
  if(playing){T("Clock").Text=Store.Time((int)player.Position.TotalMilliseconds);Wave();}
  if(active!=null){
   Program.Poll(active);
   T("State").Text=active.stop?"正在保存":active.paused?"已暂停":active.opt.source=="文件"?"正在转写":active.millis==0?"准备中":"录音中";
   T("Clock").Text=Store.Time(active.millis);B("Pause").Content=active.paused?"继续":"暂停";Wave();
  }
  if(mini!=null&&mini.IsVisible)SyncMini();
 }
 void Import(){if(!Leave())return;var d=new Microsoft.Win32.OpenFileDialog{Filter="WAV 音频|*.wav"};if(d.ShowDialog(w)==true){var p=Store.Local(d.FileName);E("Title").Text=Path.GetFileNameWithoutExtension(p);Begin(null,p);}}
 void Post(Action a){w.Dispatcher.BeginInvoke(a);}
 async void Begin(string key,string file){
  if(working)return;
  try{
   ResetPlay();player.Close();editing=false;id=key??Store.Create(E("Title").Text);E("Title").Text=Store.Title(id);Switch("Script");feed.Children.Clear();
   var o=Models.Session(id);if(file!=null)o.source="文件";latest="正在等待发言";
   var m=new Meeting(id,o);active=m;working=true;B("Stop").IsEnabled=true;Lock();T("Detail").Text="正在加载语音模型";N<Ellipse>("Dot").Fill=Color("#B45752");Say("原声持续写入本机。结束后可校订和导出。");
   m.update=r=>{string v=r.tr==null?r.Display:"译文   "+r.Time+"    "+r.tr;Post(()=>{if(active!=m)return;Line(v);latest=v;N<ScrollViewer>("Scroll").ScrollToEnd();});};
   m.report=x=>Post(()=>{if(active==m)T("Detail").Text=o.source+"     /     "+x;});
   await Task.Run(()=>m.Run(file));
   active=null;working=false;Restore();Open(id);Say(feed.Children.Count==0?"请检查收音设备及模型。":"已保存在本机，可校订原文或整理纪要。");
  }catch(Exception e){active=null;working=false;Restore();Lock();T("State").Text="未完成";Say("请检查音频设备和模型   "+e.GetBaseException().Message);}
 }
 async void Do(Func<string> fn,bool show){
  if(working)return;working=true;Lock();Say("正在本机处理…");
  try{var s=await Task.Run(fn);if(show)Switch("Summary");Say(s);}catch(Exception e){Say(e.GetBaseException().Message);}finally{working=false;Lock();}
 }
 TextBlock mt,mc,ms;Button mp,mstop;StackPanel bars;
 void SyncMini(){
  bool live=active!=null;mt.Text=live?T("Clock").Text:"00:00:00";mp.Content=live?(active.paused?"继续":"暂停"):"开始";
  mp.IsEnabled=live?active.opt.source!="文件"&&!active.stop:!working;mstop.IsEnabled=live&&!active.stop;
  mc.Text=live?latest:"开启录音后，这里显示最新发言。";ms.Text=live?(active.paused?"Ⅱ":active.stop?"…":"●"):"○";ms.Foreground=Color(live?"#CC665F":"#897895");
  int k=0;foreach(Rectangle v in bars.Children){v.Height=live&&!active.paused?3+Math.Min(20,active.level*.27)*(.2+.8*Math.Abs(Math.Sin(++k*8+DateTime.Now.Millisecond*.012))):3;}
 }
 void Restore(){if(mini!=null&&mini.IsVisible){w.Show();mini.Hide();w.Activate();}}
 void ToggleCaption(){expand=!expand;Show(mc,expand);mini.Height=expand?116:60;mini.Top=Math.Min(mini.Top,SystemParameters.WorkArea.Bottom-mini.Height-8);}
 void Compact(){
  if(working&&active==null)return;
  if(mini==null){
   mini=new Window{WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,Topmost=true,ResizeMode=ResizeMode.NoResize,Width=350,Height=60,FontFamily=w.FontFamily,Title="会议录音 · 悬浮条",ShowInTaskbar=!preview,Opacity=preview?0:1};
   mini.Resources=w.Resources;
   var box=new Border{Background=Color("#FFFDFC"),BorderBrush=Color("#CFC7D7"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(22),Padding=new Thickness(13,0,9,0)};
   var outer=new StackPanel();mini.Content=box;box.Child=outer;
   var r=Row();r.Height=58;outer.Children.Add(r);ms=Label("●",13,"#BB5455");ms.Width=21;r.Children.Add(ms);
   mt=Label("00:00:00",17,"#3B3048",true);mt.FontFamily=new FontFamily("Segoe UI");mt.Width=81;r.Children.Add(mt);
   bars=Row();bars.Width=50;r.Children.Add(bars);
   for(int i=0;i<10;i++)bars.Children.Add(new Rectangle{Fill=Color("#88719B"),Width=2.5,RadiusX=1.25,RadiusY=1.25,Height=3,Margin=new Thickness(0,0,2,0),VerticalAlignment=VerticalAlignment.Center});
   mp=Small("暂停",54,()=>{if(active!=null)Pause();else if(Leave()){if(id!=null)Open(null);Begin(null,null);}});r.Children.Add(mp);mp.Background=Color("#EFEAF4");
   mstop=Small("结束",49,Stop);mstop.Foreground=Color("#A4444A");r.Children.Add(mstop);
   var c=Small("字",32,ToggleCaption);c.ToolTip="展开或隐藏字幕";r.Children.Add(c);var b=Small("↗",34,Restore);b.ToolTip="还原主窗口";r.Children.Add(b);
   mc=Label("",13,"#51485D");mc.Height=44;mc.LineHeight=21;mc.TextTrimming=TextTrimming.CharacterEllipsis;mc.Margin=new Thickness(5,0,3,2);outer.Children.Add(mc);Show(mc,false);
   box.MouseLeftButtonDown+=(s,e)=>{if(e.ClickCount==2)Restore();else mini.DragMove();};
   mini.Closing+=(s,e)=>{if(mini.Tag==null){e.Cancel=true;Restore();}};
   mini.Left=SystemParameters.WorkArea.Right-384;mini.Top=SystemParameters.WorkArea.Top+36;
  }
  SyncMini();mini.Show();w.Hide();
 }
 Button Small(string s,int width,Action action){var b=new Button{Content=s,Width=width,Height=33,Padding=new Thickness(1),VerticalAlignment=VerticalAlignment.Center};b.Click+=(x,e)=>Safe(action);return b;}
 Window dialog;StackPanel panel;
 void Dialog(string title){
  dialog=new Window{Owner=w,Width=500,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,WindowStyle=WindowStyle.None,Title=title,FontFamily=w.FontFamily,Resources=w.Resources};
  panel=new StackPanel{Margin=new Thickness(29)};dialog.Content=new Border{Background=Color("#FFFEFC"),Child=panel,BorderBrush=Color("#C9BBD4"),BorderThickness=new Thickness(1)};
  panel.Children.Add(Label(title,19,"#3E3149",true));
 }
 void Hint(string label){var h=Label(label,13,"#766B81");h.Margin=new Thickness(0,16,0,6);panel.Children.Add(h);}
 TextBox Field(string label,string v){Hint(label);var c=new TextBox{Text=v};panel.Children.Add(c);return c;}
 ComboBox Choice(string label,string[] opts,string v){Hint(label);var c=new ComboBox{ItemsSource=opts,SelectedIndex=Math.Max(0,Array.IndexOf(opts,v)),Padding=new Thickness(9,7,8,7),FontSize=14};panel.Children.Add(c);return c;}
 void Finish(string caption,Action ok){
  var r=Row();r.HorizontalAlignment=HorizontalAlignment.Right;r.Margin=new Thickness(0,25,0,0);panel.Children.Add(r);
  var cancel=new Button{Content="取消",IsCancel=true,Width=80};r.Children.Add(cancel);
  var yes=new Button{Content=caption,Foreground=Brushes.White,Background=Color("#634D7C"),MinWidth=105};r.Children.Add(yes);
  yes.Click+=(s,e)=>{try{ok();dialog.Close();}catch(Exception ex){MessageBox.Show(dialog,ex.Message);}};
  dialog.ShowDialog();
 }
 async void OpenBrowser(){
  B("WebUI").IsEnabled=false;
  try{var url=await Task.Run(()=>WebLaunch.Open());Process.Start(new ProcessStartInfo(url){UseShellExecute=true});Say("网页已启动。关闭网页不会停止录音。");}
  catch(Exception e){Say(e.GetBaseException().Message);}finally{B("WebUI").IsEnabled=true;}
 }
 void WebOptions(){
  Dialog("网页与 Agent");
  Hint("浏览器可查看字幕、控制录音和发起任务。默认由 Skill 领取任务。");
  var route=Choice("处理方式",new[]{"由 Skill 领取","Codex CLI 自动处理","自定义适配程序"},AgentJobs.Mode());
  var file=Field("自动处理程序   ·   本机 EXE 的完整路径",AgentJobs.Executable());
  var choose=new Button{Content="选择程序…",Margin=new Thickness(0,6,0,0),HorizontalAlignment=HorizontalAlignment.Left};
  choose.Click+=(s,e)=>{var f=new Microsoft.Win32.OpenFileDialog{Filter="本机应用|*.exe"};if(f.ShowDialog(dialog)==true)file.Text=f.FileName;};panel.Children.Add(choose);
  Action update=()=>{file.IsEnabled=choose.IsEnabled=route.SelectedIndex!=0;if(route.SelectedIndex==1&&file.Text.Trim()=="")file.Text=AgentJobs.SuggestCodex();};
  route.SelectionChanged+=(s,e)=>{file.Text=(string)route.SelectedItem==AgentJobs.Mode()?AgentJobs.Executable():"";update();};update();
  Hint("自动模式会启动所选程序，可能使用云端 AI 和账号额度。只选择可信程序。提交时可再确认数据范围。");
  Finish("保存并打开网页",()=>{
   AgentJobs.SetMode(route.SelectedIndex,file.Text.Trim());
   OpenBrowser();
  });
 }
 void Options(){
  cfg=Store.Load();Dialog("录音与模型");
  var src=Choice("收音来源",new[]{"麦克风","电脑声音","两路混合"},cfg.source);
  var choices=Models.Options(cfg.engine);
  var engine=Choice("本机语音模型",Array.ConvertAll(choices,Models.Label),Models.Label(cfg.engine));
  var port=Field("本机 AI 端口   ·   127.0.0.1，填 0 关闭",cfg.port.ToString());
  var model=Field("模型名   ·   本机接口可能转发至云端",cfg.model);
  var lang=Choice("实时翻译",new[]{"关闭","简体中文","英语","日语","韩语"},cfg.translate?cfg.language:"关闭");
  Hint("独立模型目录   "+Store.Models);
  Finish("保存设置",()=>{
   int p;if(!Int32.TryParse(port.Text,out p)||p<0||p>65535||(p!=0&&model.Text.Trim()=="")||(lang.SelectedIndex>0&&p==0))throw new Exception("请检查端口和模型名");
   if(p!=0&&MessageBox.Show(dialog,"开启后，翻译、纪要和历史分析会把所选文字交给该接口，服务可能将文字发送至云端。是否继续？","确认 AI 服务",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
   var edited=new Settings{source=src.Text,engine=choices[engine.SelectedIndex],model=model.Text.Trim(),port=p,translate=lang.SelectedIndex>0,language=lang.Text};
   cfg=Models.SaveOptions(cfg,edited);Lock();if(id==null)T("Detail").Text=cfg.source+"    ·    "+Models.Label(cfg.engine)+"    ·    "+(p==0?"规则摘录 · 未处理":"本机 AI");
  });
 }
 void Analyze(){
  Dialog("历史分析");var r=Field("范围   ·   输入 all 可分析全部历史",DateTime.Today.AddDays(-30).ToString("yyyyMMdd")+":"+DateTime.Now.ToString("yyyyMMdd"));
  var q=Field("分析问题","哪些问题反复出现，哪些决定还没有落实？");Hint("只处理指定范围的逐字稿。需先配置本机 AI。");
  Finish("开始分析",()=>{if(cfg.port<=0)throw new Exception("请先在设置中配置本机模型");string scope=r.Text.Trim(),question=q.Text.Trim();Store.Scope(scope);Do(()=>"报告已保存   "+LocalAI.Analyze(scope,question,cfg),false);});
 }
 void Enroll(){
  var texts=File.ReadAllLines(Store.P(id,"segments.jsonl")).Select(x=>Store.Parse<Row>(x).Display).ToArray();
  if(texts.Length==0)throw new Exception("无可登记语音");Dialog("记住说话人");
  var pos=Choice("选择一段清晰、没有其他人插话的原声",texts,texts[0]);var name=Field("姓名","");var role=Field("默认角色","");
  var consent=new CheckBox{Content="已征得本人同意，保存声纹用于后续识别",Margin=new Thickness(0,20,0,0)};panel.Children.Add(consent);
  Finish("记住声音",()=>{if(consent.IsChecked!=true)throw new Exception("请先征得本人同意");People.Enroll(id,pos.SelectedIndex+1,name.Text,role.Text);Say("已登记。下次识别显示候选姓名，请核对。");});
 }
}
