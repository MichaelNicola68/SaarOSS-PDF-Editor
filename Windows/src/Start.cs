using System.Windows;
namespace Saar;
class Start {
 [STAThread] public static void Main(string[] args){
  var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
  app.Startup+=async (_,_)=>{
    if(args.Length==2&&args[0]=="--test"){
     if(System.IO.Directory.Exists(args[1])&&System.IO.Directory.EnumerateFileSystemEntries(args[1]).Any()){app.Shutdown(2);return;} Checks.WindowCheck=Editor.CheckUI;try{await Checks.Run(args[1]);app.Shutdown(0);}catch{app.Shutdown(1);}return;
    }
    app.ShutdownMode=ShutdownMode.OnMainWindowClose;
    var editor=new Editor();app.MainWindow=editor;editor.Show();
    if(args.Length==1)editor.LoadPath(args[0],false);
  };app.Run();
 }
}


