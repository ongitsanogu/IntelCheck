using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;

partial class Verify {
 const BindingFlags F=BindingFlags.NonPublic|BindingFlags.Instance;
 static Studio w; static Profile d; static string data;
 static T Call<T>(string name,params object[] args){return (T)typeof(Studio).GetMethod(name,F).Invoke(w,args);}
 static IEnumerable<DependencyObject> Walk(DependencyObject obj){yield return obj;for(int i=0;i<VisualTreeHelper.GetChildrenCount(obj);i++)foreach(var item in Walk(VisualTreeHelper.GetChild(obj,i)))yield return item;}
 static Button ButtonNamed(string name){return Walk(w).OfType<Button>().FirstOrDefault(b=>Equals(b.Content,name));}
 static void Expect(bool ok,string message){if(!ok)throw new Exception(message);}
 static void Shot(string path){w.UpdateLayout();var v=(FrameworkElement)w.Content;var bmp=new RenderTargetBitmap((int)v.ActualWidth,(int)v.ActualHeight,96,96,PixelFormats.Pbgra32);bmp.Render(v);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));using(var stream=File.Create(path))encoder.Save(stream);}
 static Window Popup(){return (Window)typeof(Studio).GetField("toast",F).GetValue(w);}
 static void ClearPopup(){var popup=Popup();if(popup!=null)popup.Close();}
 static async Task AddedFeatures(){
  d.Quiet=false;Expect(!d.AlertEveryScan,"changes-only default");ClearPopup();
  d.Folder=Path.Combine(data,"missing-again");
  await Call<Task>("Scan");Expect(Popup()!=null,"first unavailable alert");ClearPopup();
  await Call<Task>("Scan");Expect(Popup()==null,"repeated failure full scan");
  await Call<Task>("RunScan",true);Expect(Popup()==null,"repeated failure retry");
  d.Folder=data;await Call<Task>("RunScan",true);Expect(Popup()==null,"quiet recovery");
  d.Folder=Path.Combine(data,"missing-again");
  await Call<Task>("Scan");Expect(Popup()!=null,"alert on regression after recovery");ClearPopup();
  d.Folder=data;var n=new Watch{Kind="Phone",Value="+41000033333",Label="Test number"};
  d.Watches.Add(n);File.AppendAllText(Path.Combine(data,"notice.txt")," +41000033333");
  await Call<Task>("Scan");Expect(Popup()!=null && Walk(Popup()).OfType<TextBlock>().Any(t=>t.Text=="1 new finding"),"new finding alert");ClearPopup();
  await Call<Task>("Scan");Expect(Popup()==null,"duplicate finding stays quiet");
  Call<object>("Go","Settings");w.UpdateLayout();
  var every=Walk(w).OfType<CheckBox>().Single(x=>Equals(x.Content,"Alert after every scan"));
  every.IsChecked=true;every.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
  await Call<Task>("Scan");Expect(Popup()!=null && d.AlertEveryScan,"all scans setting");ClearPopup();
  d.Quiet=true;await Call<Task>("Scan");Expect(Popup()==null,"mute overrides all scans");
  var coverage=new TextBlock();
  await Call<Task>("ShowPhoneCoverage",coverage,null);Expect(coverage.Text.Contains("No saved provider notices") && coverage.Text.Contains("Choose a folder"),"missing local coverage");
  var empty=Directory.CreateDirectory(Path.Combine(data,"empty")).FullName;
  await Call<Task>("ShowPhoneCoverage",coverage,empty);Expect(coverage.Text.Contains("No .txt notices"),"empty folder");
  await Call<Task>("ShowPhoneCoverage",coverage,data);Expect(coverage.Text.Contains(data)&&coverage.Text.Contains("Will search"),"selected folder");
  await Call<Task>("ShowPhoneCoverage",coverage,Path.Combine(data,"absent"));Expect(coverage.Text.Contains("Cannot read"),"unavailable folder");
  d.Items.Add(new Finding{Id="provider-manual",Title="Provider test",Details="Manually recorded notice",Seen=DateTime.MinValue});
  await Call<Task>("ShowPhoneCoverage",coverage,null);Expect(coverage.Text.StartsWith("1 saved provider notice"),"manual coverage");
  d.PhoneKey="legacy-key";await Call<Task>("ShowPhoneCoverage",coverage,null);
  Expect(coverage.Text.Contains("HIBP"),"existing key selects legacy phone source");d.PhoneKey=null;
  Call<object>("Go","Findings");w.UpdateLayout();
  var visible=Walk(w).OfType<TextBlock>().Select(t=>t.Text).ToArray();
  Expect(visible.Contains("First seen "+d.Items.First().Seen.ToLocalTime().ToString("f")) && visible.Contains("First seen date unavailable"),"first-seen labels");
  Expect(visible.Count(t=>t.StartsWith("First seen"))==d.Items.Count,"every finding has a date label");
  Console.WriteLine("PASS: notification transitions, retry, mute and opt-in; both phone forms and local source states; first-seen dates.");
 }
 static async Task WatchHistoryAndWeather(){
  Call<object>("Go","Overview");w.UpdateLayout();
  Expect(Walk(w).OfType<TextBlock>().Any(t=>t.Text=="Services"),"service overview");
  var item=d.Watches[0];int findings=d.Items.Count;
  var checkedAt=item.Checked;var rows=d.History.Count;
  Call<object>("Go","Watchlist");w.UpdateLayout();
  ButtonNamed("Pause").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));w.UpdateLayout();
  Expect(!item.Enabled && d.History.Count==rows && d.Items.Count==findings,"pause preserves profile");
  await Call<Task>("Scan");
  Expect(item.Checked==checkedAt && d.LastReport.Rows.All(r=>r.WatchId!=item.Id),"paused item excluded");
  w.UpdateLayout();ButtonNamed("Resume").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Call<Task>("Scan");
  Expect(item.Enabled && d.LastReport.Rows.Any(r=>r.WatchId==item.Id),"resumed item checked");
  var age=typeof(Studio).GetMethod("LastCheckedText",BindingFlags.NonPublic|BindingFlags.Static);
  Expect((string)age.Invoke(null,new object[]{DateTime.UtcNow.AddDays(-3)})=="Last checked 3 days ago","relative age");
  for(int i=0;i<11;i++)await Call<Task>("Scan");
  Expect(d.History.Count==10 && d.History[0].Finished==d.LastReport.Finished && d.History[9].Finished<=d.History[0].Finished,"bounded history");
  d.Folder=Path.Combine(data,"missing3");await Call<Task>("Scan");Expect(d.History[0].Failures==d.Watches.Count && d.History[0].FailedItems.Length==d.Watches.Count,"failure attribution");
  item.Enabled=false;d.Folder=data;await Call<Task>("RunScan",true);
  Expect(d.History[0].Retry && d.History[0].Total==d.Watches.Count-1 && d.History[0].Failures==0 && d.History[1].Failures==d.Watches.Count,"retry counts and immutable history");
  Call<object>("Go","Overview");w.UpdateLayout();
  ButtonNamed("Scan details").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));w.UpdateLayout();
  Expect(Walk(w).OfType<TextBlock>().Any(t=>t.Text=="Last attempt "+d.LastReport.Finished.ToLocalTime().ToString("F")),"exact local timestamp");
  ButtonNamed("Scan history (10)").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));w.UpdateLayout();
  Expect(Walk(w).OfType<TextBlock>().Any(t=>t.Text.EndsWith("Retry")),"history display");
  var before=w;w=new Studio();w.Show();w.UpdateLayout();typeof(Studio).GetField("quitting",F).SetValue(before,true);before.Close();
  d=(Profile)typeof(Studio).GetField("d",F).GetValue(w);Expect(!d.Watches[0].Enabled && d.History.Count==10 && d.History[0].Retry,"pause and history survive restart");
  foreach(string weather in new[]{"Snow","Rain","Off"}){
   d.Weather=weather;
   foreach(string mode in new[]{"Full","Reduced"}){
    typeof(Studio).GetField("motionMode",BindingFlags.NonPublic|BindingFlags.Static).SetValue(null,mode);
    Call<object>("RefreshBackdrop");await Task.Delay(130);
    var field=(Grid)typeof(Studio).GetField("backdrop",F).GetValue(w);
    if(weather=="Off"){Expect(field==null,"off removes weather");continue;}
    var fall=(TranslateTransform)((Border)field.Children[0]).RenderTransform;
    Expect(fall.HasAnimatedProperties==(mode=="Full"),"atmosphere respects motion");
    if(mode=="Full"){
     w.WindowState=WindowState.Minimized;await Task.Delay(80);Expect(!fall.HasAnimatedProperties,"minimize stops atmosphere");
     w.WindowState=WindowState.Normal;await Task.Delay(80);Expect(fall.HasAnimatedProperties,"restore restarts");
     w.Hide();await Task.Delay(80);Expect(!fall.HasAnimatedProperties,"hide stops atmosphere");
     w.Show();await Task.Delay(80);Expect(fall.HasAnimatedProperties,"show restarts");
    }
   }
  }
  Console.WriteLine("PASS: watch controls, service tile, age and exact time, 10-entry history, retry totals, persistence, snow/rain/off and visibility lifecycle.");
 }
 static async Task Run(){
  var a=new Watch{Kind="Phone",Value="+41000011111",Label="Phone ending 1111"};
  var b=new Watch{Kind="Phone",Value="+41000022222",Label="Phone ending 2222"};
  d.Watches.Add(a);d.Watches.Add(b);d.Folder=data;
  File.WriteAllText(Path.Combine(data,"notice.txt"),"Our fictional notice mentions +41000011111");
  await Call<Task>("Scan");
  var r=d.LastReport;
  Expect(r.Checked==2&&r.NewFindings==1&&r.FindingIds.Count==1,"full scan");
  Expect(Call<string>("ResultHeading",r)=="1 new finding to review","result headline");
  Expect(ButtonNamed("Review finding")!=null,"primary review button");
  var checkedTime=a.Checked;var scheduled=d.Last;
  // A persisted mixed result with exactly one failed item. Keep the first check untouched on retry.
  r.Rows[1].State="Unavailable";r.Rows[1].Detail="Could not reach the source.";
  Call<object>("Draw",false);w.UpdateLayout();
  var review=ButtonNamed("Review finding");
  var mouseKey=typeof(UIElement).GetFields(BindingFlags.NonPublic|BindingFlags.Static).First(x=>x.FieldType==typeof(DependencyPropertyKey)&&x.Name.IndexOf("IsMouseOver",StringComparison.OrdinalIgnoreCase)>=0);
  review.SetValue((DependencyPropertyKey)mouseKey.GetValue(null),true);
  var face=(Border)review.Template.FindName("face",review);
  var caption=(ContentPresenter)review.Template.FindName("caption",review);
  Expect(((SolidColorBrush)face.Background).Color==(Color)ColorConverter.ConvertFromString("#2C3433"),"hover black");
  Expect(((SolidColorBrush)System.Windows.Documents.TextElement.GetForeground(caption)).Color==Colors.White,"hover text white");
  Shot("result-preview.png");review.SetValue((DependencyPropertyKey)mouseKey.GetValue(null),false);
  var other=new Finding{Id="manual",Title="Unrelated notice",Details="Unrelated",Done=true,Seen=DateTime.UtcNow};
  d.Items.Add(other);ButtonNamed("Review finding").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));w.UpdateLayout();
  Expect(!Walk(w).OfType<TextBlock>().Any(t=>t.Text==other.Title),"review scoped to scan");
  ButtonNamed("Mark reviewed").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Call<object>("Go","Overview");
  Expect(Call<string>("ResultHeading",r)=="1 check needs attention","reviewed headline");
  d.Folder=Path.Combine(data,"missing");
  await Call<Task>("RunScan",true);
  Expect(r.Rows[1].State=="Unavailable"&&a.Checked==checkedTime&&d.Last==scheduled,"failed-only retry and schedule");
  d.Folder=data;File.AppendAllText(Path.Combine(data,"notice.txt")," Also +41000022222");
  await Call<Task>("RunScan",true);
  Expect(r.Rows[1].State=="Checked"&&r.Checked==2&&a.Checked==checkedTime&&r.FindingIds.Count==2&&r.NewFindings==2&&Call<string>("ResultHeading",r)=="1 new finding to review","successful merged retry");
  Expect(ButtonNamed("Retry failed checks")==null,"retry removed");
  r.Rows[1].WatchId=null;r.Rows[1].State="Unavailable";Expect(Call<Watch>("RetryWatch",r,r.Rows[1])==b,"legacy retry");
  d.Watches.Add(new Watch{Kind=b.Kind,Label=b.Label});Expect(Call<Watch>("RetryWatch",r,r.Rows[1])==null,"ambiguous legacy retry");
  d.Watches.RemoveAt(2);await Call<Task>("Scan");Expect(Call<string>("ResultHeading",d.LastReport)=="No new findings","clean result");
  w.UpdateLayout();
  Expect(Call<string>("OverviewHeading",d.LastReport)=="1 finding still needs review","older finding survives clean scan");
  Expect(Walk(w).OfType<TextBlock>().Any(x=>x.Text.Contains("No new findings this scan")),"latest scan shown separately");
  // Reload the saved profile through the normal startup path.
  var firstWindow=w;
  w=new Studio();w.Show();w.UpdateLayout();
  typeof(Studio).GetField("quitting",F).SetValue(firstWindow,true);firstWindow.Close();
  d=(Profile)typeof(Studio).GetField("d",F).GetValue(w);
  Expect(ButtonNamed("Review finding")!=null && Call<string>("OverviewHeading",d.LastReport)=="1 finding still needs review","restart");
  d.LastReport.FindingIds=null;Call<object>("Draw",false);w.UpdateLayout();
  ButtonNamed("Review finding").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));w.UpdateLayout();
  Expect(Walk(w).OfType<Button>().Count(x=>Equals(x.Content,"Mark reviewed"))==1 && ButtonNamed("Reopen")==null,"old reports open outstanding findings only");
  ButtonNamed("Mark reviewed").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));w.UpdateLayout();
  Expect(Walk(w).OfType<TextBlock>().Any(x=>x.Text=="All findings reviewed."),"empty queue");
  Call<object>("Go","Overview");w.UpdateLayout();
  Expect(ButtonNamed("Review finding")==null && Call<string>("OverviewHeading",d.LastReport)=="No new findings","clears reminder");
  Call<object>("Go","Findings");w.UpdateLayout();
  ButtonNamed("Reopen").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Call<object>("Go","Overview");w.UpdateLayout();
  Expect(ButtonNamed("Review finding")!=null,"reopen restores reminder");
  var last=d.LastReport;d.LastReport=null;Call<object>("Draw",false);w.UpdateLayout();
  Expect(ButtonNamed("Review finding")!=null,"profile with findings before first report");
  d.LastReport=last;
  d.Folder=null;await Call<Task>("Scan");Expect(d.LastReport.Checked==0&&ButtonNamed("Retry failed checks")==null,"no coverage");
  await AddedFeatures();
  await WatchHistoryAndWeather();
  d.Offline=true;d.Folder=data;
  File.WriteAllText(Path.Combine(data,"sample.txt"),"My address is me@example.org and my service is sample.test.");
  string hash=new string('A',40); File.WriteAllText(Path.Combine(data,"sample.sha1"),hash);
  foreach(var watch in new[]{new Watch{Kind="Email",Value="me@example.org",Label="e"},new Watch{Kind="Service",Value="sample.test",Label="s"},new Watch{Kind="Password",Value=hash,Label="p"}})d.Watches.Add(watch);
  await Call<Task>("Scan");
  Expect(d.LastReport.NewFindings==3,"local email, service and fingerprint matches");
  Call<object>("Go","Overview");w.UpdateLayout();
  Expect(Walk(w).OfType<Border>().Any(x=>x.BorderBrush is SolidColorBrush && ((SolidColorBrush)x.BorderBrush).Color==(Color)ColorConverter.ConvertFromString("#997D4F")),"local mentions use a review tone");
  await ProviderChecks();
  Expect(Walk(w).OfType<Border>().Any(x=>x.BorderBrush is SolidColorBrush && ((SolidColorBrush)x.BorderBrush).Color==(Color)ColorConverter.ConvertFromString("#DD6068")),"persistent high priority alert");
  Shot("connected-preview.png");
  Console.WriteLine("PASS: local scans, persistent red alert, review queue, retries, history, motion and profile reload.");
 }
 static int requests;static bool rateLimited;
 static Task<string> SampleResponse(string url,bool pad,string key){
  requests++;
  if(url.EndsWith("/5BAA6")){Expect(pad,"one-time hash uses padding");return Task.FromResult("1E4C9B93F3F0682250B6CF8331B7EE68FD8:5");}
  if(url=="https://api.xposedornot.com/v1/check-email/owner%40example.org?details=true"){
   Expect(key==null,"email API key isolation");
   if(rateLimited)throw new System.Net.WebException("Fixture offline");
   return Task.FromResult("{\"breaches\":[[\"Example service\"]]}");
  }
  if(url=="https://api.pwnedpasswords.com/range/AAAAA"){
   Expect(pad && key==null,"padded hash prefix only");return Task.FromResult(new string('A',35)+":15");
  }
  if(url=="https://haveibeenpwned.com/api/v3/breaches"){
   Expect(key==null,"catalog is public");return Task.FromResult("[{\"Name\":\"Demo\",\"Title\":\"Sample incident\",\"Domain\":\"demo.test\",\"IsVerified\":true}]");
  }
  if(url.StartsWith("https://haveibeenpwned.com/api/v3/breachedaccount/")){
   Expect(key=="fixture-key","phone API key supplied");return Task.FromResult("[]");
  }
  throw new Exception("Unexpected request in fixture");
 }
 static async Task ProviderChecks(){
  d.Watches.Clear();d.Folder=null;d.Items.Clear();d.Offline=false;d.PhoneKey="fixture-key";d.Quiet=true;
  d.Watches.AddRange(new[]{new Watch{Kind="Email",Value="owner@example.org",Label="Personal email"},new Watch{Kind="Password",Value=new string('A',40),Label="Archive login"},new Watch{Kind="Service",Value="demo.test",Label="Demo service"},new Watch{Kind="Phone",Value="+12025550101",Label="Mobile"}});
  var request=typeof(Studio).GetField("fetch",F);
  request.SetValue(w,Delegate.CreateDelegate(request.FieldType,typeof(Verify).GetMethod("SampleResponse",BindingFlags.Static|BindingFlags.NonPublic)));
  await Call<Task>("Scan");Expect(requests==4 && d.LastReport.Checked==4 && d.LastReport.NewFindings==3,"all provider routes work without local evidence");
  rateLimited=true;await Call<Task>("Scan");Expect(d.LastReport.Checked==3 && d.LastReport.Rows.Count(x=>x.State=="Unavailable")==1,"provider outage isolated");
  rateLimited=false;await Call<Task>("RunScan",true);Expect(requests==9 && d.LastReport.Checked==4 && d.Items.Count==3,"retry and deduplication");
  Call<object>("Go","Settings");w.UpdateLayout();ButtonNamed("Silver snow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));w.UpdateLayout();Shot("silver-snow-test.png");
  ButtonNamed("Midnight waves").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));w.UpdateLayout();Shot("midnight-test.png");
  ButtonNamed("Silver snow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Call<object>("Go","Overview");w.UpdateLayout();await Task.Delay(700);
  var dropdown=Walk(w).OfType<Button>().First(b=>Convert.ToString(b.Content).StartsWith("One-time scan"));
  dropdown.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(150);
  var menu=PresentationSource.CurrentSources.Cast<PresentationSource>().Where(x=>x.RootVisual!=null).SelectMany(x=>Walk(x.RootVisual)).OfType<ContextMenu>().First(m=>m.IsOpen);
  menu.UpdateLayout();Expect(menu.Items.Count==2,"both scan options in open popup");
  var bitmap=new RenderTargetBitmap((int)Math.Ceiling(menu.ActualWidth),(int)Math.Ceiling(menu.ActualHeight),96,96,PixelFormats.Pbgra32);
  bitmap.Render(menu);var pixels=new byte[bitmap.PixelWidth*bitmap.PixelHeight*4];bitmap.CopyPixels(pixels,bitmap.PixelWidth*4,0);
  for(int y=7;y<bitmap.PixelHeight-7;y++){int k=(y*bitmap.PixelWidth+8)*4;Expect(pixels[k]<80 && pixels[k+1]<80 && pixels[k+2]<80,"dark menu gutter");}
  var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using(var file=File.Create("scan-menu-test.png"))png.Save(file);
  menu.IsOpen=false;
  int history=d.History.Count;var saved=d.LastReport;var stamp=d.Last;int watches=d.Watches.Count;int hits=d.Items.Count;
  foreach(string kind in new[]{"Email","Password"}){
   Exception failure=null;var inspect=w.Dispatcher.BeginInvoke(new Action(async delegate{
    var dialog=Application.Current.Windows.OfType<Window>().Single(x=>x.Title=="Scan "+kind.ToLowerInvariant()+" once");
    try{
     dialog.UpdateLayout();
     if(kind=="Email")Walk(dialog).OfType<TextBox>().Single().Text="owner@example.org";
     else Walk(dialog).OfType<PasswordBox>().Single().Password="password";
     Walk(dialog).OfType<Button>().Single(b=>Equals(b.Content,"Scan once")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
     await Until(()=>!(bool)typeof(Studio).GetField("quickRunning",F).GetValue(w));
     dialog.UpdateLayout();
     Expect(Walk(dialog).OfType<TextBlock>().Any(t=>t.Text.Contains(kind=="Email"?"Example service":"Found in Pwned Passwords")),"one-time result "+kind+" "+string.Join(" / ",Walk(dialog).OfType<TextBlock>().Select(t=>t.Text)));
    }catch(Exception ex){failure=ex;}finally{dialog.Close();}
   }),System.Windows.Threading.DispatcherPriority.ApplicationIdle);
   Call<object>("OneTimeDialog",kind);await inspect.Task;if(failure!=null)throw failure;
  }
  Expect(watches==d.Watches.Count && hits==d.Items.Count && history==d.History.Count && saved==d.LastReport && stamp==d.Last,"one-time checks isolated");
  Console.WriteLine("PASS: one-time email and password dialogs, positive results and isolated history.");
  Console.WriteLine("PASS: 4 provider routes, identifier and key handling, unavailable responses, retries and live appearance switching.");
 }
 [STAThread]static void Main(string[] args){try{
  if(args.Contains("--verify-update")){VerifyPublishedUpdate();return;}
  data=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString())).FullName;
  Environment.SetEnvironmentVariable("INTELCHECK_DATA_DIR",data);
  var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};w=new Studio();d=(Profile)typeof(Studio).GetField("d",F).GetValue(w);d.Quiet=true;
  // Disable opening transitions during capture, as a user can in Settings.
  typeof(Studio).GetField("motionMode",BindingFlags.NonPublic|BindingFlags.Static).SetValue(null,"Reduced");
  Call<object>("RefreshBackdrop");w.Show();
  w.Dispatcher.BeginInvoke(new Action(async delegate{try{if(args.Contains("--live"))await LiveChecks();else{UpdateChecks();await ReleaseChecks();if(!args.Contains("--release-only"))await Run();}}catch(Exception ex){Console.Error.WriteLine(ex);Environment.ExitCode=1;}finally{typeof(Studio).GetField("quitting",F).SetValue(w,true);w.Close();app.Shutdown();}}));
  app.Run();
 }catch(Exception ex){Console.Error.WriteLine(ex);Environment.ExitCode=1;}}
}
