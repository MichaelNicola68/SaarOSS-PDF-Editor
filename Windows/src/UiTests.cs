using System.Windows;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static Saar.Lang;
namespace Saar;
public partial class Editor {
 internal static async Task CheckUI(string path,Engine engine,State state){
   var w=new Editor{Width=1320,Height=820,ShowInTaskbar=false,ShowActivated=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-16000,Top=-16000};
   void Snap(string file){
    w.UpdateLayout();var root=(FrameworkElement)w.Content;
    var bmp=new RenderTargetBitmap((int)root.ActualWidth,(int)root.ActualHeight,96,96,PixelFormats.Pbgra32);
    bmp.Render(root);File.WriteAllBytes(Path.Combine(path,file+".png"),Engine.Png(bmp));
   }
   try{
    EN=false;w.Build();w.Show();await Task.Delay(350);Snap("Home");
    w.Reset(engine,state,"Beispiel.pdf");w.SelectTool(Tool.Ink);w.SelectTool(Tool.Select);w.Insert(Page.Blank());w.History(false);
    if(w.state.Pages.Length!=2)throw new Exception("Undo");
    w.History(true);if(w.state.Pages.Length!=3)throw new Exception("Redo");
    w.History(false);w.Go(1);w.slider.Value=.27;await Task.Delay(700);Snap("DE");
    EN=true;w.Width=1024;w.Height=680;w.Build();w.slider.Value=0;await Task.Delay(600);Snap("EN");
    if(w.Current.Items.Length!=1||w.state.At!=1||w.tools[Tool.Mask].ToolTip.ToString()!=Tip(Tool.Mask))throw new Exception("UI");
   }finally{w.dirty=false;w.Close();}
 }
}

