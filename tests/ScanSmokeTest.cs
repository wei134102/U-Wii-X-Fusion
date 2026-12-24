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
using U_Wii_X_Fusion;
using U_Wii_X_Fusion.Core.Models;
class SmokeTest {
 static BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
 static void Check(bool ok,string label) { if(!ok) throw new Exception("FAIL: "+label); Console.WriteLine("PASS: "+label); }
 static object Get(MainWindow w,string n) { return typeof(MainWindow).GetField(n,flags).GetValue(w); }
 static object Call(MainWindow w,string n,params object[] a) { return typeof(MainWindow).GetMethod(n,flags).Invoke(w,a); }
 static void Pump(Task task) { var end=DateTime.UtcNow.AddSeconds(25); while(!task.IsCompleted && DateTime.UtcNow<end) {var fr=new DispatcherFrame(); var t=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(10)}; t.Tick+=(s,e)=>{t.Stop();fr.Continue=false;};t.Start();Dispatcher.PushFrame(fr);} if(!task.IsCompleted) throw new Exception("Timeout"); task.GetAwaiter().GetResult(); }
 [STAThread] static int Main() { try {
  SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
  var app=new App();app.InitializeComponent();app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
  var w=new MainWindow(); w.ShowActivated=false; w.ShowInTaskbar=false; w.WindowStartupLocation=WindowStartupLocation.Manual; w.Left=-10000; w.Top=-10000; w.Show();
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
  w.Close();app.Shutdown();Console.WriteLine("ALL TESTS PASSED");return 0;
 } catch(Exception e){Console.WriteLine(e);return 1;} }
}



