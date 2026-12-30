using Avalonia.Controls.Shapes;
using static Saar.Drawing;
namespace Saar;
partial class Editor {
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
 void Change(State next,int pick=-1){
  if(engine.ReadOnly||busy)return;
  past.Add(state);if(past.Count>80)past.RemoveAt(0);future.Clear();dirty=true;Set(next,pick);
 }
 void Set(State next,int pick=-1){
  if(!LoadedDoc||state.At!=next.At||Current.Source!=next.Current.Source||Current.Index!=next.Current.Index){
   viewer.Offset=default;
  }
  state=next;selected=pick;slider.Value=0;Refresh();Paint();
 }
 void History(bool forward){
  var src=forward?future:past;var dest=forward?past:future;
  if(!LoadedDoc||src.Count==0||engine.ReadOnly||busy)return;
  dest.Add(state);var target=src[^1];src.RemoveAt(src.Count-1);dirty=true;Set(target);
 }
 void Go(int i){if(!busy&&i>=0&&i<state.Pages.Length)Set(state with {At=i});}
 void Insert(Page[] pp){var a=state.Pages.ToList();a.InsertRange(state.At+1,pp);Change(new(a.ToArray(),state.At+1));}
 void Shift(int d){
  int i=state.At,j=i+d;if(j<0||j>=state.Pages.Length)return;
  var a=state.Pages.ToArray();(a[i],a[j])=(a[j],a[i]);Change(new(a,j));
 }
 async Task RemovePage(){
  if(state.Pages.Length==1){await Info(T("Die letzte Seite bleibt erhalten.","Keep at least one page."));return;}
  if(await Ask(T($"Seite {state.At+1} aus der Arbeitskopie entfernen?",$"Remove page {state.At+1} from your working copy?"))){
   var a=state.Pages.ToList();a.RemoveAt(state.At);Change(new(a.ToArray(),Math.Min(state.At,a.Count-1)));
  }
 }
 void RemoveMark(){
  if(selected<0||!LoadedDoc)return;
  var a=Current.Items.ToList();a.RemoveAt(selected);Change(state.With(Current with {Items=a.ToArray()}));
 }
 void Update(Mark mark){var a=Current.Items.ToArray();a[selected]=mark;Change(state.With(Current with {Items=a}),selected);}
 void Recolor(){
  if(!LoadedDoc||selected<0)return;var m=Current.Items[selected];
  if(m.Kind is Tool.Text or Tool.Replace or Tool.Ink or Tool.Box)Update(m with {Color=color,Size=m.Kind==Tool.Ink?size/6.0:size});
 }
 async Task EditText(){
  if(!LoadedDoc||selected<0||Current.Items[selected].Kind is not (Tool.Text or Tool.Replace)){await Info(T("Wähle zuerst ein eingefügtes Textfeld aus.","First select an added text box."));return;}
  var item=Current.Items[selected];var value=await Prompt(T("Text ändern","Edit text"),item.Text);if(value!=null)Update(item with {Text=value});
 }
 void Add(Mark m){mode=Tool.Select;Change(state.With(Current.Plus(m)),Current.Items.Length);}
 Pt start;List<Pt>? trace;bool resize;IPointer? pointer;
 Pt Pos(PointerEventArgs e){var p=e.GetPosition(glass);return new(Math.Clamp(p.X/zoom,0,Current.Width),Math.Clamp(p.Y/zoom,0,Current.Height));}
 async void Down(object? sender,PointerPressedEventArgs e){
  if(!LoadedDoc||busy||engine.ReadOnly||!e.GetCurrentPoint(glass).Properties.IsLeftButtonPressed)return;
  if(slider.Value>0){slider.Value=0;return;}
  glass.Focus();start=Pos(e);resize=false;
  if(mode==Tool.Select){
   if(selected>=0){var a=Current.Items[selected].Box;resize=Math.Abs(a.Right-start.X)*zoom<=10&&Math.Abs(a.Bottom-start.Y)*zoom<=10;}
   if(!resize)selected=Array.FindLastIndex(Current.Items,m=>m.Kind==Tool.Mask&&m.Box.Has(start));
   if(selected<0)selected=Array.FindLastIndex(Current.Items,m=>m.Box.Has(start));
   Refresh();Selection();
   if(selected<0)return;
   if(e.ClickCount==2&&Current.Items[selected].Kind is Tool.Text or Tool.Replace){await Safe(EditText);return;}
  }
  trace=[start];pointer=e.Pointer;pointer.Capture(glass);e.Handled=true;
 }
 Area Moved(Pt end){
  Area a=Current.Items[selected].Box;
  if(resize)return new(a.X,a.Y,Math.Max(2,end.X-a.X),Math.Max(2,end.Y-a.Y));
  return new(Math.Clamp(a.X+end.X-start.X,0,Math.Max(0,Current.Width-a.W)),Math.Clamp(a.Y+end.Y-start.Y,0,Math.Max(0,Current.Height-a.H)),a.W,a.H);
 }
 void MovePointer(object? sender,PointerEventArgs e){
  if(e.Pointer.Captured!=glass||trace==null)return;
  var end=Pos(e);glass.Children.Clear();
  if(mode==Tool.Ink){
   trace.Add(end);var path=new Polyline{Stroke=Hex(color),StrokeThickness=zoom*size/6.0,Points=trace.Select(x=>new Point(x.X*zoom,x.Y*zoom)).ToList()};
   glass.Children.Add(path);
  }else Outline(mode==Tool.Select?Moved(end):Area.From(start,end));
 }
 async void Up(object? sender,PointerReleasedEventArgs e){
  if(e.Pointer.Captured!=glass||trace==null)return;
  var points=trace;trace=null;e.Pointer.Capture(null);Selection();
  await Safe(async()=>{
   var end=Pos(e);var a=Area.From(start,end);
   if(mode==Tool.Select){
    if(a.W+a.H<1||selected<0)return;
    var m=Current.Items[selected];var b=Moved(end);var old=m.Box;
    Update(m with {Box=b,Line=m.Line?.Select(p=>new Pt(b.X+(p.X-old.X)*b.W/old.W,b.Y+(p.Y-old.Y)*b.H/old.H)).ToArray()});
   }else if(mode==Tool.Ink){
    points.Add(end);double l=points.Min(p=>p.X),t=points.Min(p=>p.Y);
    a=new(l,t,Math.Max(1,points.Max(p=>p.X)-l),Math.Max(1,points.Max(p=>p.Y)-t));
    Change(state.With(Current.Plus(new(mode,a,"",size/6.0,color,points.ToArray()))));
   }else if(mode==Tool.Picture){
    var file=(await Images(false)).FirstOrDefault();if(file==null)return;
    using var bmp=Decode(file);
    var w=a.W<6?Math.Min(210,Current.Width-start.X):a.W;
    w=Math.Min(w,(Current.Height-a.Y)*bmp.Width/bmp.Height);
    if(w>1)Add(new(mode,new(a.X,a.Y,w,w*bmp.Height/bmp.Width),Image:Png(bmp)));
   }else if(mode is Tool.Text or Tool.Replace){
    if(mode==Tool.Replace&&(a.W<5||a.H<5)){await Info(T("Ziehe mit der Maus einen Rahmen um den alten Text.","Drag a rectangle around the original text."));return;}
    string? t=await Prompt(NameOf(mode),"");if(t==null)return;
    var m=new Mark(mode,a,t,size,color);
    if(a.W<5||a.H<5){
     var ft=Drawing.Measure(m);double w=Math.Min(Current.Width,ft.w+4),h=Math.Min(Current.Height,ft.h+3);
     m=m with {Box=new Area(Math.Min(start.X,Current.Width-w),Math.Min(start.Y,Current.Height-h),w,h)};
    }
    Add(m);
   }else if(a.W>=3&&a.H>=3)Add(new(mode,a,Color:color));
  });
 }
 async void Keys(object? sender,KeyEventArgs e){
  if(busy){if(e.Key==Key.Escape)cancel?.Cancel();e.Handled=true;return;}
  if(pointer?.Captured==glass){
   if(e.Key==Key.Escape){pointer.Capture(null);trace=null;Selection();}e.Handled=true;return;
  }
  if(number.IsKeyboardFocusWithin&&e.Key!=Key.Escape)return;
  await Safe(async()=>{
   if(e.KeyModifiers.HasFlag(KeyModifiers.Control)){
    switch(e.Key){
     case Key.O:await Pick(false);break;
     case Key.N:await New();break;
     case Key.Z:History(false);break;
     case Key.Y:History(true);break;
     case Key.S:if(LoadedDoc&&!engine.ReadOnly){if(e.KeyModifiers.HasFlag(KeyModifiers.Shift))await Backup();else await Export();}break;
     case Key.F:if(LoadedDoc&&!engine.ReadOnly)await Search();break;
     case Key.P:if(LoadedDoc&&!engine.ReadOnly)await Print();break;
     default:return;
    }
   }else switch(e.Key){
     case Key.F11:if(LoadedDoc)Reading();break;
     case Key.F1:await Help();break;
     case Key.PageDown:Go(state.At+1);break;
     case Key.PageUp:Go(state.At-1);break;
     case Key.Delete:RemoveMark();break;
     case Key.Escape:Select(Tool.Select);break;
     default:return;
   }
   e.Handled=true;
  });
 }
}
