using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Markup;
using System.Windows.Automation;

public partial class Studio {
 static LinearGradientBrush Blend(string a,string b,double angle){return new LinearGradientBrush((Color)ColorConverter.ConvertFromString(a),(Color)ColorConverter.ConvertFromString(b),angle);}
 static TextBlock Label(string s,double size,Brush ink,bool strong=false){var t=T(s,size,ink,strong);t.Margin=new Thickness(0);return t;}
 static void Chrome(Window w,bool resize){
  w.WindowStyle=WindowStyle.None;
  WindowChrome.SetWindowChrome(w,new WindowChrome{CaptionHeight=0,ResizeBorderThickness=new Thickness(resize?6:0),CornerRadius=new CornerRadius(12),GlassFrameThickness=new Thickness(0),UseAeroCaptionButtons=false});
 }
 static FrameworkElement Caption(Window w,bool full){
  var bar=new DockPanel{Height=40,Background=B("#08090A"),LastChildFill=true};
  var right=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,5,8,5)};DockPanel.SetDock(right,Dock.Right);bar.Children.Add(right);
  Action<string,string,Action> control=(symbol,name,act)=>{var b=Btn(symbol,act);b.FontFamily=new FontFamily("Segoe MDL2 Assets");b.FontSize=10;b.Padding=new Thickness(0);b.Margin=new Thickness(1);b.Width=36;b.Background=Brushes.Transparent;b.BorderBrush=Brushes.Transparent;b.ToolTip=name;AutomationProperties.SetName(b,name);right.Children.Add(b);};
  if(full){control("\uE921","Minimize",()=>w.WindowState=WindowState.Minimized);control("\uE922","Maximize or restore",()=>w.WindowState=w.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized);}
  control("\uE8BB",full?"Close to tray":"Close",()=>w.Close());
  var grip=new DockPanel{Background=Brushes.Transparent,LastChildFill=false,Margin=new Thickness(12,0,0,0)};
  var logo=new Image{Source=ImageSrc("logo"),Width=26,Height=26,Margin=new Thickness(0,0,8,0)};grip.Children.Add(logo);
  var word=Label("IntelCheck",15,White,true);word.VerticalAlignment=VerticalAlignment.Center;grip.Children.Add(word);bar.Children.Add(grip);
  grip.MouseLeftButtonDown+=(o,e)=>{if(full&&e.ClickCount==2){w.WindowState=w.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;}else if(e.LeftButton==MouseButtonState.Pressed){try{w.DragMove();}catch(InvalidOperationException){}}};return bar;
 }
 static void WrapWindow(Window w,UIElement inner,bool full){
  Chrome(w,full);var frame=new DockPanel{Background=Base,LastChildFill=true};var cap=Caption(w,full);DockPanel.SetDock(cap,Dock.Top);frame.Children.Add(cap);frame.Children.Add(inner);w.Content=new Border{BorderBrush=B("#34414B"),BorderThickness=new Thickness(1),Background=Base,Child=frame};
 }
 void SetupStyle(){
  foreach(var type in new[]{typeof(TextBox),typeof(PasswordBox)}){var style=new Style(type);style.Setters.Add(new Setter(Control.BackgroundProperty,B("#242529")));style.Setters.Add(new Setter(Control.ForegroundProperty,White));style.Setters.Add(new Setter(Control.BorderBrushProperty,B("#525459")));style.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(10,7,10,7)));Application.Current.Resources[type]=style;}
  var chrome=(ResourceDictionary)XamlReader.Parse(@"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'><Style TargetType='ScrollBar'><Setter Property='Width' Value='7'/><Setter Property='Background' Value='Transparent'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Grid Background='Transparent'><Track Name='PART_Track' Orientation='{TemplateBinding Orientation}' IsDirectionReversed='True'><Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0'/></Track.DecreaseRepeatButton><Track.Thumb><Thumb MinHeight='25'><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='#494B50' CornerRadius='3' Margin='1'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb><Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0'/></Track.IncreaseRepeatButton></Track></Grid></ControlTemplate></Setter.Value></Setter></Style></ResourceDictionary>");Application.Current.Resources.MergedDictionaries.Add(chrome);
 }
 static void PressMotion(Button b){WireHover(b);}
 void Navigation(){
  rail.Children.Clear();if(locked)return;
  foreach(var name in new[]{"Overview","Watchlist","Findings","Privacy Center","Settings"}){var n=name;var b=Btn("",()=>Go(n));AutomationProperties.SetName(b,n);var g=new Grid{Width=127};g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(27)});g.ColumnDefinitions.Add(new ColumnDefinition());var icon=Glyph(n,tab==n?"#EEEEF1":"#A8A8AD");icon.HorizontalAlignment=HorizontalAlignment.Left;g.Children.Add(icon);var txt=Label(n,14,tab==n?White:Grey,tab==n);Grid.SetColumn(txt,1);g.Children.Add(txt);txt.ClearValue(TextBlock.ForegroundProperty);b.Foreground=tab==n?White:Grey;b.Content=g;b.Padding=new Thickness(9,10,5,10);b.Margin=new Thickness(0,2,0,2);b.Background=tab==n?(Brush)Blend("#29292D","#17171A",0):Brushes.Transparent;b.BorderBrush=tab==n?Edge:Brushes.Transparent;rail.Children.Add(b);}
  if(d.HelloLock)rail.Children.Add(LinkButton("Lock now",LockScreen));
  if(tab!="Overview"&&(busy||d.LastReport!=null)){
   var result=Btn(busy?"Scan in progress":OverviewHeading(d.LastReport),()=>Go("Overview"));
   result.Content=Label(busy?"Scan in progress":OverviewHeading(d.LastReport),12,White,true);
   result.Margin=new Thickness(0,22,0,0);rail.Children.Add(result);
  }
 }
 static void Ambient(FrameworkElement element,DependencyProperty prop,Animatable target,double from,double to,double seconds,Window w){
  if(!Moving)return;
  var anim=new DoubleAnimation(from,to,TimeSpan.FromSeconds(seconds)){RepeatBehavior=RepeatBehavior.Forever,AutoReverse=true,EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}};
  EventHandler state=null;DependencyPropertyChangedEventHandler visible=null;Action sync=()=>{target.BeginAnimation(prop,element.IsVisible&&w.WindowState!=WindowState.Minimized?anim:null);};state=delegate{sync();};visible=delegate{sync();};
  element.Loaded+=delegate{w.StateChanged+=state;element.IsVisibleChanged+=visible;sync();};element.Unloaded+=delegate{w.StateChanged-=state;element.IsVisibleChanged-=visible;target.BeginAnimation(prop,null);};
 }
 FrameworkElement backdrop;
 static DrawingBrush AtmosphereInk(bool midnight,int depth){
  const int tile=360;
  var graph=new DrawingGroup{ClipGeometry=new RectangleGeometry(new Rect(0,0,tile,tile))};
  var rand=new Random(1903+depth);
  using(var dc=graph.Open()){
   dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,tile,tile));
   if(midnight){
    // Seamless wave contours in two offset sheets.
    for(int i=-3;i<11;i++){
     double baseline=i*48+depth*15;
     var geo=new StreamGeometry();
     using(var c=geo.Open()){
      for(int x=0;x<=tile;x+=3){
       double phase=x*2*Math.PI/tile;
       var pt=new Point(x,baseline+23*Math.Sin(phase+.6*depth)+8*Math.Sin(2*phase+1.7));
       if(x==0)c.BeginFigure(pt,false,false);else c.LineTo(pt,true,false);
      }
     }
     dc.DrawGeometry(null,new Pen(B(depth==0?"#555C6373":"#363B414F"),depth==0?1.1:.7),geo);
    }
   }else{
    // Frozen silver flecks with occasional diffraction glints.
    for(int i=0;i<(depth==0?72:29);i++){
     double x=rand.Next(4,tile-4),y=rand.Next(4,tile-4);
     double size=depth==0?.45+rand.NextDouble()*.6:1+rand.NextDouble()*.7;
     var ink=new SolidColorBrush(Color.FromArgb((byte)(55+rand.Next(105)),223,229,239));
     dc.DrawEllipse(ink,null,new Point(x,y),size,size);
     if(depth==1 && i%7==0){
      var pen=new Pen(ink,.7);dc.DrawLine(pen,new Point(x-3.1,y),new Point(x+3.1,y));dc.DrawLine(pen,new Point(x,y-4),new Point(x,y+4));
     }
    }
   }
  }
  graph.Freeze();var brush=new DrawingBrush(graph){TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,tile,tile)};
  brush.Freeze();return brush;
 }
 Grid AtmosphereField(bool midnight){
  var field=new Grid{ClipToBounds=true,IsHitTestVisible=false};
  for(int i=0;i<2;i++){
   var shift=new TranslateTransform();
   var layer=new Border{Background=AtmosphereInk(midnight,i),Margin=midnight?new Thickness(-360,0,0,0):new Thickness(0,-360,0,0),RenderTransform=shift};
   field.Children.Add(layer);
   if(!Moving)continue;
   var prop=midnight?TranslateTransform.XProperty:TranslateTransform.YProperty;
   var loop=new DoubleAnimation(0,360,TimeSpan.FromSeconds(midnight?38+i*13:34-i*13)){RepeatBehavior=RepeatBehavior.Forever};
   Action sync=()=>shift.BeginAnimation(prop,layer.IsLoaded&&layer.IsVisible&&WindowState!=WindowState.Minimized?loop:null);
   EventHandler state=delegate{sync();};
   layer.Loaded+=delegate{StateChanged+=state;sync();};
   layer.IsVisibleChanged+=delegate{sync();};
   layer.Unloaded+=delegate{StateChanged-=state;shift.BeginAnimation(prop,null);};
  }
  return field;
 }
 void RefreshBackdrop(){
  if(backdrop!=null)layout.Children.Remove(backdrop);backdrop=null;
  if(d.Weather=="Off")return;
  var field=AtmosphereField(d.Weather=="Rain");backdrop=field;Grid.SetColumn(field,1);layout.Children.Insert(0,field);
 }
 static FrameworkElement Glyph(string name,string color){
  string path;
  switch(name){
   case "Overview":path="M2,12 L12,3 22,12 12,21 Z M7,12 L12,8 17,12 12,16 Z";break;
   case "Watchlist":path="M2,12 Q12,-1 22,12 Q12,25 2,12 Z M9,12 A3,3 0 1 0 15,12 A3,3 0 1 0 9,12";break;
   case "Findings":path="M3,19 L8,19 12,5 16,15 21,15";break;
   case "Privacy Center":path="M12,2 L21,6 V11 Q21,18 12,22 Q3,18 3,11 V6 Z M8,12 L11,15 16,9";break;
   case "Settings":path="M3,6 H9 M14,6 H21 M3,16 H14 M18,16 H21 M9,3 V9 H13 V3 Z M14,13 V19 H18 V13 Z";break;
   case "Email":path="M2,5 H22 V19 H2 Z M2,6 L12,13 22,6";break;
   case "Password":path="M4,10 H20 V21 H4 Z M7,10 V7 A5,5 0 0 1 17,7 V10 M12,14 V17";break;
   case "Phone":path="M7,2 H17 Q19,2 19,4 V20 Q19,22 17,22 H7 Q5,22 5,20 V4 Q5,2 7,2 Z M10,18 H14";break;
   default:path="M3,5 H21 V19 H3 Z M3,9 H21 M6,7 H8";break;
  }
  return new System.Windows.Shapes.Path{Data=Geometry.Parse(path),Stroke=B(color),StrokeThickness=1.5,StrokeLineJoin=PenLineJoin.Round,Stretch=Stretch.Uniform,Width=18,Height=18,VerticalAlignment=VerticalAlignment.Center};
 }
 // A calibrated dial shows completed checks. Only active scans have a rotating sweep.
 System.Windows.Shapes.Path progressArc;
 static Geometry ProgressGeometry(double ratio){
  if(ratio<=0)return Geometry.Empty;
  if(ratio>=1)return new EllipseGeometry(new Point(80,80),53,53);
  double angle=2*Math.PI*ratio;
  var g=new StreamGeometry();
  using(var ctx=g.Open()){
   ctx.BeginFigure(new Point(80,27),false,false);
   ctx.ArcTo(new Point(80+Math.Sin(angle)*53,80-Math.Cos(angle)*53),new Size(53,53),0,ratio>.5,SweepDirection.Clockwise,true,false);
  }
  g.Freeze();return g;
 }
 TextBlock dialReadout;
 FrameworkElement ScanDial(bool scanning,bool alert,ScanReport report){
  var grid=new Grid{Width=160,Height=160};
  var disc=new DrawingGroup();Brush accent=scanning?Mint:alert?(HasPriority?B("#FC6B73"):Amber):B("#F1F1F4");
  using(var dc=disc.Open()){
   var center=new Point(80,80);dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,160,160));
   dc.DrawEllipse(B("#0B0B0E"),new Pen(B("#303038"),1),center,74,74);
   dc.DrawEllipse(null,new Pen(B("#292930"),1),center,55,55);
   double ratio=report==null?0:(double)report.Checked/Math.Max(1,report.Total);
   for(int n=0;n<64;n++){
    double a=n*Math.PI/32-Math.PI/2;double dx=Math.Cos(a),dy=Math.Sin(a);double inner=n%4==0?60:65;
    var pen=new Pen(alert||n<ratio*64?accent:B(n%4==0?"#929299":"#43434B"),n%4==0?1.8:1.1);
    dc.DrawLine(pen,new Point(80+inner*dx,80+inner*dy),new Point(80+70*dx,80+70*dy));
   }
  }
  disc.Freeze();grid.Children.Add(new Image{Source=new DrawingImage(disc)});
  var words=new StackPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
  int count=alert?OpenFindingCount:report==null?d.Watches.Count:scanning?report.Rows.Count:report.Checked;
  var number=Label(count.ToString("00"),32,accent,true);number.HorizontalAlignment=HorizontalAlignment.Center;words.Children.Add(number);
  var unit=Label(alert?"TO REVIEW":report==null?"WATCHED":scanning?"PROCESSED":"CHECKED",9,Grey,true);unit.HorizontalAlignment=HorizontalAlignment.Center;words.Children.Add(unit);grid.Children.Add(words);
  if(scanning){
   dialReadout=number;
   progressArc=new System.Windows.Shapes.Path{Data=ProgressGeometry((double)report.Rows.Count/Math.Max(1,report.Total)),Stroke=Mint,StrokeThickness=3};
   grid.Children.Add(progressArc);
   var marker=new Grid{RenderTransformOrigin=new Point(.5,.5)};var spin=new RotateTransform();marker.RenderTransform=spin;
   marker.Children.Add(new Border{VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Center,Width=3,Height=11,Margin=new Thickness(0,7,0,0),CornerRadius=new CornerRadius(1),Background=accent});
   grid.Children.Add(marker);
   if(Moving){
    var sweep=new DoubleAnimation(0,360,TimeSpan.FromSeconds(2.4)){RepeatBehavior=RepeatBehavior.Forever};
    Action sync=()=>spin.BeginAnimation(RotateTransform.AngleProperty,marker.IsLoaded&&marker.IsVisible&&WindowState!=WindowState.Minimized?sweep:null);
    EventHandler state=delegate{sync();};marker.Loaded+=delegate{StateChanged+=state;sync();};
    marker.IsVisibleChanged+=delegate{sync();};marker.Unloaded+=delegate{StateChanged-=state;spin.BeginAnimation(RotateTransform.AngleProperty,null);};
   }
  }
  return new Viewbox{Child=grid,Stretch=Stretch.Uniform};
 }
 void Hero(){
  var hero=new Grid{MinHeight=190};hero.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1.25,GridUnitType.Star)});hero.ColumnDefinitions.Add(new ColumnDefinition());
  var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};hero.Children.Add(stack);
  stack.Children.Add(Label("●   MONITOR READY",11,B("#CCCCD0"),true));
  var title=Label(d.Pause?"Schedule paused":d.Watches.Count==0?"Ready for your first scan":"Ready to scan",31,White,true);title.Margin=new Thickness(0,12,0,6);stack.Children.Add(title);
  stack.Children.Add(Label(d.Watches.Count==0?"Add your first watch item to start checking for exposure.":d.Watches.Count(w=>w.Enabled)+" enabled items in your watchlist.",14,Grey));
  stack.Children.Add(ScanChoices());var art=ScanDial(false,false,null);Grid.SetColumn(art,1);hero.Children.Add(art);
  var outer=Box(hero,22);outer.Background=Blend("#161619","#080809",12);page.Children.Add(outer);
 }
 void Dashboard(){
  ReportPanel();
  if(d.Watches.Count>0||d.LastReport!=null)ScheduleBar();
  SourceStrip(d.LastReport);
  var last=d.Items.OrderByDescending(x=>x.Seen).FirstOrDefault();
  if(last!=null){
   var link=Btn("",()=>FindingDialog(this,last,false));
   var latest=new DockPanel();
   var tag=Label("LATEST FINDING",12,PriorityColor(last),true);tag.Margin=new Thickness(0,2,14,0);latest.Children.Add(tag);
   latest.Children.Add(Label(last.Title+"   →",15,White,true));
   link.Content=latest;link.HorizontalContentAlignment=HorizontalAlignment.Stretch;link.Padding=new Thickness(16,12,16,12);
   AutomationProperties.SetName(link,"Latest finding "+last.Title);
   page.Children.Add(link);
  }
  var title=new DockPanel{Margin=new Thickness(0,17,0,4)};var manage=Btn("Manage watchlist",()=>Go("Watchlist"));DockPanel.SetDock(manage,Dock.Right);title.Children.Add(manage);var heading=Label("Watchlist",21,White,true);heading.VerticalAlignment=VerticalAlignment.Center;title.Children.Add(heading);page.Children.Add(title);
  var rows=new StackPanel();int i=0;var names=new[]{"Email addresses","Passwords","Phone numbers","Services"};
  foreach(var type in new[]{"Email","Password","Phone","Service"}){
   string kind=type;var row=new DockPanel{Margin=new Thickness(0,3,0,3)};
   var add=Btn("+",()=>Edit(kind));add.ToolTip="Add "+kind.ToLowerInvariant();AutomationProperties.SetName(add,(string)add.ToolTip);add.Padding=new Thickness(10,3,10,3);DockPanel.SetDock(add,Dock.Right);row.Children.Add(add);
   var icon=Glyph(type,"#DDDDE0");icon.Margin=new Thickness(0,0,14,0);row.Children.Add(icon);
   int count=d.Watches.Count(w=>w.Kind==kind),enabled=d.Watches.Count(w=>w.Kind==kind&&w.Enabled);
   var countText=Label(count==0?"None saved":enabled+" active"+(enabled==count?"":"  ·  "+(count-enabled)+" paused"),14,enabled>0?Mint:Grey);countText.Margin=new Thickness(8,0,16,0);countText.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(countText,Dock.Right);row.Children.Add(countText);
   var label=Label(names[i++],15,White);label.VerticalAlignment=VerticalAlignment.Center;row.Children.Add(label);
   rows.Children.Add(new Border{BorderThickness=new Thickness(0,0,0,i==4?0:1),BorderBrush=Edge,Child=row});
  }
  page.Children.Add(Box(rows,14));
  if(activity!="")page.Children.Add(T(activity,13,Grey));
  if(!d.Offline||d.LastReport!=null&&d.LastReport.SourceMode!="Local"||last!=null&&last.Source==HIBP)Attribution(page);
  HistoryPanel();
 }
}
