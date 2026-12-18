using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

public partial class Studio {
 static string motionMode="Full";
 static bool Moving { get { return motionMode=="Full" || (motionMode=="System" && SystemParameters.ClientAreaAnimation); } }

 static DoubleAnimation Ease(double to,int ms){return new DoubleAnimation(to,TimeSpan.FromMilliseconds(ms)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};}
 void PlayOpening(){
  if(!Moving||!IsVisible||WindowState==WindowState.Minimized)return;
  EnterContent(page);
 }
 static void EnterContent(StackPanel content){
  if(!Moving)return;
  var move=new TranslateTransform();content.RenderTransform=move;
  move.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(26,0,TimeSpan.FromMilliseconds(440)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
  int index=0;foreach(FrameworkElement child in content.Children){
   var fade=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};int delay=Math.Min(index++,5)*44;
   fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0,TimeSpan.Zero));fade.KeyFrames.Add(new LinearDoubleKeyFrame(0,TimeSpan.FromMilliseconds(delay)));
   fade.KeyFrames.Add(new EasingDoubleKeyFrame(1,TimeSpan.FromMilliseconds(delay+310),new SineEase{EasingMode=EasingMode.EaseOut}));child.BeginAnimation(OpacityProperty,fade);
  }
 }
 static void WireHover(Button b){
  var offset=new TranslateTransform();b.RenderTransform=offset;
  b.MouseEnter+=delegate{if(Moving)offset.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(-1.6,TimeSpan.FromMilliseconds(260)){EasingFunction=new ElasticEase{Oscillations=1,Springiness=7,EasingMode=EasingMode.EaseOut}});};
  b.MouseLeave+=delegate{offset.BeginAnimation(TranslateTransform.YProperty,Moving?Ease(0,140):null);};
  b.PreviewMouseLeftButtonDown+=delegate{if(Moving)offset.BeginAnimation(TranslateTransform.YProperty,Ease(1,90));};
  b.LostMouseCapture+=delegate{offset.BeginAnimation(TranslateTransform.YProperty,null);};
 }
 Button ScanAction(){
  var b=Btn(busy?"Scanning…":"Scan now",async delegate{await Scan();},true);
  b.Name="ScanAction";b.IsEnabled=!busy;b.HorizontalAlignment=HorizontalAlignment.Left;
  b.Padding=new Thickness(20,9,20,9);b.Margin=new Thickness(0,15,0,0);
  b.ToolTip=d.Watches.Any(x=>x.Enabled)?"Check saved items":"Choose your first watch item";
  return b;
 }
 void MotionSetting(){
  var p=new StackPanel();p.Children.Add(T("Interface motion",17,White,true));var options=new WrapPanel();
  foreach(string option in new[]{"Full","Reduced","System"}){var n=option;AddBtn(options,(motionMode==n?"✓  ":"")+n,delegate{motionMode=n;d.MotionPreference=n;Save();RefreshBackdrop();Draw(true);});}
  p.Children.Add(options);
  p.Children.Add(T("Atmosphere",16,White,true));var weather=new WrapPanel();
  foreach(string choice in new[]{"Snow","Rain","Off"}){
   string value=choice;weather.Children.Add(Btn(choice=="Snow"?"Silver snow":choice=="Rain"?"Midnight waves":"Off",delegate{d.Weather=value;Save();RefreshBackdrop();Draw(false);},choice==(d.Weather??"Snow")));
  }
  p.Children.Add(weather);
  var preview=new Border{Height=58,ClipToBounds=true,Margin=new Thickness(0,9,0,0),Background=B("#060607"),BorderBrush=Edge,BorderThickness=new Thickness(1)};
  if(d.Weather!="Off")preview.Child=AtmosphereField(d.Weather=="Rain");p.Children.Add(preview);page.Children.Add(Box(p));
 }
}
