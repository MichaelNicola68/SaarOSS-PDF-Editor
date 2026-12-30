using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Automation;
using System.Windows.Shapes;
using System.IO;
using Microsoft.Win32;
using static Saar.Lang;
using static Saar.Engine;
using Path=System.IO.Path;
namespace Saar;
public partial class Editor:Window {
 Engine engine=new();
 State state=new([],0);
 Page Current=>state.Current;
 bool Opened=>state.Pages.Length!=0;
 List<State> past=[],future=[];
 bool reading;bool dirty,busy,showPanel=true,fit=true;
 int selected=-1,revision;
 Tool mode;
 double zoom=1,split;
 string title="",color="#142943";
 int size=18;
 Slider slider=null!;
 TextBlock report=null!;
 TextBox number=null!;
 TextBlock count=null!,percent=null!;
 Button undo=null!,redo=null!,deleteButton=null!,editButton=null!;
 Dictionary<Tool,Button> tools=new();
 List<Button> need=[],write=[];
 CancellationTokenSource? cancel;
 static readonly string Settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SaarOSS","PDFEditor","language.txt");
 static readonly Brush Blue=Hex("#194CDA"),Dark=Hex("#152C4F"),Pale=Hex("#E8F0FF");
 static TextBlock Text(string t,int n=14,Brush? b=null,bool bold=false)=>new(){Text=t,FontSize=n,Foreground=b??Dark,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
 static StackPanel Row(Panel parent){var r=new StackPanel{Orientation=Orientation.Horizontal};parent.Children.Add(r);return r;}
 static void Label(Panel p,string t){var b=Text(t.ToUpperInvariant(),11,Hex("#566D8E"),true);b.Margin=new(9,14,0,6);p.Children.Add(b);}
 static string NameOf(Tool t)=>t switch {
   Tool.Select=>T("Auswählen","Select"),Tool.Text=>T("Text einfügen","Add text"),Tool.Replace=>T("Ersetzen","Replace"),Tool.Marker=>T("Markieren","Highlight"),Tool.Ink=>T("Stift","Pen"),Tool.Picture=>T("Bild","Image"),Tool.Mask=>T("Schwärzen","Redact"),_=>T("Rahmen","Box")};
 static string Tip(Tool t)=>t switch {
   Tool.Select=>T("Objekt anklicken, ziehen oder rechts unten skalieren. Doppelklick ändert Text.","Click an object, drag it or resize at bottom right. Double-click to edit text."),
   Tool.Text=>T("Zum Schreiben klicken oder einen Textrahmen ziehen.","Click to write or drag a text box."),
   Tool.Replace=>T("Bereich aufziehen und neuen Text auf Weiß setzen. Die Seite wird als Bild gespeichert.","Draw over existing text and replace it on white. Saves this page as an image."),
   Tool.Marker=>T("Gelbe Markierung aufziehen. Inhalte bleiben sichtbar.","Drag a yellow highlight. Content stays visible."),
   Tool.Ink=>T("Mit gedrückter Maustaste zeichnen oder handschriftlich unterschreiben.","Draw or sign freehand with the mouse."),
   Tool.Picture=>T("Klicken oder Rahmen ziehen und PNG oder JPEG einfügen.","Click or drag and insert a PNG or JPEG."),
   Tool.Mask=>T("Vertraulichen Bereich großzügig abdecken. Exportiert alle Seiten als Bilder.","Cover confidential content with a margin. Exports all pages as images."),
   _=>T("Rechteck in der gewählten Farbe zeichnen.","Draw a rectangle in the chosen color.")};
 Button Btn(Panel parent,string glyph,string label,string tip,Action action,int access=0,bool primary=false){
   var line=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
   var b=new Button{Content=line,ToolTip=tip,FontSize=13,MinHeight=34,Foreground=parent==Head&&primary?Dark:parent==Head||primary?Brushes.White:Dark,Background=primary?(parent==Head?Hex("#53E6D1"):Blue):Brushes.Transparent};
   if(parent==LeftBar||parent==Layers||parent==Review)b.HorizontalContentAlignment=HorizontalAlignment.Left;
   if(glyph!="")line.Children.Add(new TextBlock{Text=glyph,FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=16,VerticalAlignment=VerticalAlignment.Center,Margin=new(0,0,label.Length>0?9:0,0)});
   if(label.Length>0)line.Children.Add(new TextBlock{Text=label,VerticalAlignment=VerticalAlignment.Center});
   AutomationProperties.SetName(b,label.Length>0?label:tip);
   b.Click+=(_,_)=>{if(!busy)try{action();}catch(Exception e){Error(e);}};
   parent.Children.Add(b);if(access>0)need.Add(b);if(access==2)write.Add(b);
   return b;
 }
 public Editor(){
   InitializeComponent();
   try{EN=File.Exists(Settings)&&File.ReadAllText(Settings)=="en";}catch{}
   Width=Math.Min(Width,SystemParameters.WorkArea.Width);Height=Math.Min(Height,SystemParameters.WorkArea.Height);
   Build();
   Closing+=(_,e)=>{if(busy){cancel?.Cancel();e.Cancel=true;}else e.Cancel=!CanLeave();};
   Drop+=(_,e)=>{if(!busy&&e.Data.GetData(DataFormats.FileDrop) is string[] files&&files.Length==1)LoadPath(files[0],false);};
   PreviewKeyDown+=Keys;
   Glass.MouseLeftButtonDown+=Down;Glass.MouseMove+=MovePointer;Glass.MouseLeftButtonUp+=Up;
   Middle.SizeChanged+=(_,_)=>{if(Opened&&fit)LayoutPage();};
   Viewer.PreviewMouseWheel+=(_,e)=>{if(Opened&&Keyboard.Modifiers==ModifierKeys.Control){Zoom(e.Delta>0?1.15:1/1.15);e.Handled=true;}};
 }
 void Build(){
   foreach(var panel in new Panel[]{Head,LeftBar,Actions,Nav,StartPanel,Review,Layers})panel.Children.Clear();
   need.Clear();write.Clear();tools.Clear();
   Btn(Head,"\uE710",T("Neu","New"),T("Leeres A4-Dokument · Strg+N","Blank A4 document · Ctrl+N"),New);
   Btn(Head,"\uE8E5",T("Öffnen","Open"),T("PDF oder Sicherung öffnen · Strg+O","Open PDF or backup · Ctrl+O"),()=>Pick(false));
   Btn(Head,"\uE8B5",T("Anhängen","Append"),T("Alle Seiten einer weiteren PDF anhängen","Append another PDF"),()=>Pick(true),2);
   Btn(Head,"\uE74E",T("Projekt sichern","Save project"),T("Bearbeitbares Projekt für dieses Windows-Konto sichern · Strg+Umschalt+S","Save editable project for this Windows account · Ctrl+Shift+S"),Backup,2);
   Btn(Head,"\uE72E",T("PDF exportieren","Export PDF"),T("Als neue PDF speichern, optional mit Passwort · Strg+S","Save a new PDF, optionally protected · Ctrl+S"),()=>Export(),2,true);
   Btn(Head,"\uE774",EN?"DE":"EN",EN?"Auf Deutsch umschalten":"Switch to English",Switch);
   Btn(Head,"\uE897","",T("Hilfe und Informationen · F1","Help and about · F1"),Help);
   Label(LeftBar,T("Werkzeuge","Tools"));
   foreach(var t in Enum.GetValues<Tool>()){
    var icon=new[]{"\uE8B0","\uE8D2","\uE8AB","\uE7E6","\uEDC6","\uEB9F","\uE72E","\uE739"}[(int)t];
    tools[t]=Btn(LeftBar,icon,NameOf(t),Tip(t),()=>SelectTool(t),t==Tool.Select?1:2);
   }
   Label(LeftBar,T("Farbe & Größe","Color & size"));
   var palette=Row(LeftBar);palette.Margin=new(6,0,0,0);
   string[] colors=["#142943","#2152DD","#008273","#C42A49","#8146CC"];
   string[] names=EN?["Ink","Blue","Teal","Red","Purple"]:["Tinte","Blau","Petrol","Rot","Violett"];
   for(int i=0;i<5;i++){
    var c=colors[i];var sw=new Ellipse{Width=20,Height=20,Fill=Hex(c),Stroke=Brushes.White,StrokeThickness=c==color?3:0};
    var k=Btn(palette,"","",names[i],()=>{color=c;foreach(Button x in palette.Children){x.Background=Brushes.Transparent;((Ellipse)x.Content).StrokeThickness=0;}sw.StrokeThickness=3;((Button)palette.Children.Cast<Button>().First(v=>v.Content==sw)).Background=Pale;Recolor();},2);
    k.Content=sw;k.Padding=new(1);k.Margin=new(2,0,2,0);k.MinHeight=26;if(c==color)k.Background=Pale;
   }
   var sz=new ComboBox{Margin=new(8,7,8,2),Padding=new(6),ToolTip=T("Textgröße bzw. Stiftdicke","Text size or pen width"),ItemsSource=new[]{10,12,14,16,18,20,24,28,32,40,48,64,80},SelectedItem=size};
   sz.SelectionChanged+=(_,_)=>{size=(int)sz.SelectedItem;Recolor();};LeftBar.Children.Add(sz);
   Label(LeftBar,T("Seiten","Pages"));
   Btn(LeftBar,"\uE7AD",T("Drehen","Rotate"),T("90° nach rechts drehen","Rotate 90° clockwise"),()=>Change(state.With(Current.Rotate())),2);
   Btn(LeftBar,"\uE8A5",T("Duplizieren","Duplicate"),T("Seite mit Änderungen kopieren","Duplicate page with edits"),()=>Insert(Current),2);
   Btn(LeftBar,"\uE710",T("Leere Seite","Blank page"),T("A4-Seite danach einfügen","Insert A4 page after this one"),()=>Insert(Page.Blank()),2);
   var row=Row(LeftBar);
   Btn(row,"\uE74A","",T("Seite nach vorn","Move page earlier"),()=>Shift(-1),2);
   Btn(row,"\uE74B","",T("Seite nach hinten","Move page later"),()=>Shift(1),2);
   Btn(row,"\uE74D","",T("Seite entfernen","Remove page"),RemovePage,2);
   undo=Btn(Actions,"\uE7A7","",T("Rückgängig · Strg+Z","Undo · Ctrl+Z"),()=>History(false),2);
   redo=Btn(Actions,"\uE7A6","",T("Wiederholen · Strg+Y","Redo · Ctrl+Y"),()=>History(true),2);
   Btn(Actions,"\uE721","OCR",T("Text auf dieser Seite erkennen und suchen · Strg+F","Recognize and search text on this page · Ctrl+F"),Ocr,2);
   Btn(Actions,"\uE8FE",T("Scannen","Scan"),T("Scan nach dieser Seite einfügen","Insert scan after current page"),Acquire,2);
   Btn(Actions,"\uE749",T("Drucken","Print"),T("Alle Seiten, Bereich oder aktuelle Seite drucken · Strg+P","Print all pages, range or current page · Ctrl+P"),Print,2);
   Btn(Actions,"\uE740","",T("Leseansicht umschalten · F11","Toggle reading view · F11"),Reading,1);
   Btn(Actions,"\uE8A1","",T("Vergleich ein- oder ausblenden","Toggle review panel"),()=>{showPanel=!showPanel;Refresh();});
   Btn(Nav,"\uE76B","",T("Vorherige Seite · Bild auf","Previous page · Page Up"),()=>Go(state.At-1),1);
   number=new(){Width=50,Padding=new(4),TextAlignment=TextAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,ToolTip=T("Seitenzahl eingeben und Eingabe drücken","Enter a page number and press Enter")};
   number.KeyDown+=(_,e)=>{if(e.Key==Key.Enter&&int.TryParse(number.Text,out var n)){Go(n-1);Glass.Focus();}};
   Nav.Children.Add(number);Nav.Children.Add(count=Text(""));
   Btn(Nav,"\uE76C","",T("Nächste Seite · Bild ab","Next page · Page Down"),()=>Go(state.At+1),1);
   Btn(Nav,"\uE738","",T("Verkleinern","Zoom out"),()=>Zoom(.8),1);
   Nav.Children.Add(percent=Text(""));Btn(Nav,"\uE710","",T("Vergrößern","Zoom in"),()=>Zoom(1.25),1);
   Btn(Nav,"\uE9A6","",T("An Breite anpassen","Fit to width"),()=>{fit=true;LayoutPage();Paint();},1);
   Review.Children.Add(Text(T("Doppelblick","Compare"),19,Dark,true));
   var r=Text(T("Ziehe den Regler zum Original.","Drag to reveal the original."),13);r.Margin=new(0,6,0,10);Review.Children.Add(r);
   slider=new(){Minimum=0,Maximum=1,Value=split,ToolTip=T("Links Original, rechts Bearbeitung. Exportiert wird die Bearbeitung.","Original on left, edits on right. Only edits are exported.")};
   slider.ValueChanged+=(_,_)=>{split=slider.Value;Selection();};Review.Children.Add(slider);
   Btn(Review,"\uE890",T("Bearbeitung zeigen","Show edits"),T("Vergleich zurücksetzen","Reset comparison"),()=>slider.Value=0);
   report=Text("",13,Hex("#095855"),true); Review.Children.Add(new Border{Child=report,Background=Hex("#E1F7F1"),Padding=new(10),Margin=new(2,10,2,9),CornerRadius=new(8)});
   Btn(Review,"\uE72E",T("PDF verschlüsseln","Encrypt PDF"),T("Kopie mit Öffnungspasswort erstellen","Create a password-protected copy"),()=>Export(true),2).Background=Pale;
   editButton=Btn(Review,"\uE70F",T("Text ändern","Edit text"),T("Ausgewählten Text bearbeiten","Edit selected text"),EditText,2);
   deleteButton=Btn(Review,"\uE74D",T("Objekt entfernen","Remove object"),T("Ausgewähltes Objekt entfernen · Entf","Remove selected object · Del"),RemoveMark,2);
   Label(Review,T("Auf dieser Seite","On this page"));
   var badge=Text(T("●   LOKAL AUF DEINEM PC","●   LOCAL ON YOUR PC"),11,Hex("#007A72"),true);badge.Margin=new(0,0,0,9);StartPanel.Children.Add(badge);
   var heading=Text(T("Dein PDF-Arbeitsplatz","Your PDF workspace"),25,Dark,true);StartPanel.Children.Add(heading);
   var lead=Text(T("Ziehe eine PDF hierher oder öffne eine Datei.","Drop a PDF here or open a file."),15);lead.Margin=new(0,10,0,18);StartPanel.Children.Add(lead);
   Btn(StartPanel,"\uE8E5",T("PDF öffnen","Open PDF"),T("Datei auswählen","Choose a file"),()=>Pick(false),0,true).MinHeight=46;
   Btn(StartPanel,"\uE8FE",T("Scannen oder Bilder laden","Scan or load images"),T("Vom Scanner oder aus Bildern eine PDF erstellen","Create PDF from scanner or images"),Acquire).Background=Hex("#E1F7F1");
   Btn(StartPanel,"\uE8A5",T("Beispiel ausprobieren","Try a sample"),T("Zwei Übungsseiten öffnen","Open two practice pages"),Sample).Background=Pale;
   Btn(StartPanel,"\uE710",T("Mit leerer Seite beginnen","Start with a blank page"),T("Neues A4-Dokument","Create A4 document"),New);
   Refresh();if(Opened)Paint();
 }
 void Switch(){
   EN=!EN;Build();
   try{Directory.CreateDirectory(Path.GetDirectoryName(Settings)!);File.WriteAllText(Settings,EN?"en":"de");}catch{Status.Text=T("Sprache nur für diese Sitzung geändert.","Language changed for this session only.");}
 }
 void Refresh(){
   bool on=Opened;
   Toolbar.Visibility=Nav.Visibility=on?Visibility.Visible:Visibility.Collapsed;
   ToolsPanel.Visibility=on&&!reading?Visibility.Visible:Visibility.Collapsed;
   foreach(Button btn in Head.Children)btn.Visibility=on||!need.Contains(btn)?Visibility.Visible:Visibility.Collapsed;
   foreach(var b in need)b.IsEnabled=on;
   foreach(var b in write)b.IsEnabled=on&&!engine.ReadOnly;
   undo.IsEnabled=past.Count>0&&!engine.ReadOnly;redo.IsEnabled=future.Count>0&&!engine.ReadOnly;
   Welcome.Visibility=on?Visibility.Collapsed:Visibility.Visible;Viewer.Visibility=on?Visibility.Visible:Visibility.Collapsed;
   RightBar.Visibility=on&&showPanel&&!reading?Visibility.Visible:Visibility.Collapsed;
   DocName.Text=on?(dirty?"●  ":"")+title+(engine.ReadOnly?T("   ·   Nur Lesen","   ·   Read only"):engine.Locked?T("   ·   Geschützt","   ·   Protected"):""):T("Start","Home");
   Title=DocName.Text+"   —   SaarOSS PDF Editor";number.Text=on?(state.At+1).ToString():"–";number.IsEnabled=on;
   count.Text="  /  "+state.Pages.Length;
   Layers.Children.Clear();SelectTool(mode,false);
   if(!on){Status.Text=T("Lokal auf deinem PC   ·   saaross.de","Local on your PC   ·   saaross.de");return;}
   bool markSelected=selected>=0&&selected<Current.Items.Length&&!engine.ReadOnly;
   deleteButton.IsEnabled=markSelected;
   editButton.IsEnabled=markSelected&&Current.Items[selected].Kind is Tool.Text or Tool.Replace;
   int masks=state.Pages.Sum(x=>x.Items.Count(y=>y.Kind==Tool.Mask));
   report.Text=(masks==1?T("1 Schwärzung im Dokument","1 redaction in document"):T($"{masks} Schwärzungen im Dokument",$"{masks} redactions in document"))+"\n"+(masks>0?T("Bildkopie für alle Seiten","Image copy for all pages"):T("Original bleibt erhalten","Original stays unchanged"));
   for(int i=Current.Items.Length-1;i>=0;i--){
    int j=i;var m=Current.Items[j];var b=Btn(Layers,"",(j+1)+"   "+NameOf(m.Kind),T("Objekt auswählen","Select object"),()=>{SelectTool(Tool.Select);selected=j;Refresh();Selection();});
    b.Background=j==selected?Pale:Brushes.Transparent;
   }
   Thumbnails();if(Current.Items.Length==0){var empty=Text(T("Noch keine Änderungen.","No edits yet."),13);empty.Margin=new(9);Layers.Children.Add(empty);}
 }
 void SelectTool(Tool t,bool clear=true){
   mode=t;
   foreach(var (tool,b) in tools){b.Background=t==tool?Pale:Brushes.Transparent;b.Foreground=t==tool?Blue:Dark;}
   if(clear){selected=-1;slider.Value=0;Selection();Refresh();}
   Glass.Cursor=t==Tool.Select?Cursors.Arrow:Cursors.Cross;
   Status.Text=Tip(t);Status.ToolTip=Status.Text;
 }
 void LayoutPage(){
   if(!Opened)return;
   if(fit)zoom=Math.Clamp((Middle.ActualWidth-65)/Current.Width,.04,3);
   Sheet.Width=Current.Width*zoom;Sheet.Height=Current.Height*zoom;percent.Text=zoom.ToString("P0");Selection();
 }
 void Reading(){
  reading=!reading;mode=Tool.Select;selected=-1;slider.Value=0;Refresh();fit=true;LayoutPage();Paint();
 }
 int thumbRev;
 async void Thumbnails(){
   int ticket=++thumbRev;
   Strip.Children.Clear();if(!showPanel||reading||ActualHeight<750)return;
   Label(Strip,T("Seitenübersicht","Page overview"));
   var row=Row(Strip);
   int begin=Math.Max(0,Math.Min(state.At-1,state.Pages.Length-3));
   for(int i=begin;i<Math.Min(state.Pages.Length,begin+3);i++){
     var p=state.Pages[i];int index=i;
     var b=Btn(row,"","",T("Seite ","Page ")+(i+1),()=>Go(index));b.Padding=new(4);b.Width=63;
     b.Background=i==state.At?Pale:Hex("#F4F7FC");
     var panel=new StackPanel();var pic=new Image{Width=49,Height=62,Stretch=Stretch.Uniform};
     panel.Children.Add(pic);var t=Text((i+1).ToString(),12,i==state.At?Blue:Dark,true);t.TextAlignment=TextAlignment.Center;panel.Children.Add(t);b.Content=panel;
     try{double z=132/Math.Max(p.Width,p.Height);var source=await engine.Base(p,z);if(ticket!=thumbRev)return;pic.Source=Compose(p,source,z);}catch{if(ticket!=thumbRev)return;}
   }
 }
 void Zoom(double mult){if(!Opened)return;fit=false;zoom=Math.Clamp(zoom*mult,.05,5);LayoutPage();Paint();}
 async void Paint(){
   if(!Opened)return;
   int id=++revision;var p=Current;var e=engine;
   try{
    LayoutPage();var z=Math.Clamp(zoom*1.6,1.35,3.8);
    var basis=await e.Base(p,z);if(id!=revision)return;
    Under.Source=Compose(p with{Items=[]},basis,z);
    Over.Source=p.Items.Length==0?Under.Source:Compose(p,basis,z);Selection();
   }catch(Exception ex){if(id==revision){Under.Source=Over.Source=null;Error(ex);}}
 }
 void Selection(){
   Glass.Children.Clear();if(!Opened||!double.IsFinite(Sheet.Width))return;
   double x=Sheet.Width*split;Over.Clip=new RectangleGeometry(new(x,0,Math.Max(0,Sheet.Width-x),Sheet.Height));
   if(split>0){
    var line=new Line{X1=x,X2=x,Y1=0,Y2=Sheet.Height,Stroke=Blue,StrokeThickness=3};Glass.Children.Add(line);
    var t=Text("  ORIGINAL  ",12,Brushes.White,true);t.Background=Blue;Glass.Children.Add(t);return;
   }
   if(selected>=0 && selected<Current.Items.Length)Outline(Current.Items[selected].Area,true);
 }
 void Outline(Rect a,bool handle=false){
   var r=new Rectangle{Width=a.Width*zoom,Height=a.Height*zoom,Stroke=Blue,StrokeThickness=1.5,StrokeDashArray=[4,2],Fill=Hex("#102853DB")};
   Canvas.SetLeft(r,a.X*zoom);Canvas.SetTop(r,a.Y*zoom);Glass.Children.Add(r);
   if(handle){var s=new Rectangle{Width=10,Height=10,Fill=Blue,Stroke=Brushes.White};Canvas.SetLeft(s,a.Right*zoom-5);Canvas.SetTop(s,a.Bottom*zoom-5);Glass.Children.Add(s);}
 }
}

