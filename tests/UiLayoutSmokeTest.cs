using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using U_Wii_X_Fusion.Core.Settings;
using U_Wii_X_Fusion;
using U_Wii_X_Fusion.Core.Models;
class UiLayoutSmokeTest {
 static BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
 static void Check(bool ok,string label) { if(!ok) throw new Exception("FAIL: "+label); Console.WriteLine("PASS: "+label); }
 static void Capture(Window w,string name) {
  w.UpdateLayout(); Pump(Task.Delay(120));
  var root=(FrameworkElement)w.Content; var bitmap=new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth+root.Margin.Left+root.Margin.Right),(int)Math.Ceiling(root.ActualHeight+root.Margin.Top+root.Margin.Bottom),96,96,PixelFormats.Pbgra32);bitmap.Render(root);
  var png=new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap)); var folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"screenshots"); Directory.CreateDirectory(folder);using(var fs=File.Create(Path.Combine(folder,name+".png"))) png.Save(fs);
 }
 static void Bounds(Window w,FrameworkElement e,string name) {var root=(FrameworkElement)w.Content;var rect=e.TransformToAncestor(root).TransformBounds(new Rect(0,0,e.ActualWidth,e.ActualHeight));Check(rect.X>=-1&&rect.Y>=-1&&rect.Right<=root.ActualWidth+1&&rect.Bottom<=root.ActualHeight+1&&e.ActualHeight>0,name+" contained "+rect);}
 static T FindParent<T>(DependencyObject element) where T:DependencyObject { while(element!=null){if(element is T found)return found;element=VisualTreeHelper.GetParent(element);}return null;}
 static object Get(MainWindow w,string n) { return typeof(MainWindow).GetField(n,flags).GetValue(w); }
 static object Call(MainWindow w,string n,params object[] a) { return typeof(MainWindow).GetMethod(n,flags).Invoke(w,a); }
 static void Pump(Task task) { var end=DateTime.UtcNow.AddSeconds(25); while(!task.IsCompleted && DateTime.UtcNow<end) {var fr=new DispatcherFrame(); var t=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(10)}; t.Tick+=(s,e)=>{t.Stop();fr.Continue=false;};t.Start();Dispatcher.PushFrame(fr);} if(!task.IsCompleted) throw new Exception("Timeout"); task.GetAwaiter().GetResult(); }
 [STAThread] static int Main() { try {
  SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
  var app=new App();app.InitializeComponent();app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
  var w=new MainWindow(); w.ShowActivated=false; w.ShowInTaskbar=false; w.WindowStartupLocation=WindowStartupLocation.Manual; w.Left=-10000; w.Top=-10000; w.Show();
  w.UpdateLayout();
  Check(w.ActualHeight<=SystemParameters.WorkArea.Height && w.ActualHeight<=680+1,"Main initial height fits current monitor");
  string f=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixtures");
  var wg=(List<GameInfo>)Get(w,"_directoryGames"); var wu=(List<GameInfo>)Get(w,"_wiiuGames"); var xg=(List<GameInfo>)Get(w,"_xboxGames");
  var dirs=new[]{Path.Combine(f,"wii"),Path.Combine(f,"wii","ngc")};
  Pump((Task)Call(w,"ScanWiiPathsAsync",dirs,false,wg)); Check(wg.Count==2,"Wii+NGC combined and overlapping paths deduplicated");
  Check(wg.Any(g=>g.Size==1357),"Split WBFS size"); Check(wg.Any(g=>g.Size==3195),"NGC multidisc + sys total");
  wg[0].IsSelected=true; Pump((Task)Call(w,"ScanWiiPathsAsync",dirs,false,wg)); Check(wg.Count==2&&wg[0].IsSelected&&wg.Any(g=>g.Size==3195),"Repeated scan keeps selections and correct size");
  var grid=(DataGrid)Get(w,"dgGames"); var search=(TextBox)Get(w,"txtWiiSearch"); search.Text="ZZG001"; Pump(Task.Delay(350));Check(grid.Items.Count==1,"Debounced Wii ID search"); search.Text="";Pump(Task.Delay(350));Check(grid.Items.Count==2,"Clear search restores all rows");
  Pump((Task)Call(w,"ScanWiiUPathsAsync",(object)new[]{Path.Combine(f,"wiiu")}));Check(wu.Count==2&&wu.Any(g=>g.Size==2436),"Wii U base/DLC/update grouped");
  Pump((Task)Call(w,"ScanWiiUPathsAsync",(object)new[]{Path.Combine(f,"wiiu")}));Check(wu.Count==2,"Wii U repeated scan deduplicated");
  Pump((Task)Call(w,"ScanAndAddXboxGamesFromDirectory",Path.Combine(f,"xbox")));Check(xg.Count==3,"Xbox ISO plus XEX folders");
  Pump((Task)Call(w,"ScanAndAddXboxGamesFromDirectory",Path.Combine(f,"xbox")));Check(xg.Count==3,"Xbox repeat scan deduplicated");
  int ticks=0; var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(20)}; timer.Tick+=(s,e)=>ticks++;timer.Start();
  var slow=(Task)Call(w,"RunScanAsync",new Func<List<GameInfo>>(()=>{Thread.Sleep(330);return new List<GameInfo>();}),null);Pump(slow);timer.Stop();Check(ticks>=5,"Dispatcher remains responsive during worker scan (ticks="+ticks+")"); Check(w.IsEnabled,"Interface re-enabled after scan");
  int changes=0;var g2=new GameInfo();g2.PropertyChanged+=(s,e)=>changes++;g2.IsSelected=false;g2.IsSelected=true;g2.IsSelected=true;Check(changes==1,"Selection notification only on actual changes");
  var progress=new ProgressDialog {Owner=w,OnLoaded=()=>{}}; progress.Show(); var token=progress.CancellationToken; progress.Close();Check(token.IsCancellationRequested&&progress.IsVisible,"Closing conversion requests cancellation without destroying dialog");progress.Complete();Check(!progress.IsVisible,"Completed conversion dialog closes");

  SettingsManager.GetSettings().UseEnglish=false; Call(w,"ApplyLanguage");
  foreach(var pair in new[]{new {Tab="tabWii",Grid="dgGames",List=wg,Prefix="Wii",Search="txtWiiSearch",Add="btnAddSource"},new{Tab="tabWiiU",Grid="dgGamesWiiU",List=wu,Prefix="WiiU",Search="txtWiiUSearch",Add="btnWiiUAddSource"},new{Tab="tabXbox",Grid="dgGamesXbox",List=xg,Prefix="Xbox",Search="txtXboxSearch",Add="btnXboxAddSource"}}){
   for(int i=0;i<14;i++)pair.List.Add(new GameInfo{GameId="TEST"+i.ToString("00"),Title="Sample collection "+(i+1),ChineseTitle="\u793a\u4f8b\u6e38\u620f "+(i+1),Platform=pair.Prefix,Format=".iso",Size=1024L*1024*(i+15),Synopsis="\u8fd9\u662f\u7528\u4e8e\u5e03\u5c40\u9a8c\u8bc1\u7684\u5408\u6210\u793a\u4f8b\u3002\u6e38\u620f\u8be6\u60c5\u4f1a\u5728\u53f3\u4fa7\u8fd9\u91cc\u663e\u793a\u3002"});
   ((TabItem)Get(w,pair.Tab)).IsSelected=true;Call(w,"Apply"+pair.Prefix+"Filters");var dg=(DataGrid)Get(w,pair.Grid);dg.SelectedIndex=3;w.UpdateLayout();Pump(Task.Delay(150));
   Check(dg.ActualHeight>300,pair.Prefix+" list height at 1280");Bounds(w,(FrameworkElement)Get(w,pair.Search),pair.Prefix+" search");Bounds(w,(FrameworkElement)Get(w,pair.Add),pair.Prefix+" add");Check(((Button)Get(w,pair.Add)).Tag is Geometry,pair.Prefix+" vector icon"); Capture(w,pair.Prefix+"-1280");
   w.Width=1100;w.Height=700;w.UpdateLayout();Pump(Task.Delay(150));Bounds(w,dg,pair.Prefix+" list at min size");Check(dg.ActualHeight>220,pair.Prefix+" list height at min size");Bounds(w,(FrameworkElement)Get(w,pair.Search),pair.Prefix+" search at minimum");Capture(w,pair.Prefix+"-1100");w.Width=1280;w.Height=880;
  }
  ((TabItem)Get(w,"tabWii")).IsSelected=true;w.UpdateLayout();Pump(Task.Delay(100));var src=(Button)Get(w,"btnListSourceDirectory");Check(src.Background!=null,"Active source button themed");
  // Test advanced filter toggle without touching any storage.
  Call(w,"BtnWiiFilterToggle_Click",null,null);w.UpdateLayout();Check(((StackPanel)Get(w,"pnlWiiFilterContent")).Visibility==Visibility.Visible,"Advanced filters expand");Call(w,"BtnWiiFilterToggle_Click",null,null);
  foreach(var theme in new[]{"Default","Blue","Green","Purple","Orange","Cyan"}){App.SwitchTheme(theme);w.UpdateLayout();Pump(Task.Delay(50));Check(((Button)Get(w,"btnAddSource")).Tag is Geometry,"Theme "+theme+" retains glyph");if(theme=="Blue")Capture(w,"Wii-blue");}
  App.SwitchTheme("Default");((TabItem)Get(w,"tabSettings")).IsSelected=true;w.Width=1100;w.Height=700;w.UpdateLayout();Pump(Task.Delay(80));Bounds(w,(FrameworkElement)Get(w,"btnSaveSettings"),"Pinned settings save");Capture(w,"Settings-1100");
  SettingsManager.GetSettings().UseEnglish=true;Call(w,"ApplyLanguage");((TabItem)Get(w,"tabWii")).IsSelected=true;w.UpdateLayout();Pump(Task.Delay(100));Bounds(w,(FrameworkElement)Get(w,"btnWiiPluginEditor"),"English header button");Capture(w,"Wii-English-1100");
  SettingsManager.GetSettings().UseEnglish=false;Call(w,"ApplyLanguage");
  // Exercise a smaller logical desktop (e.g. 1366x768 at 125% scaling).
  w.Width=1280;w.Height=880;w.Left=300;w.Top=100;
  App.FitWindowToArea(w,new Rect(0,0,1092,570));w.UpdateLayout();Pump(Task.Delay(100));
  Check(w.Width<=1073&&w.Height<=551&&w.Top>=0&&w.Top+w.Height<=571,"Main clamped to 1092x570 work area "+w.Width+"x"+w.Height+" @ "+w.Left+","+w.Top);
  foreach(var pair in new[]{new{Tab="tabWii",Grid="dgGames",Info="txtGameInfo",Synopsis="txtSynopsis"},new{Tab="tabWiiU",Grid="dgGamesWiiU",Info="txtGameInfoWiiU",Synopsis="txtSynopsisWiiU"},new{Tab="tabXbox",Grid="dgGamesXbox",Info="txtGameInfoXbox",Synopsis="txtSynopsisXbox"}}){
   ((TabItem)Get(w,pair.Tab)).IsSelected=true;w.UpdateLayout();Pump(Task.Delay(100));
   var dg=(DataGrid)Get(w,pair.Grid); Bounds(w,dg,pair.Tab+" compact list");Check(dg.ActualHeight>=120,pair.Tab+" compact rows");
   var synopsis=(TextBlock)Get(w,pair.Synopsis);var sv=FindParent<ScrollViewer>(synopsis);Bounds(w,sv,pair.Tab+" compact details scroll");
   Capture(w,pair.Tab+"-compact");
  }
  ((TabItem)Get(w,"tabSettings")).IsSelected=true;w.UpdateLayout();Pump(Task.Delay(80));Bounds(w,(FrameworkElement)Get(w,"btnSaveSettings"),"Compact settings save");
  var dialogs=new Window[]{new WiiPluginEditorWindow(),new WiiGameQueryWindow(),new WiiUGameQueryWindow(),new Xbox360GameQueryWindow(),new AuroraDatabaseWindow()};
  foreach(var d in dialogs){
   d.ShowActivated=false;d.ShowInTaskbar=false;d.Show();d.UpdateLayout();Pump(Task.Delay(150));
   Check(d.ActualHeight<=680+1&&d.ActualHeight<=SystemParameters.WorkArea.Height,d.GetType().Name+" initial height");
   d.Height=900;d.Top=100;App.FitWindowToArea(d,new Rect(0,0,1092,570));d.UpdateLayout();Pump(Task.Delay(100));
   Check(d.Height<=551&&d.Top+d.Height<=571,d.GetType().Name+" compact screen "+d.Width+"x"+d.Height);
   var data=d.FindName(d is WiiPluginEditorWindow?"dgRoms":d is AuroraDatabaseWindow?"dgData":"dgGames") as FrameworkElement;
   Bounds(d,data,d.GetType().Name+" list");Check(data.ActualHeight>=100,d.GetType().Name+" usable list");
   if(d is WiiPluginEditorWindow){
    Bounds(d,(FrameworkElement)d.FindName("txtTitlesPath"),"Plugin footer path");
    Bounds(d,(FrameworkElement)d.FindName("btnMameToTitles"),"Plugin wrapped toolbar");
   } else if(d is AuroraDatabaseWindow) Bounds(d,(FrameworkElement)d.FindName("btnSave"),"Aurora save");
   else {
    var details=(StackPanel)d.FindName("spGameDetails");
    for(int i=0;i<35;i++)details.Children.Add(new TextBlock{Text="Synthetic detail line "+i,Foreground=(Brush)app.FindResource("TextSecondary")});
    d.UpdateLayout();var scroll=FindParent<ScrollViewer>(details);Check(scroll!=null&&scroll.ScrollableHeight>0,d.GetType().Name+" details can scroll");scroll.ScrollToBottom();d.UpdateLayout();Check(scroll.VerticalOffset>0,d.GetType().Name+" scroll reaches bottom");
    Bounds(d,scroll,d.GetType().Name+" detail viewport");
    Bounds(d,(FrameworkElement)d.FindName("btnSearch"),d.GetType().Name+" search");
   }
   Capture(d,d.GetType().Name+"-compact");d.Close();
  }
  // Invoke the actual independent Emulation Wii entry and exercise the window against synthetic SD contents.
  ((TabItem)Get(w,"tabWii")).IsSelected=true;w.UpdateLayout();Pump(Task.Delay(80));
  var entry=(Button)Get(w,"btnEmulationWii");Bounds(w,entry,"Emulation Wii independent entry");
  var sd=Path.Combine(f,"emulation-wii");var appDir=Path.Combine(sd,"apps","emulation_wii");
  Directory.CreateDirectory(Path.Combine(sd,"roms","pgm"));Directory.CreateDirectory(Path.Combine(appDir,"covers","pgm"));
  File.WriteAllBytes(Path.Combine(sd,"roms","pgm","fixture.zip"),new byte[]{80,75,3,4,1});
  File.WriteAllText(Path.Combine(appDir,"catalog.tsv"),"EMULATION_WII_V1\nPGM\tFixture Title\tTest\t\t\tfixture\t\tpgm/fixture.zip\n");
  var pixels=new byte[U_Wii_X_Fusion.Core.EmulationWii.GxCover.Length]; for(int j=0;j<pixels.Length;j+=4){pixels[j]=30;pixels[j+1]=80;pixels[j+2]=180;pixels[j+3]=255;}
  File.WriteAllBytes(Path.Combine(appDir,"covers","pgm","fixture.zip.gx"),U_Wii_X_Fusion.Core.EmulationWii.GxCover.Encode(pixels));
  Exception managerError=null;bool managerOpened=false;
  var closeTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(200)};
  closeTimer.Tick+=(async (sender,args)=>{
    var manager=app.Windows.OfType<EmulationWiiManagerWindow>().FirstOrDefault();if(manager==null)return;
    closeTimer.Stop();
    try{
     managerOpened=true;
     manager.UpdateLayout();Check(manager.ActualHeight<=640+1,"Emulation Wii initial height fits");
     var scan=typeof(EmulationWiiManagerWindow).GetMethod("Scan",flags);
     await (Task)scan.Invoke(manager,new object[]{U_Wii_X_Fusion.Core.EmulationWii.Library.Open(sd)});
     await Task.Delay(200);
     var dg=(DataGrid)manager.FindName("dgRoms");Check(dg.Items.Count==1,"Emulation Wii scans physical synthetic ROM");
     Check(((U_Wii_X_Fusion.Core.EmulationWii.Library.Rom)dg.Items[0]).Title=="Fixture Title","Emulation Wii shows catalog title");
     Check(((Image)manager.FindName("imgCurrent")).Source!=null,"Emulation Wii previews native GX");
     Capture(manager,"EmulationWii-default");
     App.FitWindowToArea(manager,new Rect(0,0,1092,570)); manager.UpdateLayout();
     Bounds(manager,dg,"Emulation Wii compact ROM table");
     Bounds(manager,(FrameworkElement)manager.FindName("txtStatus"),"Emulation Wii compact footer");
     Capture(manager,"EmulationWii-compact");
    }catch(Exception ex){managerError=ex;}finally{manager.Close();}
  });
  closeTimer.Start();entry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));closeTimer.Stop();
  if(managerError!=null)throw managerError;
  Check(managerOpened,"Independent Emulation Wii window opens through main button");
  w.Close();app.Shutdown();Console.WriteLine("ALL TESTS PASSED");return 0;
 } catch(Exception e){Console.WriteLine(e);return 1;} }
}







