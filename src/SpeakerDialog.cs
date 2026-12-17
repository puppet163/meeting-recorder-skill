using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

sealed class SpeakerDialog : Grid {
 readonly Window owner;
 readonly string meetingId;
 readonly Action beginWrite,endWrite;
 readonly Action<string> changed;
 readonly Grid body=new Grid();
 readonly TextBlock status=Text("",12,"#766B81");
 ListBox segments,roster,suggestions;
 TextBox search,name,role;
 Button rememberVoice;
 Button assign,apply,selectAll,clear;
 SpeakerReview review;
 ReviewRow[] rows=new ReviewRow[0];
 RosterEntry[] people=new RosterEntry[0];
 bool busy;
 public bool Review { get; private set; }

 public SpeakerDialog(Window owner,string id,bool review,Action close,Action beginWrite,Action endWrite,Action<string> changed){
  this.owner=owner;meetingId=id;Review=review;this.beginWrite=beginWrite;this.endWrite=endWrite;this.changed=changed;
  Margin=new Thickness(0,10,0,8);Focusable=true;
  RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
  RowDefinitions.Add(new RowDefinition());
  RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
  var header=new DockPanel{Margin=new Thickness(0,0,0,8)};
  var back=Button("返回逐字稿",close);DockPanel.SetDock(back,Dock.Right);header.Children.Add(back);
  header.Children.Add(Text(review?"重匹配预览":"标注发言人",17,"#473752",true));Children.Add(header);
  SetRow(body,1);Children.Add(body);
  status.Margin=new Thickness(0,8,0,0);status.TextTrimming=TextTrimming.CharacterEllipsis;SetRow(status,2);Children.Add(status);
  PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){e.Handled=true;close();}};
  if(review)BuildReview();else BuildAssign();
 }

 static Brush Color(string value){return (Brush)new BrushConverter().ConvertFromString(value);}
 static TextBlock Text(string value,int size,string color,bool bold=false){
  return new TextBlock{Text=value,FontSize=size,Foreground=Color(color),VerticalAlignment=VerticalAlignment.Center,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal};
 }
 static Button Button(string caption,Action click,bool primary=false){
  var button=new Button{Content=caption,Padding=new Thickness(10,6,10,6)};
  if(primary){button.Foreground=Brushes.White;button.Background=Color("#614B79");}
  button.Click+=(s,e)=>click();return button;
 }
 static TextBox Input(string label){
  var input=new TextBox{FontSize=13,Padding=new Thickness(8,5,8,5)};
  AutomationProperties.SetName(input,label);return input;
 }
 ListBox List(string label,string template=null){
  var list=new ListBox{Style=(Style)owner.FindResource("SpeakerList")};
  if(template!=null)list.ItemTemplate=(DataTemplate)owner.FindResource(template);
  AutomationProperties.SetName(list,label);return list;
 }
 void Status(string value){status.Text=value;status.ToolTip=value;}

 void BuildAssign(){
  body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(5,GridUnitType.Star)});
  body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(6,GridUnitType.Star)});
  var left=new DockPanel{Margin=new Thickness(0,0,14,0)};body.Children.Add(left);
  var segmentTools=new DockPanel{Margin=new Thickness(0,0,0,5)};DockPanel.SetDock(segmentTools,Dock.Top);left.Children.Add(segmentTools);
  var refresh=Button("刷新",()=>LoadData());DockPanel.SetDock(refresh,Dock.Right);segmentTools.Children.Add(refresh);
  segmentTools.Children.Add(Text("已转写片段",13,"#594468",true));
  segments=List("已转写片段","SpeakerLineItem");left.Children.Add(segments);

  var right=new Grid();SetColumn(right,1);body.Children.Add(right);
  foreach(var size in new[]{GridLength.Auto,new GridLength(1,GridUnitType.Star),GridLength.Auto,GridLength.Auto})
   right.RowDefinitions.Add(new RowDefinition{Height=size});
  var tools=new DockPanel{Margin=new Thickness(0,0,0,5)};right.Children.Add(tools);
  var import=Button("导入名单",Import);import.Margin=new Thickness(6,0,0,0);DockPanel.SetDock(import,Dock.Right);tools.Children.Add(import);
  var searchBox=new Grid();tools.Children.Add(searchBox);
  search=Input("搜索姓名或角色");searchBox.Children.Add(search);
  var placeholder=Text("搜索姓名或角色",12,"#84798D");placeholder.Margin=new Thickness(9,0,0,0);placeholder.IsHitTestVisible=false;searchBox.Children.Add(placeholder);
  search.TextChanged+=(s,e)=>{placeholder.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;FilterRoster();};
  roster=List("发言人名单");roster.DisplayMemberPath="Label";SetRow(roster,1);right.Children.Add(roster);

  var fields=new Grid{Margin=new Thickness(0,6,0,4)};
  fields.ColumnDefinitions.Add(new ColumnDefinition());fields.ColumnDefinitions.Add(new ColumnDefinition());
  SetRow(fields,2);right.Children.Add(fields);
  name=NamedField(fields,"姓名",0,new Thickness(0,0,5,0));
  role=NamedField(fields,"角色（可选）",1,new Thickness(5,0,0,0));

  var actions=new StackPanel();SetRow(actions,3);right.Children.Add(actions);
  var warning=Text("声纹保存在本机，登记前请告知本人。同名同角色会更新原声纹。",11,"#766B81");
  warning.TextWrapping=TextWrapping.Wrap;warning.Margin=new Thickness(0,1,0,5);actions.Children.Add(warning);
  var buttons=new WrapPanel();actions.Children.Add(buttons);
  assign=Button("仅标注这句",()=>Assign(false));buttons.Children.Add(assign);
  rememberVoice=Button("标注并记住声音",()=>Assign(true),true);buttons.Children.Add(rememberVoice);
  roster.SelectionChanged+=(s,e)=>{var person=roster.SelectedItem as RosterEntry;if(person!=null){name.Text=person.Name;role.Text=person.Role;}};
  segments.SelectionChanged+=(s,e)=>{UpdateActions();};
  name.TextChanged+=(s,e)=>{UpdateActions();};
  UpdateActions();
 }

 static TextBox NamedField(Grid parent,string label,int column,Thickness margin){
  var field=new StackPanel{Margin=margin};SetColumn(field,column);parent.Children.Add(field);
  var title=Text(label,12,"#766B81");title.Margin=new Thickness(1,0,0,3);field.Children.Add(title);
  var input=Input(label);field.Children.Add(input);return input;
 }

 void BuildReview(){
  body.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});body.RowDefinitions.Add(new RowDefinition());body.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
  var tools=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,5)};body.Children.Add(tools);
  tools.Children.Add(Button("重新预览",()=>LoadData()));
  selectAll=Button("全选",()=>SelectRows(true));tools.Children.Add(selectAll);
  clear=Button("清空选择",()=>SelectRows(false));tools.Children.Add(clear);
  suggestions=List("重匹配建议","SpeakerChangeItem");SetRow(suggestions,1);body.Children.Add(suggestions);
  var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,7,0,0)};
  SetRow(actions,2);body.Children.Add(actions);
  actions.Children.Add(Button("撤销上次",Undo));apply=Button("确认应用",Apply,true);actions.Children.Add(apply);UpdateActions();
 }

 async Task<bool> Run<T>(string pending,Func<T> action,Action<T> complete,bool write=false){
  if(busy)return false;
  bool started=false;
  try{
   if(write){beginWrite();started=true;}
   busy=true;body.IsEnabled=false;Status(pending);
   T result=await Task.Run(action);
   complete(result);return true;
  }catch(Exception e){Status(e.GetBaseException().Message);return false;}
  finally{if(started)endWrite();busy=false;body.IsEnabled=true;UpdateActions();}
 }

 public Task Ready {get;private set;}
 public void LoadData(){Ready=LoadAsync();}
 async Task LoadAsync(){
  if(Review){
   await Run("正在根据已保存的声纹生成预览…",()=>Speakers.Preview(meetingId),result=>{
    review=result;
    rows=review.changes.Select(x=>new ReviewRow(x,UpdateActions)).ToArray();suggestions.ItemsSource=rows;
    Status((rows.Length==0?"暂无改名建议。":"已找到 "+rows.Length+" 条建议，请逐条核对。")+(review.skipped>0?" 跳过 "+review.skipped+" 段。":""));
   });
  }else await RefreshAssign(null);
 }

 Task<bool> RefreshAssign(string message){
  var current=segments.SelectedItem as SegmentEntry;
  return Run("正在读取已转写片段和名单…",()=>new{
   Segments=Speakers.Lines(meetingId).OrderByDescending(x=>x.line).Select(x=>new SegmentEntry(x)).ToArray(),
   People=ReadRoster()
  },result=>{
   segments.ItemsSource=result.Segments;
   var selected=result.Segments.FirstOrDefault(x=>current!=null&&x.Line==current.Line);
   segments.SelectedItem=selected??result.Segments.FirstOrDefault();
   if(segments.SelectedItem!=null)segments.ScrollIntoView(segments.SelectedItem);
   people=result.People;FilterRoster();
   Status(message??(result.Segments.Length==0?"暂无已完成的转写，可稍后刷新。":"选中一句后，可在名单中选人或直接填写姓名。"));
  });
 }

 static RosterEntry[] ReadRoster(){
  return Speakers.Roster().Select(p=>new RosterEntry(p.name,p.role)).OrderBy(p=>p.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();
 }

 void FilterRoster(){
  string query=search.Text.Trim();
  roster.ItemsSource=people.Where(p=>p.Label.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0).ToArray();
 }

 async void Import(){
  try{
   var file=new Microsoft.Win32.OpenFileDialog{Title="导入发言人名单",Filter="UTF-8 名单 (*.csv;*.txt)|*.csv;*.txt"};
   if(file.ShowDialog(owner)!=true)return;
   string path=file.FileName;
   string message=null;
   bool imported=await Run("正在导入名单…",()=>{
    string content;
    try{content=new UTF8Encoding(false,true).GetString(File.ReadAllBytes(Store.Local(path)));}
    catch(DecoderFallbackException){throw new Exception("请选择 UTF-8 编码的 CSV 或 TXT 文件。");}
    return Speakers.Import(content);
   },count=>message="已导入 "+count+" 位新发言人。" );
   if(imported){
    search.Clear();
    await Run("正在刷新名单…",ReadRoster,result=>{people=result;FilterRoster();Status(message);});
   }
  }catch(Exception e){Status(e.GetBaseException().Message);}
 }

 async void Assign(bool remember){
  var selected=segments.SelectedItem as SegmentEntry;
  string person=name.Text.Trim(),position=role.Text.Trim();
  if(selected==null||person.Length==0)return;
  string message=null;
  bool saved=await Run("正在保存当前标注…",()=>Speakers.Assign(meetingId,selected.Line,person,position,remember),result=>{
   message=result;Status(result);changed(result);
  },true);
  if(saved)await RefreshAssign(message);
 }

 void UpdateActions(){
  if(Review){
   int count=rows.Count(x=>x.Selected);
   apply.IsEnabled=!busy&&count>0;apply.Content=count==0?"确认应用":"确认应用（"+count+"）";
   selectAll.IsEnabled=!busy&&count<rows.Length;clear.IsEnabled=!busy&&count>0;
  }else rememberVoice.IsEnabled=assign.IsEnabled=!busy&&segments.SelectedItem!=null&&!String.IsNullOrWhiteSpace(name.Text);
 }

 void SelectRows(bool selected){
  foreach(var row in rows)row.SetSelected(selected,false);
  UpdateActions();
 }

 void Apply(){
  if(review==null)return;
  string revision=review.revision;int[] lines=rows.Where(x=>x.Selected).Select(x=>x.Line).ToArray();
  if(lines.Length>0)WriteReview("正在应用选中的建议…",()=>Speakers.Apply(meetingId,revision,lines),"已更新");
 }
 void Undo(){WriteReview("正在撤销上一次重匹配…",()=>Speakers.Undo(meetingId),"已恢复");}
 async void WriteReview(string pending,Func<int> action,string verb){
  await Run(pending,action,count=>{
   review=null;rows=new ReviewRow[0];suggestions.ItemsSource=rows;
   string message=verb+" "+count+" 句发言人标注。";Status(message);changed(message);
  },true);
 }

 sealed class SegmentEntry {
  public int Line {get; private set;}
  public string Heading {get; private set;}
  public string Text {get; private set;}
  public SegmentEntry(SpeakerLine line){Line=line.line;Heading=line.time+"   "+line.who;Text=line.text;}
 }
 sealed class RosterEntry {
  public string Name {get; private set;}
  public string Role {get; private set;}
  public string Label {get {return Role.Length==0?Name:Name+"  ·  "+Role;}}
  public RosterEntry(string name,string role){Name=name??"";Role=role??"";}
 }
 sealed class ReviewRow : INotifyPropertyChanged {
  readonly SpeakerChange change;
  readonly Action selectionChanged;
  bool selected;
  public ReviewRow(SpeakerChange change,Action selectionChanged){this.change=change;this.selectionChanged=selectionChanged;}
  public int Line {get {return change.line;}}
  public string Description {get {return change.time+"   "+change.before+"  →  "+change.after;}}
  public string Original {get {return change.text;}}
  public string Similarity {get {return "相似度 "+change.score.ToString("0.00");}}
  public bool Selected {get {return selected;}set {SetSelected(value,true);}}
  public event PropertyChangedEventHandler PropertyChanged;
  public void SetSelected(bool value,bool notifySelection){
   if(selected==value)return;
   selected=value;
   if(PropertyChanged!=null)PropertyChanged(this,new PropertyChangedEventArgs("Selected"));
   if(notifySelection)selectionChanged();
  }
 }
}
