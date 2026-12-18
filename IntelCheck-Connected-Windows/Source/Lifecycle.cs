using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

public partial class Studio {
 const string WindowTag="IntelCheck.Personal.UI.v1";
 static bool separateTray; bool autoExit,exitPending;
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint RegisterWindowMessage(string s);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool SetProp(IntPtr w,string name,IntPtr value);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetProp(IntPtr w,string name);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string title);
 [DllImport("user32.dll")] static extern bool PostMessage(IntPtr w,uint msg,IntPtr arg,IntPtr data);
 delegate bool Visitor(IntPtr w,IntPtr p);
 [DllImport("user32.dll")]static extern bool EnumWindows(Visitor cb,IntPtr p);
 static uint commandMessage=RegisterWindowMessage("IntelCheck.Personal.Command.v1");
 static void StartTray(){
  if(FindWindow("IntelCheck.Personal.Tray.v1",null)!=IntPtr.Zero)return;
  Process.Start(new ProcessStartInfo(Path.Combine(Root,"IntelCheck.Tray.exe")){UseShellExecute=false}).Dispose();
 }
 static int CommandFor(string[] args){return args.Contains("--scan-hidden")?2:args.Contains("--pause-hidden")?3:args.Contains("--init-hidden")||args.Contains("--tray")?5:1;}
 static void Forward(int command){EnumWindows(delegate(IntPtr w,IntPtr p){if(GetProp(w,WindowTag)==IntPtr.Zero)return true;PostMessage(w,commandMessage,(IntPtr)command,IntPtr.Zero);return false;},IntPtr.Zero);}
 void BindHost(){
  IntPtr h=new WindowInteropHelper(this).EnsureHandle();SetProp(h,WindowTag,(IntPtr)1);
  HwndSource.FromHwnd(h).AddHook(delegate(IntPtr hwnd,int message,IntPtr wp,IntPtr lp,ref bool handled){if(message==commandMessage){handled=true;int action=wp.ToInt32();Dispatcher.BeginInvoke(new Action(async delegate{await RunTrayCommand(action);}));}return IntPtr.Zero;});
 }
 async Task RunTrayCommand(int cmd){
  if(cmd==1){autoExit=false;Open("Overview");return;}
  if(cmd==4){ShutdownUi();return;}
  if(cmd==2){await Scan();}else if(cmd==3){Pause();}else {
   if(!busy&&!quickRunning&&ApplyRetention(DateTime.UtcNow)){Save();if(IsVisible)Draw(false);}
   else WriteSchedule();
  }
  await ExitWhenIdle();
 }
 async Task ExitWhenIdle(){
  if(!separateTray||!autoExit||busy||quickRunning||exitPending)return;
  exitPending=true;try{
   if(toast!=null)await Task.Delay(8300);
   if(autoExit&&!busy&&!quickRunning&&!IsVisible&&!Dispatcher.HasShutdownStarted)ShutdownUi();
  }finally{exitPending=false;}
 }
 void ShutdownUi(){if(quitting)return;quitting=true;Close();Application.Current.Shutdown();}
 long NextExpiry(){
  if(d.RetentionDays!=7&&d.RetentionDays!=30&&d.RetentionDays!=90)return 0;
  var timestamps=d.History.Select(x=>x.Finished)
   .Concat(d.Items.Where(x=>x.Done).Select(x=>x.ReviewedAt==DateTime.MinValue?x.Seen:x.ReviewedAt))
   .Concat(d.Watches.Select(x=>x.Checked));
  if(d.LastReport!=null)timestamps=timestamps.Concat(new[]{d.LastReport.Finished});
  var oldest=timestamps.Where(t=>t!=DateTime.MinValue).DefaultIfEmpty(DateTime.MinValue).Min();
  return oldest==DateTime.MinValue?0:oldest.ToUniversalTime().AddDays(d.RetentionDays).AddSeconds(1).ToFileTimeUtc();
 }
 void WriteSchedule(){
  if(!separateTray)return;
  var folder=Path.GetDirectoryName(file);Directory.CreateDirectory(folder);string path=Path.Combine(folder,"schedule.txt");
  long due=!d.Watches.Any(x=>x.Enabled)?0:(d.Last==DateTime.MinValue?DateTime.UtcNow:d.Last.AddHours(d.Hours)).ToFileTimeUtc();
  string tmp=path+".tmp";File.WriteAllText(tmp,string.Format(System.Globalization.CultureInfo.InvariantCulture,"{0} {1} {2}",d.Pause?1:0,due,NextExpiry()),Encoding.ASCII);
  if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
  var host=FindWindow("IntelCheck.Personal.Tray.v1",null);if(host!=IntPtr.Zero)PostMessage(host,0x8008,IntPtr.Zero,IntPtr.Zero);
 }
}
