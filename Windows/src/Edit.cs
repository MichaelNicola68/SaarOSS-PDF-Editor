using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;
using System.IO;
using static Saar.Lang;
using static Saar.Engine;
namespace Saar;
public partial class Editor {
 void Change(State next,int pick=-1){
  if(engine.ReadOnly||busy)return;
  past.Add(state);if(past.Count>80)past.RemoveAt(0);future.Clear();dirty=true;Set(next,pick);
 }
 void Set(State next,int pick=-1){
  if(!Opened||state.At!=next.At||Current.Source!=next.Current.Source||Current.Index!=next.Current.Index){
   Under.Source=Over.Source=null;Viewer.ScrollToHome();
  }
  state=next;selected=pick;slider.Value=0;Refresh();Paint();
 }
 void History(bool forward){
  var src=forward?future:past;var dest=forward?past:future;
  if(!Opened||src.Count==0||engine.ReadOnly||busy)return;
  dest.Add(state);var target=src[^1];src.RemoveAt(src.Count-1);dirty=true;Set(target);
 }
 void Go(int i){if(!busy&&i>=0&&i<state.Pages.Length)Set(state with {At=i});}
 void Insert(Page page){var a=state.Pages.ToList();a.Insert(state.At+1,page);Change(new(a.ToArray(),state.At+1));}
 void Shift(int d){
  int i=state.At,j=i+d;if(j<0||j>=state.Pages.Length)return;
  var a=state.Pages.ToArray();(a[i],a[j])=(a[j],a[i]);Change(new(a,j));
 }
 void RemovePage(){
  if(state.Pages.Length==1){Info(T("Die letzte Seite bleibt erhalten.","Keep at least one page."));return;}
  if(Ask(T($"Seite {state.At+1} aus der Arbeitskopie entfernen?",$"Remove page {state.At+1} from your working copy?"))){
   var a=state.Pages.ToList();a.RemoveAt(state.At);Change(new(a.ToArray(),Math.Min(state.At,a.Count-1)));
  }
 }
 void RemoveMark(){
  if(selected<0||!Opened)return;
  var a=Current.Items.ToList();a.RemoveAt(selected);Change(state.With(Current with {Items=a.ToArray()}));
 }
 void Update(Mark mark){var a=Current.Items.ToArray();a[selected]=mark;Change(state.With(Current with {Items=a}),selected);}
 void Recolor(){
  if(!Opened||selected<0)return;var m=Current.Items[selected];
  if(m.Kind is Tool.Text or Tool.Replace or Tool.Ink or Tool.Box)Update(m with {Color=color,Size=m.Kind==Tool.Ink?size/6.0:size});
 }
 void EditText(){
  if(!Opened||selected<0||Current.Items[selected].Kind is not (Tool.Text or Tool.Replace)){Info(T("Wähle zuerst ein eingefügtes Textfeld aus.","First select an added text box."));return;}
  var item=Current.Items[selected];var value=Prompt(T("Text ändern","Edit text"),item.Text);if(value!=null)Update(item with {Text=value});
 }
 void Add(Mark m){mode=Tool.Select;Change(state.With(Current.Plus(m)),Current.Items.Length);}
 Point start;List<Point>? trace;bool resize;
 Point Pos(MouseEventArgs e){var p=e.GetPosition(Glass);return new(Math.Clamp(p.X/zoom,0,Current.Width),Math.Clamp(p.Y/zoom,0,Current.Height));}
 void Down(object sender,MouseButtonEventArgs e){
  if(!Opened||busy||engine.ReadOnly)return;
  if(split>0){slider.Value=0;return;}
  Glass.Focus();start=Pos(e);resize=false;
  if(mode==Tool.Select){
   resize=selected>=0&&(Current.Items[selected].Area.BottomRight-start).Length*zoom<=12;
   if(!resize)selected=Array.FindLastIndex(Current.Items,m=>m.Kind==Tool.Mask&&m.Area.Contains(start));
   if(selected<0)selected=Array.FindLastIndex(Current.Items,m=>m.Area.Contains(start));
   Refresh();Selection();
   if(selected<0)return;
   if(e.ClickCount==2&&Current.Items[selected].Kind is Tool.Text or Tool.Replace){EditText();return;}
  }
  trace=[start];Glass.CaptureMouse();e.Handled=true;
 }
 Rect Moved(Point end){
  Rect a=Current.Items[selected].Area;
  if(resize)return new(a.X,a.Y,Math.Max(2,end.X-a.X),Math.Max(2,end.Y-a.Y));
  return new(Math.Clamp(a.X+end.X-start.X,0,Math.Max(0,Current.Width-a.Width)),Math.Clamp(a.Y+end.Y-start.Y,0,Math.Max(0,Current.Height-a.Height)),a.Width,a.Height);
 }
 void MovePointer(object sender,MouseEventArgs e){
  if(!Glass.IsMouseCaptured||trace==null)return;
  var end=Pos(e);Glass.Children.Clear();
  if(mode==Tool.Ink){
   trace.Add(end);var path=new Polyline{Stroke=Hex(color),StrokeThickness=zoom*size/6.0,Points=new PointCollection(trace.Select(x=>new Point(x.X*zoom,x.Y*zoom)))};
   Glass.Children.Add(path);
  }else Outline(mode==Tool.Select?Moved(end):new Rect(start,end));
 }
 void Up(object sender,MouseButtonEventArgs e){
  if(!Glass.IsMouseCaptured||trace==null)return;
  var points=trace;trace=null;Glass.ReleaseMouseCapture();Selection();
  try{
   var end=Pos(e);var a=new Rect(start,end);
   if(mode==Tool.Select){
    if((start-end).Length<1||selected<0)return;
    var m=Current.Items[selected];var b=Moved(end);var old=m.Area;
    Update(m with {Area=b,Line=m.Line?.Select(p=>new Point(b.X+(p.X-old.X)*b.Width/old.Width,b.Y+(p.Y-old.Y)*b.Height/old.Height)).ToArray()});
   }else if(mode==Tool.Ink){
    points.Add(end);foreach(var p in points)a.Union(p);a.Inflate(1,1);
    Change(state.With(Current.Plus(new(mode,a,"",size/6.0,color,points.ToArray()))));
   }else if(mode==Tool.Picture){
    var dlg=new OpenFileDialog{Filter="PNG, JPEG|*.png;*.jpg;*.jpeg"};
    if(dlg.ShowDialog(this)!=true)return;
    using var file=File.OpenRead(dlg.FileName);if(file.Length>30_000_000)throw new IOException();
    var bmp=Decode(file);if((long)bmp.PixelWidth*bmp.PixelHeight>32000000)throw new IOException();
    var w=a.Width<6?Math.Min(260,Current.Width-start.X):a.Width;
    w=Math.Min(w,(Current.Height-a.Y)*bmp.PixelWidth/bmp.PixelHeight);
    if(w>1)Add(new(mode,new(a.X,a.Y,w,w*bmp.PixelHeight/bmp.PixelWidth),Image:Png(bmp)));
   }else if(mode is Tool.Text or Tool.Replace){
    if(mode==Tool.Replace&&(a.Width<5||a.Height<5)){Info(T("Ziehe mit der Maus einen Rahmen um den alten Text.","Drag a rectangle around the original text."));return;}
    string? t=Prompt(NameOf(mode),"");if(t==null)return;
    var m=new Mark(mode,a,t,size,color);
    if(a.Width<5||a.Height<5){
     var ft=Words(m);double w=Math.Min(Current.Width,ft.WidthIncludingTrailingWhitespace+6),h=Math.Min(Current.Height,ft.Height+4);
     m=m with {Area=new Rect(Math.Min(start.X,Current.Width-w),Math.Min(start.Y,Current.Height-h),w,h)};
    }
    Add(m);
   }else if(a.Width>=2&&a.Height>=2)Add(new(mode,a,Color:color));
  }catch(Exception ex){Error(ex);}
 }
 void Keys(object sender,KeyEventArgs e){
  if(busy){if(e.Key==Key.Escape)cancel?.Cancel();e.Handled=true;return;}
  if(Glass.IsMouseCaptured){
   if(e.Key==Key.Escape){Glass.ReleaseMouseCapture();trace=null;Selection();}e.Handled=true;return;
  }
  if(number.IsKeyboardFocusWithin&&e.Key!=Key.Escape)return;
  if(Keyboard.Modifiers.HasFlag(ModifierKeys.Control)){
   switch(e.Key){
    case Key.O:Pick(false);break;
    case Key.N:New();break;
    case Key.Z:History(false);break;
    case Key.Y:History(true);break;
    case Key.S:if(Opened&&!engine.ReadOnly){if(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))Backup();else Export();}break;
    case Key.F:if(Opened&&!engine.ReadOnly)Ocr();break;
    case Key.P:if(Opened&&!engine.ReadOnly)Print();break;
    default:return;
   }
  }else switch(e.Key){
    case Key.F11:if(Opened)Reading();break;
    case Key.F1:Help();break;
    case Key.PageDown:Go(state.At+1);break;
    case Key.PageUp:Go(state.At-1);break;
    case Key.Delete:RemoveMark();break;
    case Key.Escape:SelectTool(Tool.Select);Refresh();break;
    default:return;
  }
  e.Handled=true;
 }
}
