global using Avalonia;
global using Avalonia.Controls;
global using Avalonia.Layout;
global using Avalonia.Media;
global using Avalonia.Input;
global using Avalonia.Media.Imaging;
global using Avalonia.Platform.Storage;
global using Avalonia.Threading;
global using Avalonia.Controls.Primitives;
global using static Saar.Lang;
global using System.Text;
using Avalonia.Controls.Shapes;
using Avalonia.Automation;
using SkiaSharp;
using Path=System.IO.Path;
namespace Saar;
partial class Editor:Window {
 Engine engine=new();
 State state=new([],0);
 Page Current=>state.Current;
 bool LoadedDoc=>state.Pages.Length!=0;
 List<State> past=[],future=[];
 bool dirty,busy,showPanel=true,reading,fit=true,exiting,closing;
 int selected=-1;
 Tool mode;
 double zoom=1;
 string name="",color="#142943";
 int size=14;
 Slider slider=null!;
 TextBlock report=null!,status=null!,docName=null!,percent=null!,count=null!;
 TextBox number=null!;
 Button undo=null!,redo=null!,deleteButton=null!,editButton=null!;
 Dictionary<Tool,Button> tools=new();
 List<Button> need=[],write=[];
 CancellationTokenSource? cancel;
 static readonly string Settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"saaross-pdf","language");
 static readonly string Logo=Path.Combine(AppContext.BaseDirectory,"Logo.png");
 readonly Bitmap logo=new(Logo);
 readonly Grid desk=new(),sheet=new(){ClipToBounds=true,Background=Brushes.White};
 readonly Image under=new(){Stretch=Stretch.Fill},over=new(){Stretch=Stretch.Fill};
 readonly Canvas glass=new(){Background=Brushes.Transparent,Focusable=true};
 readonly ScrollViewer viewer=new(){HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
 readonly StackPanel head=Row(),actions=Row(),nav=Row(),left=new(),review=new(),layers=new(),strip=new();
 readonly Border leftFrame=new(),rightFrame=new(),toolbar=new(),welcome=new();
 static IBrush Hex(string s)=>Brush.Parse(s);
 static readonly IBrush Blue=Hex("#1855CD"),Dark=Hex("#172F50"),Pale=Hex("#E4EEFF"),Mint=Hex("#64E5CB"),Green=Hex("#006E69");
 static StackPanel Row()=>new(){Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Spacing=3};
 static TextBlock Text(string text,int n=14,IBrush? brush=null,bool bold=false)=>new(){Text=text,FontSize=n,Foreground=brush??Dark,FontWeight=bold?FontWeight.SemiBold:FontWeight.Normal,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
 static void Label(Panel p,string t){var b=Text(t.ToUpperInvariant(),11,Hex("#536D8A"),true);b.Margin=new(8,15,0,6);p.Children.Add(b);}
 static void Put(Grid g,Control c,int col=0,int row=0){Grid.SetColumn(c,col);Grid.SetRow(c,row);g.Children.Add(c);}
 static Grid Columns(string widths)=>new(){ColumnDefinitions=new ColumnDefinitions(widths)};
 static Border PanelBox(Control c,IBrush bg,Thickness pad,int radius=0)=>new(){Background=bg,Child=c,Padding=pad,CornerRadius=new(radius)};
 static readonly Dictionary<string,string> Paths=new(){
  ["open"]="M2,18 L2,5 9,5 11,8 20,8 20,11 M2,19 L6,11 23,11 19,19 Z",
  ["save"]="M3,3 H17 L21,7 V21 H3 Z M7,3 V10 H16 V3 M7,21 V14 H17 V21",
  ["scan"]="M3,15 H21 V20 H3 Z M4,12 L18,4 M16,17 H18",
  ["print"]="M6,9 V3 H18 V9 M5,17 H2 V9 H22 V17 H19 M6,13 H18 V21 H6 Z",
  ["lock"]="M5,10 H19 V21 H5 Z M8,10 V7 A4,4 0 0 1 16,7 V10 M12,14 V17",
  ["plus"]="M3,12 H21 M12,3 V21",["search"]="M18,10 A8,8 0 1 1 2,10 A8,8 0 1 1 18,10 M16,16 L22,22",
  ["Select"]="M4,2 L20,13 L13,14 L17,21 L13,23 L9,15 L4,20 Z",["Text"]="M3,7 V3 H21 V7 M12,3 V21 M8,21 H16",
  ["Replace"]="M3,7 H21 L16,2 M21,17 H3 L8,22",["Marker"]="M3,16 L15,3 21,9 9,21 3,16 M2,22 H21",
  ["Ink"]="M2,22 L4,15 17,2 22,7 9,20 Z M14,5 L19,10",["Picture"]="M2,4 H22 V20 H2 Z M3,18 L9,12 13,16 17,10 22,16 M7,8 H9",
  ["Mask"]="M2,4 H19 M2,10 H22 V15 H2 Z M2,21 H15",["Box"]="M2,3 H22 V21 H2 Z",
  ["rotate"]="M3,10 A9,9 0 1 1 7,20 M2,3 V11 H10",["copy"]="M8,8 H21 V21 H8 Z M3,17 V3 H17",
  ["delete"]="M2,6 H22 M9,6 V3 H15 V6 M5,6 L7,21 H17 L19,6 M10,10 V17 M14,10 V17",
  ["undo"]="M9,4 L2,11 9,18 M2,11 H14 Q22,11 22,21",["redo"]="M15,4 L22,11 15,18 M22,11 H10 Q2,11 2,21",
  ["wide"]="M2,8 V2 H8 M16,2 H22 V8 M22,16 V22 H16 M8,22 H2 V16",["panel"]="M2,3 H22 V21 H2 Z M15,3 V21",
  ["left"]="M16,4 L8,12 16,20",["right"]="M8,4 L16,12 8,20",["up"]="M12,22 V2 M4,10 L12,2 20,10",["down"]="M12,2 V22 M4,14 L12,22 20,14",
  ["fit"]="M2,3 V21 M22,3 V21 M5,12 H19 M10,7 L5,12 10,17 M14,7 L19,12 14,17"
 };
 Button Btn(Panel parent,string glyph,string label,string tip,Func<Task> run,int access=0,bool primary=false,bool modal=false){
   var line=Row();line.Spacing=8;
   var b=new Button{Content=line,FontSize=13,MinHeight=34,Foreground=parent==head&&!primary||primary&&parent!=head?Brushes.White:Dark,Background=primary?(parent==head?Mint:Blue):Brushes.Transparent,
     BorderThickness=new(0),CornerRadius=new(7),Margin=new(1),Padding=new(8,6),FontWeight=FontWeight.SemiBold,
     HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=parent==left||parent==layers||parent==review?HorizontalAlignment.Left:HorizontalAlignment.Center};
   if(glyph!=""){
     var icon=new Avalonia.Controls.Shapes.Path{Data=Geometry.Parse(Paths[glyph]),Stroke=b.Foreground,StrokeThickness=1.85,StrokeLineCap=PenLineCap.Round,Width=24,Height=24};
     line.Children.Add(new Viewbox{Child=icon,Width=17,Height=17});
   }
   if(label.Length>0)line.Children.Add(new TextBlock{Text=label,VerticalAlignment=VerticalAlignment.Center});
   AutomationProperties.SetName(b,label.Length>0?label:tip);ToolTip.SetTip(b,tip);
   b.Click+=async(_,_)=>{if(!busy||modal)await Safe(run);};
   parent.Children.Add(b);if(access>0)need.Add(b);if(access==2)write.Add(b);return b;
 }
 Button B(Panel p,string g,string label,string tip,Action a,int access=0,bool primary=false)=>Btn(p,g,label,tip,()=>{a();return Task.CompletedTask;},access,primary);
 public Editor(bool test=false){
   Width=1270;Height=830;MinWidth=940;MinHeight=570;WindowStartupLocation=WindowStartupLocation.CenterScreen;Icon=new WindowIcon(Logo);
   if(!test){var screen=Screens.Primary;if(screen!=null){Width=Math.Min(Width,screen.WorkingArea.Width/screen.Scaling-16);Height=Math.Min(Height,screen.WorkingArea.Height/screen.Scaling-55);}}
   if(!test)try{EN=File.Exists(Settings)&&File.ReadAllText(Settings).Trim()=="en";}catch{}
   var root=new Grid{RowDefinitions=new("Auto,*,Auto")};Content=root;
   var top=Columns("Auto,*,Auto");
   var brand=Row();brand.Spacing=11;brand.Children.Add(new Image{Source=logo,Width=48,Height=48});
   var labels=new StackPanel();labels.Children.Add(Text("SaarOSS",13,Mint,true));labels.Children.Add(Text("PDF Editor",18,Brushes.White,true));brand.Children.Add(labels);
   Put(top,brand);Put(top,head,2);head.HorizontalAlignment=HorizontalAlignment.Right;
   Put(root,PanelBox(top,Hex("#0D2848"),new(16,8)));
   var mid=Columns("Auto,*,Auto");Put(root,mid,0,1);
   leftFrame.Width=198;leftFrame.Background=Brushes.White;leftFrame.Child=new ScrollViewer{Content=left};left.Margin=new(10,4,8,12);Put(mid,leftFrame);
   rightFrame.Width=235;rightFrame.Background=Brushes.White;
   var content=new StackPanel{Margin=new(12,14)};content.Children.Add(review);content.Children.Add(layers);content.Children.Add(strip);
   rightFrame.Child=new ScrollViewer{Content=content};Put(mid,rightFrame,2);
   var center=new Grid{RowDefinitions=new("Auto,*")};Put(mid,center,1);
   var bar=Columns("*,Auto");docName=Text("",13,Dark,true);docName.TextWrapping=TextWrapping.NoWrap;docName.TextTrimming=TextTrimming.CharacterEllipsis;
   Put(bar,docName);Put(bar,actions,1);
   toolbar.Child=bar;toolbar.Background=Hex("#F7FAFF");toolbar.Padding=new(14,5,7,5);Put(center,toolbar);
   Put(center,desk,0,1);desk.Background=Hex("#DFE7F1");sheet.Children.Add(under);sheet.Children.Add(over);sheet.Children.Add(glass);
   viewer.Content=new Border{Child=sheet,Margin=new(20),BoxShadow=BoxShadows.Parse("0 3 14 0 #24142F45"),VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Center};
   desk.Children.Add(viewer);desk.Children.Add(welcome);
   var bottom=Columns("*,Auto");status=Text("",13);status.TextWrapping=TextWrapping.NoWrap;status.TextTrimming=TextTrimming.CharacterEllipsis;
   Put(bottom,status);Put(bottom,nav,1);Put(root,PanelBox(bottom,Hex("#F7FAFF"),new(14,5)),0,2);
   Build();
   desk.SizeChanged+=(_,_)=>{if(LoadedDoc&&fit)LayoutPage();};
   glass.PointerPressed+=Down;glass.PointerMoved+=MovePointer;glass.PointerReleased+=Up;
   viewer.AddHandler(InputElement.PointerWheelChangedEvent,(_,e)=>{if(LoadedDoc&&e.KeyModifiers.HasFlag(KeyModifiers.Control)&&!busy){Zoom(e.Delta.Y>0?1.15:1/1.15);e.Handled=true;}},Avalonia.Interactivity.RoutingStrategies.Tunnel);
   KeyDown+=Keys;
   DragDrop.SetAllowDrop(this,true);
   AddHandler(DragDrop.DragOverEvent,(_,e)=>{e.DragEffects=DragDropEffects.Copy;e.Handled=true;});
   AddHandler(DragDrop.DropEvent,async(_,e)=>{if(!busy&&e.DataTransfer.TryGetFiles()?.FirstOrDefault()?.TryGetLocalPath() is string f)await Safe(()=>LoadPath(f,false));});
   Closing+=async(_,e)=>{if(exiting)return;if(busy){cancel?.Cancel();e.Cancel=true;return;}if(!dirty)return;e.Cancel=true;if(closing)return;closing=true;try{if(await CanLeave()){exiting=true;Dispatcher.UIThread.Post(Close);}}finally{closing=false;}};
   Closed+=(_,_)=>{engine.Dispose();logo.Dispose();ClearImages();};
 }
 void Build(){
   foreach(var panel in new Panel[]{head,left,actions,nav,review,layers})panel.Children.Clear();
   need.Clear();write.Clear();tools.Clear();
   Btn(head,"plus",T("Neu","New"),T("Neues A4-Dokument · Strg+N","New A4 document · Ctrl+N"),New);
   Btn(head,"open",T("Öffnen","Open"),T("PDF oder Projekt öffnen · Strg+O","Open PDF or project · Ctrl+O"),()=>Pick(false));
   Btn(head,"copy",T("Anhängen","Append"),T("Weitere PDF am Ende einfügen","Append a PDF"),()=>Pick(true),2);
   Btn(head,"save",T("Projekt sichern","Save project"),T("Bearbeitung sichern · Strg+Umschalt+S","Save editable backup · Ctrl+Shift+S"),Backup,2);
   Btn(head,"lock",T("PDF exportieren","Export PDF"),T("Neue PDF speichern · Strg+S","Save a new PDF · Ctrl+S"),()=>Export(),2,true);
   B(head,"",EN?"DE":"EN",EN?"Auf Deutsch umschalten":"Switch to English",Switch);
   Btn(head,"","?",T("Kurzhilfe · F1","Help · F1"),Help);
   Label(left,T("Werkzeuge","Tools"));
   foreach(var t in Enum.GetValues<Tool>())tools[t]=B(left,t.ToString(),NameOf(t),Tip(t),()=>Select(t),t==Tool.Select?1:2);
   Label(left,T("Farbe und Größe","Color and size"));
   var palette=Row();palette.Spacing=1;left.Children.Add(palette);
   string[] colors=["#142943","#2152DD","#008273","#C42A49","#8146CC"];
   string[] names=EN?["Ink","Blue","Teal","Red","Purple"]:["Tinte","Blau","Petrol","Rot","Violett"];
   for(int i=0;i<5;i++){
    string c=colors[i];
    var k=B(palette,"","",names[i],()=>{color=c;foreach(Button x in palette.Children)x.Background=(string?)x.Tag==color?Pale:Brushes.Transparent;Recolor();},2);
    k.Tag=c;k.Content=new Ellipse{Width=19,Height=19,Fill=Hex(c)};k.Padding=new(5);k.MinWidth=25;k.MinHeight=28;k.Background=c==color?Pale:Brushes.Transparent;
   }
   var sz=new ComboBox{Margin=new(3,8,3,3),ItemsSource=new[]{8,10,12,14,16,18,20,24,28,32,40,48,64,80},SelectedItem=size,HorizontalAlignment=HorizontalAlignment.Stretch};
   ToolTip.SetTip(sz,T("Textgröße oder Stiftdicke","Text size or pen width"));
   sz.SelectionChanged+=(_,_)=>{if(sz.SelectedItem is int n&&!busy){size=n;Recolor();}};left.Children.Add(sz);
   Label(left,T("Seiten","Pages"));
   B(left,"rotate",T("Drehen","Rotate"),T("90° nach rechts drehen","Rotate 90° clockwise"),()=>Change(state.With(Current.Rotate())),2);
   B(left,"copy",T("Duplizieren","Duplicate"),T("Seite kopieren","Duplicate this page"),()=>Insert([Current]),2);
   B(left,"plus",T("Leere Seite","Blank page"),T("A4-Seite danach einfügen","Insert A4 page afterwards"),()=>Insert([Page.Blank()]),2);
   var row=Row();left.Children.Add(row);
   B(row,"up","",T("Seite nach vorn","Move page earlier"),()=>Shift(-1),2);
   B(row,"down","",T("Seite nach hinten","Move page later"),()=>Shift(1),2);
   Btn(row,"delete","",T("Seite entfernen","Remove page"),RemovePage,2);
   undo=B(actions,"undo","",T("Rückgängig · Strg+Z","Undo · Ctrl+Z"),()=>History(false),2);
   redo=B(actions,"redo","",T("Wiederholen · Strg+Y","Redo · Ctrl+Y"),()=>History(true),2);
   Btn(actions,"search","OCR",T("Text suchen und erkennen · Strg+F","Search and recognize text · Ctrl+F"),Search,2);
   Btn(actions,"scan",T("Scannen","Scan"),T("Scans oder Bilder einfügen","Insert scans or images"),Acquire,2);
   Btn(actions,"print",T("Drucken","Print"),T("Drucken mit CUPS · Strg+P","Print using CUPS · Ctrl+P"),Print,2);
   B(actions,"wide","",T("Leseansicht · F11","Reading view · F11"),Reading,1);
   B(actions,"panel","",T("Doppelblick ein- oder ausblenden","Toggle comparison panel"),()=>{showPanel=!showPanel;slider.Value=0;Refresh();},1);
   B(nav,"left","",T("Vorherige Seite · Bild auf","Previous page · Page Up"),()=>Go(state.At-1),1);
   number=new(){Width=56,MinHeight=31,Padding=new(3),TextAlignment=TextAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center};ToolTip.SetTip(number,T("Seite eingeben, dann Eingabe drücken","Type a page and press Enter"));
   number.KeyDown+=(_,e)=>{if(e.Key==Key.Enter&&int.TryParse(number.Text,out var n)){Go(n-1);glass.Focus();}};
   nav.Children.Add(number);nav.Children.Add(count=Text(""));
   B(nav,"right","",T("Nächste Seite · Bild ab","Next page · Page Down"),()=>Go(state.At+1),1);
   B(nav,"","−",T("Verkleinern","Zoom out"),()=>Zoom(.8),1);
   nav.Children.Add(percent=Text(""));B(nav,"plus","",T("Vergrößern","Zoom in"),()=>Zoom(1.25),1);
   B(nav,"fit","",T("An Breite anpassen","Fit to width"),()=>{fit=true;Paint();},1);
   review.Children.Add(Text(T("Doppelblick","Compare"),19,Dark,true));
   var r=Text(T("Zum Original ziehen","Drag to reveal the original"),13);r.Margin=new(0,5,0,0);review.Children.Add(r);
   slider=new(){Minimum=0,Maximum=1,Value=0,SmallChange=.05,LargeChange=.2};
   ToolTip.SetTip(slider,T("Links Original, rechts Bearbeitung. Exportiert wird die Bearbeitung.","Original on left, edits on right. Exports the edits."));
   slider.ValueChanged+=(_,_)=>Selection();review.Children.Add(slider);
   B(review,"panel",T("Bearbeitung zeigen","Show edits"),T("Vergleich zurücksetzen","Reset comparison"),()=>slider.Value=0);
   report=Text("",13,Green,true);var info=PanelBox(report,Hex("#E1F7F1"),new(10),8);info.Margin=new(1,10,1,9);review.Children.Add(info);
   Btn(review,"lock",T("PDF verschlüsseln","Encrypt PDF"),T("Neue PDF mit Passwort","Create password-protected copy"),()=>Export(true),2).Background=Pale;
   editButton=Btn(review,"Ink",T("Text ändern","Edit text"),T("Ausgewählten Text bearbeiten","Edit selected text"),EditText,2);
   deleteButton=B(review,"delete",T("Objekt entfernen","Remove object"),T("Auswahl entfernen · Entf","Remove selected item · Delete"),RemoveMark,2);
   Label(review,T("Auf dieser Seite","On this page"));
   Home();Refresh();if(LoadedDoc)Paint();
 }
 void Home(){
   welcome.Background=new LinearGradientBrush{StartPoint=new RelativePoint(0,0,RelativeUnit.Relative),EndPoint=new RelativePoint(1,1,RelativeUnit.Relative),GradientStops=[new(Color.Parse("#081932"),0),new(Color.Parse("#0D3656"),.52),new(Color.Parse("#076A6F"),1)]};
   var card=Columns("290,410");card.HorizontalAlignment=HorizontalAlignment.Center;card.VerticalAlignment=VerticalAlignment.Center;
   var l=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Spacing=9};
   l.Children.Add(new Image{Source=logo,Width=183,Height=183,Margin=new(0,0,0,10)});
   var brand=Text("SaarOSS",22,Brushes.White,true);brand.TextAlignment=TextAlignment.Center;l.Children.Add(brand);
   var sub=Text("PDF EDITOR    /    LINUX MINT",12,Mint,true);sub.TextAlignment=TextAlignment.Center;l.Children.Add(sub);
   var dark=PanelBox(l,Hex("#102D50"),new(20));dark.CornerRadius=new(20,0,0,20);Put(card,dark);
   var start=new StackPanel{Spacing=5};var bg=PanelBox(start,Brushes.White,new(32));bg.CornerRadius=new(0,20,20,0);Put(card,bg,1);welcome.Child=card;
   start.Children.Add(Text(T("●   LOKAL AUF DEINEM PC","●   LOCAL ON YOUR PC"),11,Green,true));
   start.Children.Add(Text(T("Dein PDF-Arbeitsplatz","Your PDF workspace"),24,Dark,true));
   var lead=Text(T("Ziehe eine PDF hierher oder öffne eine Datei.","Drop a PDF here or open a file."),14);lead.Margin=new(0,5,0,14);start.Children.Add(lead);
   Btn(start,"open",T("PDF öffnen","Open PDF"),T("Datei auswählen","Choose a file"),()=>Pick(false),0,true).MinHeight=44;
   Btn(start,"scan",T("Scannen oder Bilder laden","Scan or load images"),T("PDF aus Bildern erstellen","Create PDF from images"),Acquire).Background=Hex("#E1F7F1");
   Btn(start,"copy",T("Beispiel ausprobieren","Try a sample"),T("Zwei Übungsseiten öffnen","Open two practice pages"),Sample).Background=Pale;
   Btn(start,"plus",T("Mit leerer Seite beginnen","Start with a blank page"),T("Neues A4-Dokument","Create A4 document"),New);
 }
 void Switch(){
  EN=!EN;Build();
  try{Directory.CreateDirectory(Path.GetDirectoryName(Settings)!);File.WriteAllText(Settings,EN?"en":"de");}catch{Status(T("Sprache nur für diese Sitzung geändert.","Language changed for this session only."));}
 }
 void Status(string t){status.Text=t;ToolTip.SetTip(status,t);}
 void Refresh(){
   bool on=LoadedDoc;
   toolbar.IsVisible=nav.IsVisible=viewer.IsVisible=on;welcome.IsVisible=!on;
   leftFrame.IsVisible=on&&!reading;rightFrame.IsVisible=on&&showPanel&&!reading;
   foreach(var b in need)b.IsEnabled=on;
   foreach(var b in write)b.IsEnabled=on&&!engine.ReadOnly;
   foreach(Button btn in head.Children)btn.IsVisible=on||!need.Contains(btn);
   undo.IsEnabled=past.Count>0;redo.IsEnabled=future.Count>0;
   docName.Text=on?(dirty?"●  ":"")+name+(engine.ReadOnly?T(" · Nur Lesen"," · Read only"):engine.Locked?T(" · Geschützt"," · Protected"):""):T("Start","Home");
   Title=docName.Text+"   —   SaarOSS PDF Editor";number.Text=on?(state.At+1).ToString():"";count.Text=" / "+state.Pages.Length;
   layers.Children.Clear();strip.Children.Clear();
   if(!on){Status(T("Lokal auf deinem PC   ·   saaross.de","Local on your PC   ·   saaross.de"));return;}
   foreach(var (tool,b) in tools)b.Background=mode==tool?Pale:Brushes.Transparent;
   glass.Cursor=new Cursor(mode==Tool.Select?StandardCursorType.Arrow:StandardCursorType.Cross);
   Status(Tip(mode));bool chosen=selected>=0&&selected<Current.Items.Length&&!engine.ReadOnly;
   deleteButton.IsVisible=deleteButton.IsEnabled=chosen;editButton.IsVisible=editButton.IsEnabled=chosen&&Current.Items[selected].Kind is Tool.Text or Tool.Replace;
   int masks=state.Pages.Sum(x=>x.Items.Count(y=>y.Kind==Tool.Mask));
   report.Text=T($"Schwärzungen im Dokument   {masks}",$"Document redactions   {masks}")+"\n"+(masks>0?T("Bildkopie für alle Seiten","Image copy for all pages"):T("Original bleibt erhalten","Original stays unchanged"));
   for(int i=Current.Items.Length-1;i>=0;i--){
    int j=i;var m=Current.Items[j];var b=B(layers,"",(j+1)+"   "+NameOf(m.Kind),T("Objekt auswählen","Select object"),()=>Select(Tool.Select,j));
    b.Background=j==selected?Pale:Brushes.Transparent;
   }
   if(Current.Items.Length==0){var empty=Text(T("Noch keine Änderungen.","No edits yet."),13);empty.Margin=new(9);layers.Children.Add(empty);}
   Thumbnails();
 }
 readonly List<Bitmap> thumbs=[];
 void Thumbnails(){
   foreach(var img in thumbs)img.Dispose();thumbs.Clear();
   if(!rightFrame.IsVisible)return;
   Label(strip,T("Seitenübersicht","Page overview"));var row=Row();strip.Children.Add(row);
   int begin=Math.Max(0,Math.Min(state.At-1,state.Pages.Length-3));
   for(int i=begin;i<Math.Min(state.Pages.Length,begin+3);i++){
    int j=i;var p=state.Pages[i];
    var b=B(row,"","",T("Seite ","Page ")+(i+1),()=>Go(j));b.Padding=new(4);b.Width=58;b.Background=i==state.At?Pale:Hex("#F4F7FC");
    var panel=new StackPanel();b.Content=panel;
    try{using var bmp=engine.Render(p,116/Math.Max(p.Width,p.Height));var pic=View(bmp);thumbs.Add(pic);panel.Children.Add(new Image{Width=46,Height=60,Source=pic});}catch{}
    var t=Text((i+1).ToString(),12,i==state.At?Blue:Dark,true);t.TextAlignment=TextAlignment.Center;panel.Children.Add(t);
   }
 }
 static Bitmap View(SKBitmap image)=>new(new MemoryStream(Drawing.Png(image)));
 void Reading(){reading=!reading;fit=true;Select(Tool.Select);Paint();}
 void Select(Tool t,int pick=-1){mode=t;selected=pick;slider.Value=0;Refresh();Selection();}
 void LayoutPage(){
   if(!LoadedDoc)return;
   if(fit)zoom=Math.Clamp((desk.Bounds.Width-61)/Current.Width,.03,4);
   sheet.Width=Current.Width*zoom;sheet.Height=Current.Height*zoom;percent.Text=(zoom*.75).ToString("P0");Selection();
 }
 void Zoom(double mult){fit=false;zoom=Math.Clamp(zoom*mult,.04,6);Paint();}
 void ClearImages(){
   var a=under.Source as Bitmap;var b=over.Source as Bitmap;
   under.Source=over.Source=null;a?.Dispose();if(a!=b)b?.Dispose();
 }
 void Paint(){
   if(!LoadedDoc)return;
   ClearImages();LayoutPage();var p=Current;var z=Math.Clamp(zoom*1.35,1.7,4.2);
   using var basis=engine.Base(p,z);using var orig=Drawing.Compose(p with{Items=[]},basis,z);
   under.Source=View(orig);
   if(p.Items.Length==0)over.Source=under.Source;else{using var result=Drawing.Compose(p,basis,z);over.Source=View(result);}
   Selection();
 }
 void Selection(){
   glass.Children.Clear();if(!LoadedDoc||!double.IsFinite(sheet.Width))return;
   var split=slider.Value;double x=sheet.Width*split;over.Clip=new RectangleGeometry(new(x,0,Math.Max(0,sheet.Width-x),sheet.Height));
   if(split>0){
    var line=new Rectangle{Width=3,Height=sheet.Height,Fill=Blue};Canvas.SetLeft(line,x);glass.Children.Add(line);
    var t=Text("  ORIGINAL  ",12,Brushes.White,true);glass.Children.Add(PanelBox(t,Blue,new(2)));return;
   }
   if(selected>=0&&selected<Current.Items.Length)Outline(Current.Items[selected].Box,true);
 }
 void Outline(Area a,bool handle=false){
   var r=new Rectangle{Width=a.W*zoom,Height=a.H*zoom,Stroke=Blue,StrokeThickness=1.5,StrokeDashArray=[4,2],Fill=Hex("#102853DB")};
   Canvas.SetLeft(r,a.X*zoom);Canvas.SetTop(r,a.Y*zoom);glass.Children.Add(r);
   if(handle){var s=new Rectangle{Width=10,Height=10,Fill=Blue,Stroke=Brushes.White};Canvas.SetLeft(s,a.Right*zoom-5);Canvas.SetTop(s,a.Bottom*zoom-5);glass.Children.Add(s);}
 }
}


