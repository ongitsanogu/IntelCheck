using System;
using System.Linq;
using System.IO;
using System.Net;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;

public class CheckResult { public string WatchId,Label,Kind,State,Detail,Source; public int? Matches; public DateTime Attempted,LastSuccess; }
public class ScanReport {
 public string SourceMode; public DateTime Finished; public int Total,NewFindings;
 public List<string> FindingIds;
 public List<CheckResult> Rows=new List<CheckResult>();
 public int Checked {get{return Rows.Count(r=>r.State=="Checked");}}
 public string CountText {get{return Checked+" of "+Total+" checked";}}
}
public class ScanSummary {
 public DateTime Finished;
 public int Total,Checked,NewFindings,Failures;
 public bool Retry;
 public string[] FailedItems,WatchIds;
 public static ScanSummary From(ScanReport report,int findings,bool retry){
  var failed=report.Rows.Where(row=>row.State=="Unavailable").ToArray();
  return new ScanSummary{Finished=report.Finished,Total=report.Total,Checked=report.Checked,NewFindings=findings,
   Failures=failed.Length,Retry=retry,WatchIds=report.Rows.Select(x=>x.WatchId).ToArray(),FailedItems=failed.Select(row=>row.Kind+" · "+row.Label).ToArray()};
 }
}
public partial class Studio {
 ScanReport active;string currentItem;bool showRows;
 Border progressFill;Grid progressTrack;TextBlock progressStatus,progressCount;
 bool showHistory;
 static string LastCheckedText(DateTime finished){
  var elapsed=DateTime.UtcNow-finished.ToUniversalTime();
  if(elapsed.TotalMinutes<1)return "Last checked just now";
  int count;string unit;
  if(elapsed.TotalHours<1){count=(int)elapsed.TotalMinutes;unit="minute";}
  else if(elapsed.TotalDays<1){count=(int)elapsed.TotalHours;unit="hour";}
  else{count=(int)elapsed.TotalDays;unit="day";}
  return "Last checked "+count+" "+unit+(count==1?"":"s")+" ago";
 }
 void TrackScanAge(TextBlock badge,DateTime finished,bool complete){
  Func<string> caption=()=>complete?LastCheckedText(finished):LastCheckedText(finished).Replace("Last checked","Last attempt");
  badge.Text=caption();
  var tick=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMinutes(1)};
  tick.Tick+=delegate{badge.Text=caption();};
  Action sync=delegate{
   if(badge.IsLoaded && badge.IsVisible && WindowState!=WindowState.Minimized){badge.Text=caption();tick.Start();}
   else tick.Stop();
  };
  EventHandler state=delegate{sync();};
  badge.IsVisibleChanged+=delegate{sync();};badge.Loaded+=delegate{StateChanged+=state;sync();};
  badge.Unloaded+=delegate{StateChanged-=state;tick.Stop();};
 }
 void HistoryChart(StackPanel card){
  var chart=new WrapPanel{Margin=new Thickness(0,8,0,6)};var detail=T("",13,Grey);
  var runs=d.History.AsEnumerable().Reverse().ToArray();
  foreach(var item in runs){
   var run=item;string caption=run.Finished.ToLocalTime().ToString("g")+"  ·  "+run.Checked+" / "+run.Total+" checked  ·  "+run.NewFindings+" new findings";
   var b=Btn("",()=>detail.Text=caption);
   b.Width=34;b.Height=42;b.Padding=new Thickness(4);b.ToolTip=caption;
   System.Windows.Automation.AutomationProperties.SetName(b,caption);
   var bars=new Grid{Height=28,Width=15,Background=B("#31404A")};
   bars.Children.Add(new Border{Background=B(run.Failures>0?"#CDA777":"#9DCFC2"),Height=28.0*run.Checked/Math.Max(1,run.Total),VerticalAlignment=VerticalAlignment.Bottom});
   b.Content=bars;chart.Children.Add(b);
  }
  card.Children.Add(chart);card.Children.Add(detail);
 }
 void HistoryPanel(){
  if(d.History.Count==0)return;
  var card=new StackPanel();var button=Btn(showHistory?"Hide scan history":"Scan history ("+d.History.Count+")",delegate{showHistory=!showHistory;Draw(false);});
  button.HorizontalAlignment=HorizontalAlignment.Left;card.Children.Add(button);
  HistoryChart(card);
  if(showHistory)foreach(var run in d.History){
   card.Children.Add(T(run.Finished.ToLocalTime().ToString("G")+(run.Retry?"  ·  Retry":""),14,White,true));
   card.Children.Add(T(run.Checked+" of "+run.Total+" checked   ·   "+run.NewFindings+(run.NewFindings==1?" new finding":" new findings")+"   ·   "+run.Failures+(run.Failures==1?" failure":" failures"),13,Grey));
   if(run.FailedItems!=null && run.FailedItems.Length>0)card.Children.Add(T(string.Join(", ",run.FailedItems),12,Grey));
  }
  page.Children.Add(Box(card,14));
 }
 int PendingFindings(ScanReport report){
  if(report.FindingIds==null)return report.NewFindings;
  return d.Items.Count(f=>!f.Done && report.FindingIds.Contains(f.Id));
 }
 string ResultHeading(ScanReport report){
  int pending=PendingFindings(report);
  if(report.FindingIds==null && pending>0)return pending+(pending==1?" new finding":" new findings")+" in last scan";
  if(pending>0)return pending==1?"1 new finding to review":pending+" new findings to review";
  int missing=report.Total-report.Checked;
  if(missing>0)return missing==1?"1 check needs attention":missing+" checks need attention";
  if(report.NewFindings>0)return "All new findings reviewed";
  if(report.Checked>0 && report.Rows.All(row=>row.Matches==0))return "No exposure found in the sources checked.";
  return "No new findings";
 }
 int OpenFindingCount {get{return d.Items.Count(f=>!f.Done);}}
 string ReviewHeading(ScanReport report,int count){
  if(report!=null && report.FindingIds!=null && PendingFindings(report)==count)
   return count==1?"1 new finding to review":count+" new findings to review";
  return count==1?"1 finding still needs review":count+" findings still need review";
 }
 string OverviewHeading(ScanReport report){
  int count=OpenFindingCount;
  return count>0?ReviewHeading(report,count):ResultHeading(report);
 }
 // Legacy rows have masked labels only. Retry a legacy row only when its owner is unambiguous.
 Watch RetryWatch(ScanReport report,CheckResult row){
  if(row.State!="Unavailable")return null;
  if(!string.IsNullOrEmpty(row.WatchId))return d.Watches.FirstOrDefault(w=>w.Enabled && w.Id==row.WatchId);
  var matches=d.Watches.Where(w=>w.Kind==row.Kind && w.Label==row.Label).ToArray();
  if(matches.Length!=1 || !matches[0].Enabled || report.Rows.Count(r=>r.Kind==row.Kind && r.Label==row.Label)!=1)return null;
  return matches[0];
 }
 bool retrying;
 static string Issue(Exception ex){
  if(ex is InvalidEmailException)return ex.Message;
  if(ex is DirectoryNotFoundException)return "Notice folder missing. Choose its new location in Settings.";
  if(ex is UnauthorizedAccessException)return "Folder access denied. Choose a readable notice folder.";
  if(ex is TimeoutException)return "Source timed out. Run the scan again later.";
  var web=ex as WebException;if(web!=null){var http=web.Response as HttpWebResponse;
   if(http!=null){int code=(int)http.StatusCode;if(code==429)return "Provider limit reached. Try again later.";if(code==401||code==403)return "Provider rejected access. Check the source settings.";return "Provider returned HTTP "+code+". Try again later.";}
   return "Could not reach the source. Check your connection and try again.";
  }
  if(ex is FormatException)return "Unexpected provider response. Try again later.";
  return "Source could not complete the check. Review the source and try again.";
 }
 void UpdateProgress(){
  if(active==null)return;double ratio=(double)active.Rows.Count/Math.Max(1,active.Total);
  // Fast local checks can finish before WPF raises Loaded for the new panel.
  if(dialReadout!=null)dialReadout.Text=active.Rows.Count.ToString("00");
  if(progressArc!=null)progressArc.Data=ProgressGeometry(ratio);
  if(TaskbarItemInfo!=null)TaskbarItemInfo.ProgressValue=ratio;
  if(progressStatus==null)return;
  progressStatus.Text=currentItem;progressCount.Text=active.Rows.Count+" / "+active.Total+" processed";
  double end=progressTrack.ActualWidth*ratio;if(Moving)progressFill.BeginAnimation(WidthProperty,Ease(end,240));else progressFill.Width=end;
 }
 bool HasPriority {get{return d.Items.Any(x=>!x.Done&&IsUrgent(x));}}
 Brush ReviewInk {get{return HasPriority?Coral:Amber;}}
 void AlertFinish(Border box){
  if(!HasPriority){box.Background=Blend("#19160F","#090A0B",25);box.BorderBrush=B("#997D4F");return;}
  box.Background=Blend("#1B1013","#080809",25);box.BorderBrush=B("#DD6068");
  box.BorderThickness=new Thickness(1);
 }
 void PreviewOutstanding(StackPanel panel){
  foreach(var finding in d.Items.Where(f=>!f.Done).OrderByDescending(IsUrgent).ThenBy(f=>Priority(f)=="Information").ThenByDescending(f=>f.Seen).Take(2)){
   var title=Label(Priority(finding)+"   ·   "+finding.Title,15,PriorityColor(finding),true);title.Margin=new Thickness(0,5,0,3);panel.Children.Add(title);
  }
 }
 void ReportPanel(){
  var r=busy?active:d.LastReport;
  int pending=OpenFindingCount;
  if(r==null){
   if(pending>0){
    var inbox=new StackPanel();
    inbox.Children.Add(Label(ReviewHeading(null,pending),28,ReviewInk,true)); PreviewOutstanding(inbox);inbox.Children.Add(ScanChoices());
    var review=ReviewButton(pending);review.HorizontalAlignment=HorizontalAlignment.Left;
    review.Margin=new Thickness(0,10,0,0);inbox.Children.Add(review);var alert=Box(inbox,22);AlertFinish(alert);page.Children.Add(alert);
   }
   if(pending==0){if(d.Watches.Count==0)FirstScan();else Hero();}return;
  }
  var missing=r.Total-r.Checked;var tone=busy?Mint:pending>0?ReviewInk:missing>0?B("#E3C18B"):B("#D1D3D7");
  var panel=new StackPanel();var top=new DockPanel();var badge=Label(busy?"SCANNING":LastCheckedText(r.Finished),11,tone,true);if(!busy)TrackScanAge(badge,r.Finished,missing==0);var source=Label(r.SourceMode=="Local"?"LOCAL SCAN":r.SourceMode=="Online"?"EXPOSURE SCAN":"MIXED SOURCES",11,White,true);source.Margin=new Thickness(0,0,15,0);top.Children.Add(source);top.Children.Add(badge);panel.Children.Add(top);
  var heading=Label(busy?(retrying?"Retrying failed checks":"Scanning your watchlist"):OverviewHeading(r),30,pending>0&&!busy?ReviewInk:White,true);heading.Margin=new Thickness(0,8,0,3);panel.Children.Add(heading);
  if(pending>0)PreviewOutstanding(panel);
  if(!busy && r.Rows.Any(row=>row.State=="Invalid email"))panel.Children.Add(LinkButton("Correct email in Watchlist",()=>Go("Watchlist")));
  if(busy){
   if(pending>0)panel.Children.Add(Label(ReviewHeading(null,pending),15,White));
   progressStatus=Label(currentItem,14,Grey);panel.Children.Add(progressStatus);
   progressTrack=new Grid{Height=6,Margin=new Thickness(0,16,0,6),Background=B("#36393D"),ClipToBounds=true};
   progressFill=new Border{Background=tone,HorizontalAlignment=HorizontalAlignment.Left,CornerRadius=new CornerRadius(3),Width=0};progressTrack.Children.Add(progressFill);panel.Children.Add(progressTrack);
   progressCount=Label(r.Rows.Count+" / "+r.Total+" processed",12,Grey);panel.Children.Add(progressCount);
   progressTrack.SizeChanged+=delegate{UpdateProgress();};
  }else{
   string latest=r.NewFindings==0?"No new findings this scan":r.NewFindings+(r.NewFindings==1?" new finding this scan":" new findings this scan");
   panel.Children.Add(Label(pending>0?latest+"   ·   "+r.CountText:r.CountText,15,Grey));
   if(missing>0){
    var reasons=r.Rows.Where(row=>row.State!="Checked").Select(row=>row.Detail).Distinct().ToArray();
    panel.Children.Add(T(reasons.Length==1?reasons[0]:"Open scan details for each source response.",13,Grey));
   }
   var actions=new WrapPanel{Margin=new Thickness(0,8,0,0)};panel.Children.Add(actions);
   bool canRetry=r.Rows.Any(row=>RetryWatch(r,row)!=null);
   if(pending>0)actions.Children.Add(ReviewButton(pending));
   if(canRetry)actions.Children.Add(Btn("Retry failed checks",async delegate{await RunScan(true);},pending==0));
   if(r.Rows.Any(row=>row.State=="No coverage"||row.State=="Setup needed"))AddBtn(actions,"Open settings",()=>Go("Settings"));
   if(pending==0&&!canRetry){var scanButton=ScanAction();scanButton.Margin=new Thickness(0,3,8,3);actions.Children.Add(scanButton);}
   else AddBtn(actions,"Scan all",async delegate{await Scan();});
   actions.Children.Add(OneTimeButton());
   AddBtn(actions,showRows?"Hide details":"Scan details",delegate{showRows=!showRows;Draw(false);});
   if(showRows)panel.Children.Add(T((missing>0?"Last attempt ":"Last checked ")+r.Finished.ToLocalTime().ToString("F"),14,White,true));
   if(showRows)foreach(var row in r.Rows){var t=T(row.Kind+" · "+row.Label+"   /   "+row.State+"   /   "+(row.Source??"Earlier check")+
    (row.Attempted==DateTime.MinValue?"":"   /   "+row.Attempted.ToLocalTime().ToString("g"))+"\n"+row.Detail+(row.State=="Checked"?"":row.LastSuccess==DateTime.MinValue?"\nNo successful check on record.":"\nLast successful check "+row.LastSuccess.ToLocalTime().ToString("g")),14,Grey);t.Margin=new Thickness(0,10,0,3);panel.Children.Add(t);}
  }
  var surface=new Grid();surface.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});surface.ColumnDefinitions.Add(new ColumnDefinition());Grid.SetColumn(panel,1);panel.VerticalAlignment=VerticalAlignment.Center;surface.Children.Add(panel);
  var seal=ScanDial(busy,!busy&&pending>0,r);seal.Width=134;seal.Height=134;seal.Margin=new Thickness(0,0,25,0);seal.VerticalAlignment=VerticalAlignment.Top;surface.Children.Add(seal);
  surface.SizeChanged+=delegate{
   bool compact=surface.ActualWidth<610;
   seal.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
   heading.FontSize=compact?24:30;
  };
  var box=Box(surface,22);box.BorderBrush=Edge;box.Background=Blend("#111215","#060607",52);if(pending>0&&!busy)AlertFinish(box);page.Children.Add(box);
 }
 bool phoneScanPending;
 async Task RequestPhoneScan(){if(busy){phoneScanPending=true;return;}await Scan();}
 Task Scan(){return RunScan(false);}
 async Task RunScan(bool failedOnly){
  if(busy || quickRunning)return;
  ApplyRetention(DateTime.UtcNow);
  var previous=d.LastReport;
  var targets=new Dictionary<CheckResult,Watch>();
  if(failedOnly){
   if(previous==null)return;
   foreach(var row in previous.Rows){var watch=RetryWatch(previous,row);if(watch!=null)targets.Add(row,watch);}
   if(targets.Count==0)return;
  }
  var watches=failedOnly?targets.Values.ToArray():d.Watches.Where(w=>w.Enabled).ToArray();
  if(watches.Length==0){activity="Add or enable a watch item to start.";if(IsVisible)Go("Watchlist");return;}
  retrying=failedOnly;
  var r=new ScanReport{SourceMode=d.Offline?"Local":"Online",Total=watches.Length,FindingIds=new List<string>()};active=r;busy=true;showRows=false;currentItem="Preparing sources";activity="";
  TaskbarItemInfo=new TaskbarItemInfo{ProgressState=TaskbarItemProgressState.Normal};
  Exception catalogError=null;
  int startingOpen=OpenFindingCount;
  int newFindings=0,newFailures=0;
  var priorFailures=new HashSet<string>();
  if(previous!=null)foreach(var row in previous.Rows){
   var watch=RetryWatch(previous,row);if(watch!=null)priorFailures.Add(watch.Id);
  }

  try{
   if(IsVisible){if(tab=="Overview"||tab=="Watchlist"||tab=="Settings")Draw(false);else Navigation();}
   Incident[] catalog=null;
   if(!d.Offline && watches.Any(w=>w.Kind=="Service"))try{currentItem="Loading service breach reports";UpdateProgress();catalog=json.Deserialize<Incident[]>(await fetch("https://haveibeenpwned.com/api/v3/breaches"));if(catalog==null||catalog.Length==0)throw new FormatException();}catch(Exception ex){catalogError=ex;}
   foreach(var w in watches){
    currentItem="Checking "+w.Kind.ToLowerInvariant()+" · "+w.Label;UpdateProgress();
    var row=new CheckResult{WatchId=w.Id,Kind=w.Kind,Label=w.Label,State="Checked",Source=SourceFor(w,d)};
    try{
     if(w.Kind=="Service"&&catalogError!=null)throw catalogError;
     if(!d.Offline&&w.Kind=="Phone"&&!string.IsNullOrEmpty(d.PhoneKey))await Task.Delay(6200);
     row.Matches=await Check(w,catalog);

     if(w.Status==NoCoverage)row.State="No coverage";
    }catch(InvalidEmailException ex){row.State="Invalid email";w.Status=ex.Message;w.Enabled=false;}
    catch(Exception ex){row.State="Unavailable";w.Status=Issue(ex);}
    if(row.State=="Unavailable" && !priorFailures.Contains(w.Id))newFailures++;
    row.Attempted=DateTime.UtcNow;row.LastSuccess=w.Checked;row.Detail=w.Status;r.Rows.Add(row);if(IsVisible && tab=="Overview" && OpenFindingCount!=startingOpen){Draw(false);startingOpen=OpenFindingCount;}UpdateProgress();
   }
   newFindings=r.FindingIds.Count;
   r.Finished=DateTime.UtcNow;
   d.History.Insert(0,ScanSummary.From(r,newFindings,failedOnly));
   if(d.History.Count>10)d.History.RemoveRange(10,d.History.Count-10);
   if(failedOnly){
    var replacements=r.Rows.ToDictionary(row=>row.WatchId);
    previous.Rows=previous.Rows.Select(row=>targets.ContainsKey(row)?replacements[targets[row].Id]:row).ToList();
    if(previous.FindingIds!=null)previous.FindingIds.AddRange(r.FindingIds);
    previous.NewFindings+=r.FindingIds.Count;
    if(previous.SourceMode!=r.SourceMode)previous.SourceMode=null;
    previous.Finished=r.Finished;
    r=previous;
   }else{
    r.NewFindings=r.FindingIds.Count;d.Last=r.Finished;
   }
   d.LastReport=r;Save();
  }finally{
   busy=false;retrying=false;active=null;nextTry=DateTime.UtcNow.AddMinutes(5);TaskbarItemInfo.ProgressState=TaskbarItemProgressState.None;
   if(IsVisible){if(tab=="Findings"||tab=="Watchlist"||tab=="Privacy Center"||tab=="Settings")Draw(false);else if(tab=="Overview"){Draw(false);if(page.Children.Count>2)Motion((FrameworkElement)page.Children[2]);}else Navigation();}
  }
  if(!d.Quiet && (d.AlertEveryScan || newFindings>0 || newFailures>0)){
   string title=newFindings==0?"Scan complete":newFindings+(newFindings==1?" new finding":" new findings");
   string detail=r.CountText;
   if(newFailures>0){
    string failures=newFailures+(newFailures==1?" check became unavailable":" checks became unavailable");
    if(newFindings==0)title=failures;else detail=failures+". "+detail;
   }else if(newFindings==0 && r.Checked<r.Total)title="Scan needs attention";
   NotifyAt(title,detail,"Overview");
  }
  if(phoneScanPending){phoneScanPending=false;await Scan();}await ExitWhenIdle();
 }
}
