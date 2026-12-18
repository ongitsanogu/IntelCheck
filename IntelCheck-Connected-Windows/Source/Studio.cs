using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Web.Script.Serialization;
using System.Threading.Tasks;
using Forms=System.Windows.Forms;
using Path=System.IO.Path;

public class Watch {
 public string Id=Guid.NewGuid().ToString(), Kind, ProtectedValue, Label, Status="Awaiting first check";
 [ScriptIgnore] public string Value {
  get { return PrivateValue.Read(ProtectedValue); }
  set { ProtectedValue=PrivateValue.Protect(value); }
 }
 public bool Enabled=true; public DateTime Checked;
}
public class Profile { public long UpdateTicks; public bool DisableUpdates; public string UpdateTag; public ScanReport LastReport;
 // A missing Offline field identifies an older profile with no saved online choice.
 public bool Offline=true,HelloLock; public int RetentionDays;
 public List<ScanSummary> History=new List<ScanSummary>();
 public string Weather;
 public List<Watch> Watches=new List<Watch>(); public List<Finding> Items=new List<Finding>();
 public List<string> Sites=new List<string>(),Emails=new List<string>(); public DateTime Last; public bool Pause,Quiet,AlertEveryScan; public int Hours=24; public string Folder,ProtectedPhoneKey,MotionPreference;
 [ScriptIgnore] public string PhoneKey {
  get { return PrivateValue.Read(ProtectedPhoneKey); }
  set { ProtectedPhoneKey=PrivateValue.Protect(value); }
 }
}
public class Incident { public string Name,Title,Domain,BreachDate; public string[] DataClasses; public bool IsVerified,IsFabricated,IsSpamList; }
public class Client:WebClient {protected override WebRequest GetWebRequest(Uri u){var r=(HttpWebRequest)base.GetWebRequest(u);r.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);r.Timeout=18000;r.ReadWriteTimeout=18000;r.AllowAutoRedirect=false;return r;}}
public partial class Studio:Window {
 const string AppName="IntelCheck"; static readonly string Root=Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
 readonly string file=Path.Combine(Environment.GetEnvironmentVariable("INTELCHECK_DATA_DIR")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),AppName),"profile.dat");
 JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=16000000}; Profile d=new Profile{Offline=false};
 static Brush B(string hex){var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));brush.Freeze();return brush;}
 static readonly Brush Base=B("#050607"),Panel=B("#0D1012"),Edge=B("#2B2C31"),White=B("#F1F3EF"),Grey=B("#AAAEB6");
 StackPanel rail=new StackPanel(), page=new StackPanel(); Grid layout=new Grid(); ScrollViewer scroll=new ScrollViewer();
 Forms.NotifyIcon tray; Window toast; DispatcherTimer timer=new DispatcherTimer(); bool busy,quitting; string tab="Overview",activity=""; DateTime nextTry;
 static System.Threading.Mutex singleton;
 [STAThread] public static void Main(string[] args){
  int command=CommandFor(args);bool first;singleton=new System.Threading.Mutex(true,@"Local\IntelCheck.Personal",out first);
  if(!first){Forward(command);return;}
  try{separateTray=true;StartTray();
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};var w=new Studio();w.BindHost();w.WriteSchedule();w.autoExit=command!=1;
   w.Dispatcher.BeginInvoke(new Action(async delegate{await w.RunTrayCommand(command);}));
   app.Run();
  }catch(Exception e){MessageBox.Show(e.Message,AppName);}GC.KeepAlive(singleton);
 }
 public Studio(){ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;bool legacy=false;
 if(File.Exists(file))d=ProfileVault.Load(file,json,out legacy);
  if(d.History==null)d.History=new List<ScanSummary>();
 if(d.History.Count==0 && d.LastReport!=null)d.History.Add(ScanSummary.From(d.LastReport,d.LastReport.NewFindings,false));
 foreach(var s in d.Sites)d.Watches.Add(new Watch{Kind="Service",Value=s,Label=s});foreach(var s in d.Emails)d.Watches.Add(new Watch{Kind="Email",Value=s,Label=Mask(s),Enabled=false,Status="Paused"});if(d.Sites.Count+d.Emails.Count>0){d.Sites.Clear();d.Emails.Clear();Save();}
 InitializePrivacy(legacy);BindLock();
 motionMode=d.MotionPreference??"System";Title=AppName;Icon=ImageSrc("logo");Width=Math.Min(1100,SystemParameters.WorkArea.Width);Height=Math.Min(804,SystemParameters.WorkArea.Height);MinWidth=Math.Min(760,Width);MinHeight=Math.Min(480,Height);FontSize=14;WindowStartupLocation=WindowStartupLocation.CenterScreen;Background=Base;Foreground=White;FontFamily=new FontFamily("Inter, Segoe UI Variable Text, Segoe UI");UseLayoutRounding=true;TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
 layout.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(170)});layout.ColumnDefinitions.Add(new ColumnDefinition());SetupStyle();WrapWindow(this,layout,true);layout.Background=Base;RefreshBackdrop();rail.Margin=new Thickness(9,25,9,0);var strip=new Border{Background=Blend("#101213","#070809",90),BorderBrush=Edge,BorderThickness=new Thickness(0,0,1,0),Child=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=rail}};layout.Children.Add(strip);
 scroll.Content=page;scroll.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;scroll.HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;Grid.SetColumn(scroll,1);layout.Children.Add(scroll);page.Margin=new Thickness(27,22,27,24);
 tray=new Forms.NotifyIcon{Text=AppName,Icon=EmbeddedTrayIcon(),Visible=!separateTray};var menu=new Forms.ContextMenuStrip();menu.Items.Add("Open IntelCheck",null,delegate{Open("Overview");});menu.Items.Add("Check now",null,async delegate{await Scan();});menu.Items.Add("Pause / resume",null,delegate{Pause();});menu.Items.Add("Quit",null,delegate{quitting=true;Close();Application.Current.Shutdown();});tray.ContextMenuStrip=menu;tray.DoubleClick+=delegate{Open("Overview");};
 Closing+=delegate(object s,System.ComponentModel.CancelEventArgs e){if(separateTray&&!quitting){if(busy||quickRunning){e.Cancel=true;autoExit=true;Hide();return;}quitting=true;timer.Stop();tray.Dispose();Dispatcher.BeginInvoke(new Action(()=>Application.Current.Shutdown()));}else if(!quitting){e.Cancel=true;Hide();}else{timer.Stop();tray.Dispose();}};
 StateChanged+=delegate{if(WindowState==WindowState.Minimized && d.HelloLock)LockScreen();};
 InitUpdates();timer.Interval=TimeSpan.FromMinutes(1);timer.Tick+=async delegate{if(!busy && !quickRunning && ApplyRetention(DateTime.UtcNow)){Save();Draw(false);}if(!separateTray&&!d.Pause&&d.Watches.Any(x=>x.Enabled)&&DateTime.UtcNow>=nextTry&&DateTime.UtcNow>=d.Last.AddHours(d.Hours))await Scan();};timer.Start();Draw(false);if(!d.Pause&&d.Watches.Any(w=>w.Enabled&&w.Kind=="Phone"&&(w.Status??"").StartsWith("Choose ",StringComparison.Ordinal)))Dispatcher.BeginInvoke(new Action(async delegate{await RequestPhoneScan();}),DispatcherPriority.ApplicationIdle);IsVisibleChanged+=delegate{if(IsVisible)Dispatcher.BeginInvoke(new Action(PlayOpening),DispatcherPriority.Loaded);};}
 void Save(){ProfileVault.Save(file,d,json);WriteSchedule();}
 static System.Drawing.Icon EmbeddedTrayIcon(){var uri=new Uri("pack://application:,,,/IntelCheck;component/intelcheck.ico");using(var input=Application.GetResourceStream(uri).Stream)using(var icon=new System.Drawing.Icon(input,Forms.SystemInformation.SmallIconSize)){return (System.Drawing.Icon)icon.Clone();}}
 static BitmapImage ImageSrc(string name){return new BitmapImage(new Uri("pack://application:,,,/IntelCheck;component/"+name+".png"));}
 static TextBlock T(string s,double size,Brush color,bool bold=false){return new TextBlock{Text=s,FontSize=Math.Max(12,size),Foreground=color,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,5)};}
 static readonly ControlTemplate buttonTemplate=(ControlTemplate)XamlReader.Parse(@"
 <ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>
  <Border Name='face' Background='{TemplateBinding Background}' BorderThickness='1' BorderBrush='{TemplateBinding BorderBrush}' CornerRadius='7' Padding='{TemplateBinding Padding}'>
   <ContentPresenter Name='caption' TextElement.Foreground='{TemplateBinding Foreground}' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center' RecognizesAccessKey='True'/>
  </Border>
  <ControlTemplate.Triggers>
   <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='face' Property='Background' Value='#2C3433'/><Setter TargetName='face' Property='BorderBrush' Value='#83B5AC'/><Setter TargetName='caption' Property='TextElement.Foreground' Value='White'/></Trigger>
   <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='face' Property='BorderBrush' Value='White'/></Trigger>
   <Trigger Property='IsPressed' Value='True'><Setter TargetName='face' Property='Background' Value='#2C3433'/><Setter TargetName='caption' Property='TextElement.Foreground' Value='White'/><Setter TargetName='face' Property='BorderBrush' Value='#CCCCCC'/></Trigger>
   <Trigger Property='IsEnabled' Value='False'><Setter TargetName='face' Property='Opacity' Value='.55'/></Trigger>
  </ControlTemplate.Triggers>
 </ControlTemplate>");
 static Button Btn(string text,Action action,bool light=false){var b=new Button{Content=text,FontSize=13.5,Background=light?B("#E1E3E7"):B("#191D1E"),Foreground=light?Base:White,Padding=new Thickness(12,8,12,8),Margin=new Thickness(0,3,7,3),Cursor=System.Windows.Input.Cursors.Hand,BorderBrush=light?White:Edge,HorizontalContentAlignment=HorizontalAlignment.Center};
 b.Template=buttonTemplate;b.Click+=delegate{action();};PressMotion(b);return b;}
 static Border Box(UIElement child,int pad=16){return new Border{Background=Blend("#F0121516","#F00A0C0D",35),BorderBrush=Edge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),Padding=new Thickness(pad),Child=child,Margin=new Thickness(0,5,0,5)};}
 void Open(string target){autoExit=false;Show();WindowState=WindowState.Normal;Activate();Go(target);}
 bool showUnreviewed;
 void Go(string target){Navigate(target,false);}
 void Navigate(string target,bool unreviewed){showUnreviewed=unreviewed;tab=target;scroll.ScrollToTop();Draw(true);}
 static void Motion(FrameworkElement e){if(!Moving)return;var ease=new CubicEase{EasingMode=EasingMode.EaseOut};e.BeginAnimation(OpacityProperty,new DoubleAnimation(.25,1,TimeSpan.FromMilliseconds(220)));var tr=new TranslateTransform();e.RenderTransform=tr;tr.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(8,0,TimeSpan.FromMilliseconds(240)){EasingFunction=ease});}
 void Pause(){d.Pause=!d.Pause;Save();Draw(false);}
 void Draw(bool animate){
  page.Children.Clear();rail.Children.Clear();
  if(locked){LockedView();return;}
  Navigation();
  page.Children.Add(T(tab,28,White,true));
  page.Children.Add(T(tab=="Overview"?"Personal exposure monitoring":tab=="Watchlist"?"Choose which items to check on each scan.":tab=="Findings"?"Review source reports and track your recovery steps.":tab=="Privacy Center"?"Manage saved data, retention and access on this device.":"Monitoring, sources and appearance.",15,Grey));
  if(tab=="Overview")Dashboard();else if(tab=="Watchlist")Watchlist();else if(tab=="Findings")Findings();else if(tab=="Privacy Center")PrivacyCenter();else Settings();
  if(animate)EnterContent(page);
 }
 static void AddBtn(Panel p,string s,Action a){p.Children.Add(Btn(s,a));}
 static void Lift(Border card,double y){if(!Moving)return;var tr=card.RenderTransform as TranslateTransform;if(tr==null){tr=new TranslateTransform();card.RenderTransform=tr;}tr.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(y,TimeSpan.FromMilliseconds(170)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});}
 static string Mask(string s){int at=s.LastIndexOf('@');return at>0?s.Substring(0,1)+"•••"+s.Substring(at):"•••"+s.Substring(Math.Max(0,s.Length-4));}
 void Watchlist(){
  var bar=new WrapPanel();
  foreach(string k in new[]{"Email","Password","Phone","Service"}){string type=k;AddBtn(bar,"+ "+type,delegate{Edit(type);});}
  page.Children.Add(bar);
  foreach(var item in d.Watches){
   var card=new StackPanel();card.Children.Add(T(item.Label+"  ·  "+item.Kind,16,White,true));
   card.Children.Add(T((item.Enabled?"Active":"Paused")+"  ·  "+item.Status,13,Grey));
   if(item.Checked!=DateTime.MinValue)card.Children.Add(T("Last checked "+item.Checked.ToLocalTime().ToString("g"),12,Grey));
   var actions=new WrapPanel();
   var toggle=Btn(item.Enabled?"Pause":"Resume",delegate{
    if(!CanChange())return;
    if(item.Kind=="Email"&&!item.Enabled){string address,error;if(!EmailAddress.TryNormalize(item.Value,out address,out error)){CorrectEmail(item);return;}}
    item.Enabled=!item.Enabled;Save();Draw(false);
   });
   toggle.IsEnabled=!busy;if(busy)toggle.ToolTip="Available when this scan finishes";actions.Children.Add(toggle);
   if(item.Kind=="Email"){
    string normalized,problem;
    if(!EmailAddress.TryNormalize(item.Value,out normalized,out problem)){
     card.Children.Add(T(problem,14,Coral));AddBtn(actions,"Correct email",()=>CorrectEmail(item));
    }
   }
   AddBtn(actions,"Remove",()=>RemoveDialog(item));
   card.Children.Add(actions);page.Children.Add(Box(card));
  }
  if(!d.Offline||d.Watches.Any(w=>(w.Status??"").Contains("HIBP")))Attribution(page);
 }
 static Window Dialog(Window owner,string title,StackPanel p){var dialog=new Window{Owner=owner,Title=title,Icon=ImageSrc("logo"),Background=Base,Foreground=White,Width=Math.Min(514,SystemParameters.WorkArea.Width),MaxHeight=Math.Max(320,SystemParameters.WorkArea.Height-20),FontSize=14,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner};WrapWindow(dialog,new ScrollViewer{Content=p,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled},false);
 dialog.PreviewKeyDown+=(sender,args)=>{if(args.Key==System.Windows.Input.Key.Escape){dialog.Close();args.Handled=true;}};dialog.Loaded+=delegate{Motion(p);};return dialog;}
 static string PickNoticeFolder(string current){
  using(var picker=new Forms.FolderBrowserDialog()){
   picker.Description="Choose the folder containing your plain-text incident notices";
   if(!string.IsNullOrEmpty(current))picker.SelectedPath=current;
   return picker.ShowDialog()==Forms.DialogResult.OK?picker.SelectedPath:current;
  }
 }
 IEnumerable<Finding> RecordedNotices(){
  return d.Items.Where(x=>x.Details!=null && x.Details.StartsWith("Manually recorded",StringComparison.Ordinal));
 }
 static string DescribeNoticeFolder(string folder){
  try{
   return Directory.EnumerateFiles(folder,"*.txt").Any()?"Will search .txt notices in "+folder:"No .txt notices found in "+folder;
  }catch(IOException){return "Cannot read notice folder: "+folder;}
   catch(UnauthorizedAccessException){return "Cannot read notice folder: "+folder;}
   catch(System.Security.SecurityException){return "Cannot read notice folder: "+folder;}
 }
 async Task ShowPhoneCoverage(TextBlock label,string folder){
  if(!d.Offline && !string.IsNullOrWhiteSpace(d.PhoneKey)){label.Text="HIBP legacy phone index. Checks send your full number to HIBP.";return;}
  int notices=RecordedNotices().Count();
  string summary=notices==0?"No saved provider notices":notices==1?"1 saved provider notice":notices+" saved provider notices";
  label.Tag=folder;
  if(string.IsNullOrWhiteSpace(folder)){
   label.Text=summary+(notices==0?". Choose a folder to give this number coverage.":". These notices will be searched on this device.");return;
  }
  label.Text=summary+". Checking notice folder…";
  string files=await Task.Run(()=>DescribeNoticeFolder(folder));
  if(Equals(label.Tag,folder))label.Text=summary+". "+files;
 }
 void PhoneSources(StackPanel fields,Func<string> current,Action<string> select){
  var label=T("",13,Grey);
  fields.Children.Add(T("Phone check source",13,White,true));fields.Children.Add(label);
  label.Loaded+=async delegate{await ShowPhoneCoverage(label,current());};
  if(d.Offline||string.IsNullOrWhiteSpace(d.PhoneKey))AddBtn(fields,"Choose notice folder",async delegate{
   string folder=PickNoticeFolder(current());select(folder);await ShowPhoneCoverage(label,folder);
  });
 }
 string WatchHint(string kind){
  switch(kind){
   case "Email":return d.Offline?"Add your own email address to search local incident notices.":"Use an address you own. Each check sends the full address to XposedOrNot.";
   case "Password":return "Use a label like “Shopping account”. Never put a password in the label. " +
    (d.Offline?"IntelCheck compares the saved fingerprint with local .sha1 files.":"IntelCheck stores an encrypted fingerprint and sends a five-character prefix to Pwned Passwords.");
   case "Phone":return "Enter your number with a country code. Saving starts a scan of all active watch items.";
   default:return d.Offline?"Search your local notices for a service domain.":"Enter a domain to compare with the Have I Been Pwned public catalog. A match does not establish personal exposure.";
  }
 }
 void Edit(string kind){
  string noticeFolder=d.Folder;
  var fields=new StackPanel{Margin=new Thickness(24)};
  var win=Dialog(this,"Add "+kind.ToLowerInvariant(),fields);
  fields.Children.Add(T(win.Title,22,White,true));
  fields.Children.Add(T(WatchHint(kind),14,Grey));
  var input=kind=="Email"?EmailInput():new TextBox{MaxLength=320,IsUndoEnabled=kind!="Password"};
  input.Margin=new Thickness(0,6,0,6);
  string caption=kind=="Password"?"Password label":kind=="Service"?"Domain":kind;
  System.Windows.Automation.AutomationProperties.SetName(input,caption);
  fields.Children.Add(T(caption,14,White,true));
  fields.Children.Add(input);
  if(kind=="Phone")PhoneSources(fields,()=>noticeFolder,folder=>noticeFolder=folder);
  var pass=new PasswordBox{MaxLength=2048};
  if(kind=="Password"){
   fields.Children.Add(T("Password",14,White,true));
   System.Windows.Automation.AutomationProperties.SetName(pass,"Password");
   fields.Children.Add(pass);
  }
  var error=T("",14,Coral);
  fields.Children.Add(error);
  input.TextChanged+=delegate{error.Text="";};
  pass.PasswordChanged+=delegate{error.Text="";};
  var save=Btn("Save to watchlist",async delegate{
   if(locked||busy||quickRunning){error.Text="Wait for the current scan to finish.";return;}
   string value=input.Text.Trim(),label=value;
   if(kind=="Email"){
    string why;
    if(!EmailAddress.TryNormalize(input.Text,out value,out why)){
     error.Text=why;input.Focus();return;
    }
    label=Mask(value);
   }else if(kind=="Phone"){
    value=Regex.Replace(value,@"[\s().-]","");
    if(value.StartsWith("00"))value="+"+value.Substring(2);
    if(!Regex.IsMatch(value,@"^\+[1-9][0-9]{6,14}$")){error.Text="Include the country code and 7 to 15 digits.";return;}
    label=Mask(value);
   }else if(kind=="Password"){
    if(label.Length==0){error.Text="Enter a label.";return;}
    string why;
    value=ReadFingerprint(pass,label,out why);
    if(value==null){if(why.StartsWith("Use a different"))input.Clear();error.Text=why;return;}
   }else{
    value=value.ToLowerInvariant();
    if(Uri.CheckHostName(value)!=UriHostNameType.Dns||!value.Contains(".")){error.Text="Enter a domain like example.com.";return;}
    label=value;
   }
   if(d.Watches.Any(w=>w.Kind==kind&&string.Equals(w.Value,value,StringComparison.OrdinalIgnoreCase))){
    error.Text="Already on your watchlist.";return;
   }
   if(kind=="Phone")d.Folder=noticeFolder;
   d.Watches.Add(new Watch{Kind=kind,Value=value,Label=label});
   Save();win.Close();
   if(kind=="Phone"){Go("Overview");await RequestPhoneScan();}
   else Draw(false);
  },true);
  save.IsDefault=true;fields.Children.Add(save);
  win.Loaded+=delegate{input.Focus();};
  win.Closed+=delegate{pass.Clear();input.Clear();};
  win.ShowDialog();
 }
 Button ReviewButton(int count){var b=Btn(count==1?"Review finding":"Review findings",()=>Navigate("Findings",true),true);b.Background=HasPriority?B("#EDAAA8"):Amber;b.BorderBrush=ReviewInk;return b;}
 void SourceSettings(){
  var p=new StackPanel();p.Children.Add(T("Scan sources",17,White,true));
  var choices=new WrapPanel();
  foreach(bool offline in new[]{false,true}){
   bool selected=offline;var b=Btn(offline?"Local files":"Online providers",delegate{SwitchSource(selected);},offline==d.Offline);
   b.IsEnabled=!busy&&!quickRunning;choices.Children.Add(b);
  }
  p.Children.Add(choices);p.Children.Add(T(d.Offline?"Checks use your saved notices and fingerprint files.":"XposedOrNot checks your email address. Pwned Passwords receives a five-character hash prefix. Service checks use the public HIBP catalog.",13,Grey));
  page.Children.Add(Box(p));
 }
 void Settings(){ReleaseInfo();SourceSettings();MotionSetting();var p=new StackPanel();p.Children.Add(T("Background checks",17,White,true));p.Children.Add(T("Closing the window keeps IntelCheck in the tray. Quit stops monitoring.",13,Grey));var a=new WrapPanel();AddBtn(a,d.Pause?"Resume":"Pause",Pause);foreach(int h in new[]{6,12,24}){int n=h;AddBtn(a,(h==d.Hours?"✓ ":"")+h+" hours",delegate{d.Hours=n;Save();Draw(false);});}p.Children.Add(a);string run=@"Software\Microsoft\Windows\CurrentVersion\Run";try{using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(run)){bool on=key!=null&&key.GetValue(AppName)!=null;AddBtn(p,on?"Disable launch at sign-in":"Launch at sign-in",delegate{try{using(var writable=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(run)){if(on)writable.DeleteValue(AppName,false);else writable.SetValue(AppName,"\""+System.Reflection.Assembly.GetExecutingAssembly().Location+"\" --tray");}Draw(false);}catch{MessageBox.Show("Windows blocked the startup change.");}});}}catch(System.Security.SecurityException){}page.Children.Add(Box(p));
 var prefs=new StackPanel();prefs.Children.Add(T("Notifications",17,White,true));var every=new CheckBox{Content="Alert after every scan",Foreground=White,IsChecked=d.AlertEveryScan,IsEnabled=!d.Quiet,Margin=new Thickness(0,4,0,8)};
 prefs.Children.Add(T("Desktop alerts announce new findings and newly unavailable checks.",13,Grey));
 every.Click+=delegate{d.AlertEveryScan=every.IsChecked==true;Save();};prefs.Children.Add(every);
 var buttons=new WrapPanel();AddBtn(buttons,d.Quiet?"Enable desktop alerts":"Mute desktop alerts",delegate{d.Quiet=!d.Quiet;Save();Draw(false);});AddBtn(buttons,"Preview notification",delegate{Notify("Notification preview","New exposure alerts appear here.");});prefs.Children.Add(buttons);page.Children.Add(Box(prefs));var folder=new StackPanel();folder.Children.Add(T("Local evidence folder",17,White,true));folder.Children.Add(T(d.Folder??"Choose a local folder for .txt incident notices and .sha1 password fingerprints (one 40-digit hexadecimal hash per line). Saved provider notices are also searched.",13,Grey));AddBtn(folder,"Choose folder",delegate{if(!CanChange())return;var selected=PickNoticeFolder(d.Folder);if(selected!=d.Folder){d.Folder=selected;Save();Draw(false);}});if(!d.Offline){folder.Children.Add(T(d.PhoneKey==null?"Optional online lookup uses your own paid HIBP API key. Coverage is limited to a small set of historical records. Enabling it sends each saved number to HIBP on subsequent scans.":"Phone source: HIBP legacy index. Saved phone numbers are sent to HIBP on each scan.",13,Grey));if(d.PhoneKey==null){var keyInput=new PasswordBox{MaxLength=128,Padding=new Thickness(7)};folder.Children.Add(keyInput);AddBtn(folder,"Enable online phone checks",delegate{if(!CanChange())return;if(!Regex.IsMatch(keyInput.Password,"^[0-9a-fA-F]{32}$")){MessageBox.Show("Enter a 32-character HIBP API key.");return;}d.PhoneKey=keyInput.Password;keyInput.Clear();Save();Draw(false);});}else AddBtn(folder,"Use local notices instead",delegate{if(!CanChange())return;d.PhoneKey=null;Save();Draw(false);});}page.Children.Add(Box(folder));}
 void Notify(string heading,string description){NotifyAt(heading,description,"Findings");}
 void NotifyAt(string heading,string description,string target){if(d.HelloLock){heading="IntelCheck update";description="Unlock the app to view details.";target="Overview";}if(toast!=null)toast.Close();var t=new Window{WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,ShowActivated=false,Topmost=true,ShowInTaskbar=false,Width=350,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize};toast=t;var row=new DockPanel();var icon=new Image{Source=ImageSrc("logo"),Width=44,Height=44,Margin=new Thickness(0,0,14,0)};row.Children.Add(icon);var s=new StackPanel();s.Children.Add(T("IntelCheck",12,Grey));s.Children.Add(T(heading,16,White,true));s.Children.Add(T(description,12,Grey));row.Children.Add(s);t.Content=Box(row);t.Loaded+=delegate{var area=SystemParameters.WorkArea;t.Left=area.Right-t.ActualWidth-16;t.Top=area.Bottom-t.ActualHeight-12;Motion((FrameworkElement)t.Content);};t.MouseLeftButtonUp+=delegate{t.Close();Open(target);};var hide=new DispatcherTimer{Interval=TimeSpan.FromSeconds(8)};hide.Tick+=delegate{hide.Stop();t.Close();};t.Closed+=delegate{hide.Stop();if(toast==t)toast=null;};t.Show();hide.Start();}
 static async Task<string> Get(string url,bool pad=false,string key=null){using(var c=new Client()){c.Encoding=Encoding.UTF8;if(key!=null)c.Headers.Add("hibp-api-key",key);c.Headers["User-Agent"]="IntelCheck-Personal/3.2";if(pad)c.Headers.Add("Add-Padding","true");var req=c.DownloadStringTaskAsync(url);if(await Task.WhenAny(req,Task.Delay(20000))!=req){c.CancelAsync();throw new TimeoutException();}return await req;}}
 delegate Task<string> Request(string url,bool pad=false,string key=null);
 Request fetch=Get;
 WrapPanel ScanChoices(){
  var row=new WrapPanel{Margin=new Thickness(0,12,0,0)};
  var scan=ScanAction();scan.Margin=new Thickness(0,3,7,3);row.Children.Add(scan);
  row.Children.Add(OneTimeButton());return row;
 }
 static readonly ControlTemplate scanMenuTemplate=(ControlTemplate)XamlReader.Parse(@"
 <ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ContextMenu'>
  <Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' Padding='4' CornerRadius='6'>
   <ItemsPresenter/>
  </Border>
 </ControlTemplate>");
 static readonly ControlTemplate scanOptionTemplate=(ControlTemplate)XamlReader.Parse(@"
 <ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='MenuItem'>
  <Border Name='row' Background='Transparent' Padding='12,7' CornerRadius='3'>
   <ContentPresenter ContentSource='Header' RecognizesAccessKey='True'/>
  </Border>
  <ControlTemplate.Triggers>
   <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='row' Property='Background' Value='#303034'/></Trigger>
  </ControlTemplate.Triggers>
 </ControlTemplate>");
 Button OneTimeButton(){
  var menu=new ContextMenu{Template=scanMenuTemplate,Background=B("#111113"),Foreground=White,BorderBrush=Edge};
  foreach(string kind in new[]{"Email","Password"}){
   string type=kind;var option=new MenuItem{Template=scanOptionTemplate,Foreground=White,Header="Scan "+type.ToLowerInvariant()+" once"};
   option.Click+=delegate{OneTimeDialog(type);};menu.Items.Add(option);
  }
  var b=Btn("One-time scan ▾",()=>menu.IsOpen=true);b.Background=B("#16302D");b.Foreground=Mint;b.BorderBrush=B("#3F736B");b.IsEnabled=!busy&&!quickRunning;menu.PlacementTarget=b;
  menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;return b;
 }
 const string NoCoverage="No local evidence available for this check.";
 static bool ContainsNumber(string text,string number){string digits=number.Substring(1);string pattern=@"(?<![0-9])(?:\+|00)"+string.Join(@"[ ().\-]*",digits.Select(c=>c.ToString()).ToArray())+@"(?![0-9])";return Regex.IsMatch(text??"",pattern);}
 static bool Mention(string body,Watch w){
  if(w.Kind=="Phone")return ContainsNumber(body,w.Value);
  string chars=w.Kind=="Email"?@"\w.@%+\-":@"\w.\-";
  return Regex.IsMatch(body,"(?<!["+chars+"])"+Regex.Escape(w.Value)+@"(?![\w\-]|\.[\w])",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
 }
 static List<string> SearchFiles(string folder,Watch w,out int count){
  count=0;var hits=new List<string>();
  if(string.IsNullOrWhiteSpace(folder))return hits;
  var drive=new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder)));
  if(folder.StartsWith(@"\\")||drive.DriveType==DriveType.Network)throw new IOException("Choose a folder on this device.");
  bool hashes=w.Kind=="Password";
  string fingerprint=hashes?w.Value:null;
  foreach(var f in Directory.EnumerateFiles(folder,hashes?"*.sha1":"*.txt")){
   bool match=false;
   if(hashes){
    using(var reader=File.OpenText(f)){string line;while((line=reader.ReadLine())!=null){
     string hash=line.Trim();if(hash.Length==0)continue;
     if(hash.Length!=40 || !hash.All(Uri.IsHexDigit))throw new FormatException();
     count++;if(string.Equals(hash,fingerprint,StringComparison.OrdinalIgnoreCase))match=true;
    }}
   }else{
    if(new FileInfo(f).Length>2097152)throw new IOException();
    var body=File.ReadAllText(f);if(string.IsNullOrWhiteSpace(body))continue;
    count++;match=Mention(body,w);
   }
   if(match)hits.Add(Path.GetFileName(f));
  }
  return hits;
 }
}
