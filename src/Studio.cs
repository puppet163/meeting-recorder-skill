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
using System.Text;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using Path=System.IO.Path;
using Brush=System.Windows.Media.Brush;

class Studio {
 Window w,mini;Settings cfg;string id,tab="Script",latest="正在等待发言",mode,arg,editNotesStatus;bool working,editing,playing,expand,preview;Meeting active;
 string editOriginal;bool finished,speakerWriting,liveDirty,liveReading,latestTranslated;
 SpeakerDialog speaker;
 readonly List<KeyValuePair<string,UIElement>> liveRows=new List<KeyValuePair<string,UIElement>>();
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
  using(var icon=typeof(Studio).Assembly.GetManifestResourceStream("Meeting.png")){
   var mark=BitmapFrame.Create(icon,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
   w.Icon=mark;
   N<Border>("BrandMark").Background=new ImageBrush(mark);
  }
  w.Width=Math.Min(w.Width,SystemParameters.WorkArea.Width);w.Height=Math.Min(w.Height,SystemParameters.WorkArea.Height);
  System.Windows.Shell.WindowChrome.SetWindowChrome(w,new System.Windows.Shell.WindowChrome{CaptionHeight=0,ResizeBorderThickness=new Thickness(5),GlassFrameThickness=new Thickness(0),CornerRadius=new CornerRadius(0)});
  cfg=Store.Load();
  On("Close",()=>w.Close());On("Min",()=>w.WindowState=WindowState.Minimized);
  Action maximize=()=>w.WindowState=w.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;
  On("Max",maximize);On("Compact",Compact);
  N<DockPanel>("Drag").MouseLeftButtonDown+=(s,e)=>{if(e.ClickCount==2)maximize();else w.DragMove();};
  On("StartMain",()=>Begin(null,null));On("New",()=>Open(null));On("Import",Import);On("Batch",Analyze);On("Record",()=>Begin(null,null));On("Pause",Pause);On("Stop",Stop);
  On("WebUI",WebOptions);
  On("Config",Options);On("Play",Play);On("Person",()=>OpenSpeaker(false));On("Rematch",()=>OpenSpeaker(true));On("Edit",Edit);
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
  w.Closing+=(s,e)=>{if(active!=null||working||speakerWriting||!Leave()){e.Cancel=true;Say("请先结束录音或等本机任务完成。");return;}tick.Stop();if(mini!=null){mini.Tag=true;mini.Close();}player.Close();};
  w.Loaded+=(s,e)=>{
   Artwork();Open(null);
   if(mode=="--record")Begin(arg,null);
   if(preview)w.Dispatcher.BeginInvoke(new Action(async ()=>{
    try{
     w.UpdateLayout();Shot(w,arg+"-home.png");
     var key=Store.Ids().FirstOrDefault();
     if(key!=null){Open(key);Shot(w,arg+"-session.png");
      OpenSpeaker(false);await speaker.Ready;Shot(w,arg+"-speakers.png");
      CloseSpeaker();Switch("Summary");Shot(w,arg+"-notes.png");}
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
  foreach(var n in new[]{"Actions","History","Config","Right","Folder"})N<FrameworkElement>(n).IsEnabled=!working;
  Show(N<FrameworkElement>("Right"),has&&!live);Show(N<FrameworkElement>("Controls"),has);
  N<FrameworkElement>("Controls").IsEnabled=!working||live;
  Show(B("Summary"),!live);Show(B("Translation"),!live);Show(B("Edit"),!live&&tab!="Translation");
  Show(B("Person"),has);Show(B("Rematch"),has&&!live&&finished);
  B("Edit").IsEnabled=B("Notes").IsEnabled=B("Export").IsEnabled=!speakerWriting;
  B("Notes").Content=cfg.port==0?"规则摘录":"整理纪要";
  Show(B("Record"),false);Show(N<Border>("Strip"),has);N<StackPanel>("Welcome").Margin=new Thickness(0,0,0,45);Show(B("Pause"),live);Show(B("Stop"),live);Show(B("Play"),has&&!live&&duration>0);
  Show(N<FrameworkElement>("Welcome"),!has);B("Compact").IsEnabled=!working||live;
  E("Title").IsReadOnly=has;B("Record").IsEnabled=!working;
  B("Pause").IsEnabled=live&&!active.stop&&active.opt.source!="文件";
  B("Play").IsEnabled=!working;
  wave.Cursor=duration>0&&!live?Cursors.Hand:Cursors.Arrow;
 }
 void Reload(){
  string query=E("Search").Text.Trim();Show(T("Hint"),query.Length==0);var p=N<StackPanel>("History");p.Children.Clear();
  foreach(var key in Store.Ids()){
   string title;try{title=Store.Title(key);if(Store.State(key)==Recovery.Recovered)title="待核对 · "+title;}catch{continue;}
   if(query!=""&&title.IndexOf(query,StringComparison.OrdinalIgnoreCase)<0)continue;
   var s=new StackPanel{Width=171};var h=Label(title,13,key==id?"#4C3662":"#383341",true);h.TextWrapping=TextWrapping.NoWrap;h.TextTrimming=TextTrimming.CharacterEllipsis;
   s.Children.Add(h);var date=Label(key.Substring(4,2)+" 月 "+key.Substring(6,2)+" 日     "+key.Substring(9,2)+":"+key.Substring(11,2),12,"#827989");date.Margin=new Thickness(0,6,0,0);s.Children.Add(date);
   var b=new Button{Content=s,Padding=new Thickness(10,10,10,10),HorizontalAlignment=HorizontalAlignment.Stretch,Background=key==id?Color("#E7E2EE"):Brushes.Transparent,Margin=new Thickness(0,1,0,1),ToolTip=title};b.Click+=(u,v)=>Safe(()=>Open(key));p.Children.Add(b);
  }
  if(p.Children.Count==0){var t=Label(query==""?"还没有会议记录":"没有匹配的标题",13,"#857D90");t.Margin=new Thickness(6,11,0,0);p.Children.Add(t);}
 }
 void Open(string key){
  if(!Leave())return;if(id!=key)CloseSpeaker();editing=false;ResetPlay();player.Close();id=key;duration=0;peaks=null;
  E("Title").Text=key==null?DateTime.Now.ToString("M 月 d 日")+"的会议":Store.Title(id);
  T("State").Text=key==null?"本机就绪":Store.State(key);N<Ellipse>("Dot").Fill=Color("#50927F");
  finished=T("State").Text=="已完成";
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
  Say(key==null?"可编辑上方标题，也可导入音视频文件。":T("State").Text==Recovery.Recovered?"录音曾中断，已恢复可读原声。末尾和逐字稿可能不全，可重新导入录音补转。":"点击波形回听，或校订发言人和原文。");
 }
 void Switch(string k){
  if(active!=null||!Leave())return;if(tab!=k)CloseSpeaker();editing=false;tab=k;B("Edit").Content="校订";ShowDocument();
  foreach(string q in new[]{"Script","Summary","Translation"}){
   B(q).Foreground=Color(q==k?"#604779":"#8B8293");B(q).FontWeight=k==q?FontWeights.SemiBold:FontWeights.Normal;
   B(q).BorderThickness=new Thickness(0);B(q).BorderBrush=Color("#765890");
  }
  Show(B("Edit"),active==null&&k!="Translation");
  RenderTab();N<ScrollViewer>("Scroll").ScrollToTop();
 }
 void RenderTab(){
  feed.Children.Clear();if(id==null)return;
  string k=tab;
  string st=k=="Script"?Store.Text(id):k=="Summary"?Store.ReadNotes(id).Text:File.Exists(Store.P(id,"译文.txt"))?Store.Read(Store.P(id,"译文.txt")):"";
  if(st.Trim()==""){var t=Label(k=="Summary"?"暂无纪要。此时导出的逐字稿标为「未处理」。":k=="Translation"?"本场暂无译文。可在设置中启用本机实时翻译。":"暂无逐字稿。请检查模型和音量。",14,"#867D90");t.Margin=new Thickness(0,32,0,0);feed.Children.Add(t);}
  else foreach(var text in st.Replace("\r","").Split('\n'))if(text.Trim()!="")Line(text);
 }
 void Line(string text){feed.Children.Add(RenderLine(text));}
 UIElement RenderLine(string text){
  var m=Regex.Match(text,@"^(\d\d:\d\d:\d\d)  (.+?)  (.+)$");
  if(tab=="Script"&&m.Success){
   string who=m.Groups[2].Value;
   var g=new DockPanel{Margin=new Thickness(0,19,0,7)};var badge=Label((who.Replace("候选 ","")+"人").Substring(0,1),14,"#5E4D6B",true);
   badge.HorizontalAlignment=HorizontalAlignment.Center;
   var pal=new[]{"#EDE6F2","#E1EEEB","#F4E9DB","#E4EAF6"};
   g.Children.Add(new Border{Background=Color(pal[Math.Abs(who[0]%4)]),CornerRadius=new CornerRadius(17),Width=34,Height=34,VerticalAlignment=VerticalAlignment.Top,Child=badge,Margin=new Thickness(0,1,15,0)});
   var s=new StackPanel();var row=Row();row.Children.Add(Label(who,13,"#554660",true));var time=Label(m.Groups[1].Value,12,"#908795");time.Margin=new Thickness(14,0,0,0);row.Children.Add(time);s.Children.Add(row);
   var t=Label(m.Groups[3].Value,15,"#34303D");t.Margin=new Thickness(0,6,0,0);t.LineHeight=25;s.Children.Add(t);g.Children.Add(s);return g;
  }else{
   bool head=Regex.IsMatch(text,@"^0[1-9]   |^核对记录")||(tab=="Summary"&&text.StartsWith(Minutes.Unprocessed+"   /   ",StringComparison.Ordinal));bool sub=text.StartsWith("负责人")||text.StartsWith("决定  ");
   var t=Label(text,head?17:sub?13:15,head?"#5E4373":sub?"#31705F":"#3C3744",head||sub);
   t.LineHeight=25;t.Margin=new Thickness(0,head?22:9,0,0);return t;
  }
 }
 void Edit(){
  if(id==null)return;var e=E("Editor");
  if(!editing){
   CloseSpeaker();
   if(tab=="Script")e.Text=editOriginal=Store.Text(id);
   else{var notes=Store.ReadNotes(id);e.Text=notes.Text;editNotesStatus=notes.Status;}
   editing=true;ShowDocument();B("Edit").Content="保存";e.Focus();return;
  }
  if(tab=="Summary")Store.PutNotes(id,e.Text,editNotesStatus);
  else Speakers.Edit(id,editOriginal,e.Text);
  editing=false;CloseSpeaker();Switch(tab);Say(tab=="Summary"?"已保存校订 · "+editNotesStatus:"已保存新版。修改逐字稿后，请重新生成纪要。");
 }
 void ShowDocument(){
  Show(N<ContentControl>("SpeakerPane"),speaker!=null);
  Show(E("Editor"),speaker==null&&editing);
  Show(N<ScrollViewer>("Scroll"),speaker==null&&!editing);
 }
 void CloseSpeaker(){
  speaker=null;N<ContentControl>("SpeakerPane").Content=null;ShowDocument();
 }
 void OpenSpeaker(bool review){
  if(id==null||(review&&(active!=null||!finished)))return;
  if(speaker!=null&&speaker.Review==review){speaker.Focus();return;}
  string key=id;
  SpeakerDialog view=null;
  view=new SpeakerDialog(w,key,review,CloseSpeaker,()=>{
   if(id!=key||speaker!=view)throw new Exception("会议已切换，请重新打开发言人面板。");
   if(speakerWriting)throw new Exception("正在保存上一次修改，请稍候。");
   if(working&&active==null)throw new Exception("请等本机任务完成后再修改。");
   if(editing&&tab=="Script"&&E("Editor").Text!=editOriginal)throw new Exception("逐字稿有未保存的校订。请先返回保存，校订内容仍在。");
   speakerWriting=true;Lock();
  },()=>{speakerWriting=false;Lock();},message=>{
   if(id!=key)return;
   Say(message);
   if(active!=null){liveDirty=true;RefreshLive();return;}
   if(tab!="Script")return;
   if(editing)E("Editor").Text=editOriginal=Store.Text(key);
   var scroll=N<ScrollViewer>("Scroll");double offset=scroll.VerticalOffset;RenderTab();scroll.ScrollToVerticalOffset(offset);
  });
  speaker=view;N<ContentControl>("SpeakerPane").Content=view;ShowDocument();view.LoadData();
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
 string lastWarning="";
 void Pause(){if(active!=null&&!active.stop)active.paused=!active.paused;}
 void Stop(){if(active!=null){active.stop=true;B("Stop").IsEnabled=false;B("Pause").IsEnabled=false;Say("正在结束录音，请等待最后几句写入。");}}
 DateTime lastLiveCheck,lastLiveWrite;
 void Pulse(){
  if(playing){T("Clock").Text=Store.Time((int)player.Position.TotalMilliseconds);Wave();}
  if(active!=null){
   Program.Poll(active);
   if(lastWarning!=active.warning){
    lastWarning=active.warning;
    Say(lastWarning==""?"收音提醒已解除。":lastWarning);
   }
   T("State").Text=active.stop?"正在保存":active.paused?"已暂停":active.opt.source=="文件"?"正在转写":active.millis==0?"准备中":"录音中";
   T("Clock").Text=Store.Time(active.millis);B("Pause").Content=active.paused?"继续":"暂停";Wave();RefreshLive();
  }
  if(mini!=null&&mini.IsVisible)SyncMini();
 }
 async void RefreshLive(){
  if(liveReading||active==null)return;
  if(!liveDirty && DateTime.UtcNow<lastLiveCheck)return;
  lastLiveCheck=DateTime.UtcNow.AddSeconds(1);
  bool force=liveDirty;
  var meeting=active;liveReading=true;liveDirty=false;
  try{
   string[] lines=await Task.Run(()=>{
    string path=Store.P(meeting.id,"逐字稿.txt");
    var stamp=File.GetLastWriteTimeUtc(path);
    if(!force&&stamp==lastLiveWrite)return null;
    lastLiveWrite=stamp;
    using(var file=Store.OpenRead(path))
    using(var reader=new StreamReader(file,Encoding.UTF8))
     return reader.ReadToEnd().Replace("\r","").Split('\n').Where(x=>!String.IsNullOrWhiteSpace(x)).ToArray();
   });
   if(active!=meeting||lines==null)return;
   int before=liveRows.Count;
   for(int i=0;i<lines.Length;i++){
    if(i<before&&liveRows[i].Key==lines[i])continue;
    var item=new KeyValuePair<string,UIElement>(lines[i],RenderLine(lines[i]));
    if(i<before){
     int position=feed.Children.IndexOf(liveRows[i].Value);
     feed.Children.RemoveAt(position);feed.Children.Insert(position,item.Value);liveRows[i]=item;
    }else{liveRows.Add(item);feed.Children.Add(item.Value);}
   }
   for(int i=before-1;i>=lines.Length;i--){feed.Children.Remove(liveRows[i].Value);liveRows.RemoveAt(i);}
   if(!latestTranslated&&lines.Length>0)latest=lines[lines.Length-1];
   if(lines.Length>before)N<ScrollViewer>("Scroll").ScrollToEnd();
  }catch(IOException){if(active==meeting)liveDirty=true;}
  catch(Exception e){if(active==meeting)Say(e.GetBaseException().Message);}
  finally{if(active==meeting)liveReading=false;}
 }
 void Import(){if(!Leave())return;var d=new Microsoft.Win32.OpenFileDialog{Filter="音视频文件|*.wav;*.mp3;*.m4a;*.aac;*.mp4"};if(d.ShowDialog(w)==true){var p=Store.Local(d.FileName);E("Title").Text=Path.GetFileNameWithoutExtension(p);Begin(null,p);}}
 void Post(Action a){w.Dispatcher.BeginInvoke(a);}
 async void Begin(string key,string file){
  if(working)return;
  try{
   CloseSpeaker();ResetPlay();player.Close();editing=false;id=key??Store.Create(E("Title").Text);E("Title").Text=Store.Title(id);Switch("Script");feed.Children.Clear();
   var o=Models.Session(id);if(file!=null)o.source="文件";latest="正在等待发言";
   finished=liveReading=latestTranslated=false;liveDirty=true;liveRows.Clear();
   var m=new Meeting(id,o);lastWarning="";active=m;working=true;B("Stop").IsEnabled=true;Lock();T("Detail").Text="正在加载语音模型";N<Ellipse>("Dot").Fill=Color("#B45752");Say("原声持续写入本机。结束后可校订和导出。");
   m.update=r=>{
    string translated=r.tr==null?null:"译文   "+r.Time+"    "+r.tr;
    Post(()=>{
     if(active!=m)return;
     latestTranslated=translated!=null;
     if(translated==null){liveDirty=true;RefreshLive();}
     else{Line(translated);latest=translated;N<ScrollViewer>("Scroll").ScrollToEnd();}
    });
   };
   m.report=x=>Post(()=>{if(active==m)T("Detail").Text=o.source+"     /     "+x;});
   await Task.Run(()=>m.Run(file));
   active=null;working=false;Restore();Open(id);Say(File.Exists(Store.P(id,"收音提醒.txt"))?"录音期间出现过收音提醒，请查看会议文件夹中的收音提醒.txt 并回听。":feed.Children.Count==0?"请检查收音设备及模型。":"已保存在本机，可校订原文或整理纪要。");
  }catch(Exception e){active=null;working=false;Restore();Lock();T("State").Text="未完成";Say(e.GetBaseException().Message);}
 }
 async void Do(Func<string> fn,bool show){
  if(working)return;working=true;Lock();Say("正在本机处理…");
  try{var s=await Task.Run(fn);if(show)Switch("Summary");Say(s);}catch(Exception e){Say(e.GetBaseException().Message);}finally{working=false;Lock();}
 }
 TextBlock mt,mc,ms;Button mp,mstop,mperson;StackPanel bars;
 void SyncMini(){
  bool live=active!=null;mt.Text=live?T("Clock").Text:"00:00:00";mp.Content=live?(active.paused?"继续":"暂停"):"开始";
  mp.IsEnabled=live?active.opt.source!="文件"&&!active.stop:!working;mstop.IsEnabled=live&&!active.stop;
  Show(mperson,id!=null);mperson.IsEnabled=!working||live;
  mc.Text=live?(active.warning==""?latest:active.warning):"开启录音后，这里显示最新发言。";ms.Text=live?(active.paused?"Ⅱ":active.stop?"…":"●"):"○";ms.Foreground=Color(live?"#CC665F":"#897895");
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
   mperson=Small("发言人",58,()=>{Restore();OpenSpeaker(false);});r.Children.Add(mperson);
   var c=Small("字",32,ToggleCaption);c.ToolTip="展开或隐藏字幕";r.Children.Add(c);var b=Small("↗",34,Restore);b.ToolTip="还原主窗口";r.Children.Add(b);
   mc=Label("",13,"#51485D");mc.Height=44;mc.LineHeight=21;mc.TextTrimming=TextTrimming.CharacterEllipsis;mc.Margin=new Thickness(5,0,3,2);outer.Children.Add(mc);Show(mc,false);
   box.MouseLeftButtonDown+=(s,e)=>{if(e.ClickCount==2)Restore();else mini.DragMove();};
   mini.Closing+=(s,e)=>{if(mini.Tag==null){e.Cancel=true;Restore();}};
   mini.Left=SystemParameters.WorkArea.Right-384;mini.Top=SystemParameters.WorkArea.Top+36;
  }
  mini.Width=id==null?350:408;mini.Left=Math.Min(mini.Left,SystemParameters.WorkArea.Right-mini.Width-8);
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
  Hint("自动模式会启动所选程序，可能使用云端 AI 和账号额度。只选择可信程序。提交前请核对数据范围。");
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
  Hint("翻译、纪要和历史分析会将所选文字交给配置的 AI 服务，可能使用云端模型。");
  Hint("独立模型目录   "+Store.Models);
  Finish("保存设置",()=>{
   int p;if(!Int32.TryParse(port.Text,out p)||p<0||p>65535||(p!=0&&model.Text.Trim()=="")||(lang.SelectedIndex>0&&p==0))throw new Exception("请检查端口和模型名");
   var edited=new Settings{source=src.Text,engine=choices[engine.SelectedIndex],model=model.Text.Trim(),port=p,translate=lang.SelectedIndex>0,language=lang.Text};
   cfg=Models.SaveOptions(cfg,edited);Lock();if(id==null)T("Detail").Text=cfg.source+"    ·    "+Models.Label(cfg.engine)+"    ·    "+(p==0?"规则摘录 · 未处理":"本机 AI");
  });
 }
 void Analyze(){
  Dialog("历史分析");var r=Field("范围   ·   输入 all 可分析全部历史",DateTime.Today.AddDays(-30).ToString("yyyyMMdd")+":"+DateTime.Now.ToString("yyyyMMdd"));
  var q=Field("分析问题","哪些问题反复出现，哪些决定还没有落实？");Hint("只处理指定范围的逐字稿。需先配置本机 AI。");
  Finish("开始分析",()=>{if(cfg.port<=0)throw new Exception("请先在设置中配置本机模型");string scope=r.Text.Trim(),question=q.Text.Trim();Store.Scope(scope);Do(()=>"报告已保存   "+LocalAI.Analyze(scope,question,cfg),false);});
 }
}
