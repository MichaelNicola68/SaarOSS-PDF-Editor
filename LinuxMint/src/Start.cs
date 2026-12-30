using PdfSharp.Fonts;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Headless;
using Avalonia.Styling;
namespace Saar;
class MintApp:Application {
 public override void Initialize(){Styles.Add(new FluentTheme());RequestedThemeVariant=ThemeVariant.Light;}
 public override void OnFrameworkInitializationCompleted(){
  if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop){
    var editor=new Editor();desktop.MainWindow=editor;
    if(desktop.Args?.Length==1&&Path.IsPathFullyQualified(desktop.Args[0])){
      string path=desktop.Args[0];
      editor.Opened+=async(_,_)=>await editor.LoadSafe(path);
    }
  }
  base.OnFrameworkInitializationCompleted();
 }
}
class Start{
 [STAThread] public static int Main(string[] args){
  try{
   GlobalFontSettings.FontResolver=new Fonts();
   if(args.Length>0&&args[0]=="--test"){
    Checks.Run().GetAwaiter().GetResult();
    Editor.TestFeeder().GetAwaiter().GetResult();
    Editor.DeviceChecks().GetAwaiter().GetResult();
    var pdf=Checks.Sample().GetAwaiter().GetResult();
    AppBuilder.Configure<MintApp>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=false}).SetupWithoutStarting();
    Editor.Review(pdf,args.Length==2?args[1]:null);
    Console.WriteLine("BESTANDEN / PASSED");return 0;
   }
   return AppBuilder.Configure<MintApp>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
  }catch(Exception e){Console.Error.WriteLine(e);return 1;}
 }
}
partial class Editor{
 internal Task LoadSafe(string f)=>Safe(()=>LoadPath(f,false));
 internal static async Task DeviceChecks(){
  var img=File.ReadAllBytes(Logo);var test=await Devices.FromImages([img,img]);using var e=new Engine();var pp=e.Add(test);
  if(pp.Length!=2)throw new Exception("Scan");Console.WriteLine("OK  Zwei simulierte Scanbilder als A4-PDF");
  var state=new State([pp[0],pp[1],Page.Blank()],1);
  if(Devices.Range(state,1,1,1).Single()!=pp[1]||Devices.Range(state,2,2,3).Length!=2||Devices.Range(state,0,1,1).Length!=3)throw new Exception("Print");
  Console.WriteLine("OK  Druckauswahl aktuell, Bereich und alle");
  var hits=Devices.Parse("5\t1\t1\t1\t1\t1\t60\t80\t100\t40\t93\tMichael\n5\t1\t1\t1\t1\t2\t172\t80\t100\t40\t94\tNicola",.5,.5);
  if(hits.Length!=1||hits[0].Text!="Michael Nicola"||hits[0].Bounds?.X!=28)throw new Exception("OCR");
  Console.WriteLine("OK  OCR-Zeilen und Koordinaten mit Testdaten");
 }
 internal static void Review(byte[] pdf,string? path){
   if(path!=null){
    if(Directory.Exists(path)&&Directory.EnumerateFileSystemEntries(path).Any())throw new IOException("Bitte leeres Ziel wählen.");
    Directory.CreateDirectory(path);
   }
   EN=false;var w=new Editor(true){Width=1280,Height=820};
   void Snap(string file){
    Dispatcher.UIThread.RunJobs();w.UpdateLayout();AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
    using var bmp=w.CaptureRenderedFrame()??throw new InvalidOperationException("Avalonia Headless");
    if(path!=null){using var stream=new FileStream(Path.Combine(path,file+".png"),FileMode.CreateNew);bmp.Save(stream,PngBitmapEncoderOptions.Default);}
   }
   w.Show();Snap("Start");
   var scan=w.ScannerDialog(ExampleSources);
   var pending=scan.ShowDialog<byte[]?>(w);
   Dispatcher.UIThread.RunJobs();scan.UpdateLayout();AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
   using(var shot=scan.CaptureRenderedFrame()??throw new InvalidOperationException("ADF")){
    if(path!=null){using var stream=new FileStream(Path.Combine(path,"Einzug.png"),FileMode.CreateNew);shot.Save(stream,PngBitmapEncoderOptions.Default);}
   }
   scan.Close();Dispatcher.UIThread.RunJobs();
   if(!pending.IsCompletedSuccessfully||pending.Result!=null)throw new Exception("ADF dialog");
   Console.WriteLine("OK  Einzugsdialog mit simuliertem Scanner geöffnet und geschlossen");
   var engine=new Engine();var pp=engine.Add(pdf);w.Reset(engine,new(pp,0),"Beispiel.pdf");
   w.Select(Tool.Ink);w.Add(new(Tool.Mask,new(50,267,330,46)));w.Select(Tool.Select);w.Insert([Page.Blank()]);w.History(false);
   if(w.state.Pages.Length!=2)throw new Exception("Undo");
   w.History(true);if(w.state.Pages.Length!=3)throw new Exception("Redo");
   w.History(false);w.Go(0);w.slider.Value=.29;Snap("Deutsch");
   EN=true;w.Width=1024;w.Height=680;w.Build();Snap("English");
   if(w.Current.Items.Length!=1||w.state.At!=0||NameOf(Tool.Mask)!="Redact")throw new Exception("UI");
   w.dirty=false;w.Close();Console.WriteLine("OK  Start, Sprachwechsel, Doppelblick, Rückgängig und Wiederholen");
 }
}

