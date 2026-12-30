using System.Text.Json.Serialization;
using SkiaSharp;
using PdfSharp.Fonts;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
namespace Saar;
static class Lang {
 public static bool EN;
 public static string T(string de,string en)=>EN?en:de;
}
enum Tool {Select, Text, Replace, Marker, Ink, Picture, Mask, Box}
readonly record struct Pt(double X,double Y);
readonly record struct Area(double X,double Y,double W,double H){
 [JsonIgnore] public double Right=>X+W;
 [JsonIgnore] public double Bottom=>Y+H;
 public bool Has(Pt p)=>p.X>=X&&p.Y>=Y&&p.X<=Right&&p.Y<=Bottom;
 public static Area From(Pt a,Pt b)=>new(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Abs(a.X-b.X),Math.Abs(a.Y-b.Y));
}
record Mark(Tool Kind,Area Box,string Text="",double Size=14,string Color="#162947",Pt[]? Line=null,byte[]? Image=null,int Angle=0);
record Page(int Source,int Index,double W,double H, Mark[] Items,int Turn=0){
 public static Page Blank()=>new(-1,0,595.28,841.89,[]);
 [JsonIgnore] public double Width=>Turn%2==0?W:H;
 [JsonIgnore] public double Height=>Turn%2==0?H:W;
 public Page Plus(Mark m)=>this with {Items=[..Items,m]};
 public Page Rotate(){
   var items=Items.Select(m=>m with {Angle=(m.Angle+1)%4,Box=new Area(Height-m.Box.Bottom,m.Box.X,m.Box.H,m.Box.W),Line=m.Line?.Select(a=>new Pt(Height-a.Y,a.X)).ToArray()}).ToArray();
   return this with {Turn=(Turn+1)%4, Items=items};
 }
}
record State(Page[] Pages,int At){
 [JsonIgnore] public Page Current=>Pages[At];
 public State With(Page p){var a=Pages.ToArray();a[At]=p;return new(a,At);}
}
class Fonts:IFontResolver {
 public static readonly string FileName=OperatingSystem.IsWindows()?Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts),"arial.ttf"):"/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf";
 public byte[] GetFont(string faceName)=>File.ReadAllBytes(FileName);
 public FontResolverInfo ResolveTypeface(string familyName,bool bold,bool italic)=>new("SaarSans");
}
static class Drawing {
 public static readonly SKTypeface Face=SKTypeface.FromFile(Fonts.FileName)??throw new InvalidOperationException("DejaVu Sans");
 public static SKBitmap Canvas(double w,double h,double zoom){
  zoom=Math.Min(zoom,Math.Min(6200/Math.Max(w,h),Math.Sqrt(16000000/(w*h))));
  return new(Math.Max(1,(int)Math.Round(w*zoom)),Math.Max(1,(int)Math.Round(h*zoom)),SKColorType.Bgra8888,SKAlphaType.Premul);
 }
 public static SKBitmap Decode(byte[] data){
   using var codec=SKCodec.Create(new SKMemoryStream(data));
   if(codec==null||(long)codec.Info.Width*codec.Info.Height>52000000)throw new InvalidDataException(Lang.T("Bild zu groß oder nicht lesbar.","Image too large or unreadable."));
   return SKBitmap.Decode(codec)??throw new InvalidDataException();
 }
 public static byte[] Png(SKBitmap image){
   using var data=image.Encode(SKEncodedImageFormat.Png,100);return data.ToArray();
 }
 static string[] Lines(Mark m)=>m.Text.Replace("\r","").Split('\n');
 public static (double w,double h,double baseline,double step) Measure(Mark m){
   using var font=new SKFont(Face,(float)m.Size){Subpixel=true,LinearMetrics=true};
   var lines=Lines(m);var fm=font.Metrics;var step=fm.Descent-fm.Ascent+fm.Leading;
   return (lines.Max(l=>font.MeasureText(l))+2,lines.Length*step+1,-fm.Ascent,step);
 }
 public static bool Native(Mark m)=>m.Kind==Tool.Text&&m.Angle==0&&m.Text.All(c=>c is '\r' or '\n'||(c>=' '&&c<='\u024F')||c is '€' or '–' or '—' or '„' or '“' or '”' or '’');
 public static void WriteText(XGraphics g,Mark m){
   var a=m.Box;var t=Measure(m);var scale=Math.Min(1,Math.Min(a.W/t.w,a.H/t.h));
   var f=new XFont("SaarSans",m.Size*scale,XFontStyleEx.Regular,new XPdfFontOptions(PdfFontEncoding.Unicode));
   var c=SKColor.Parse(m.Color);var brush=new XSolidBrush(XColor.FromArgb(c.Red,c.Green,c.Blue));
   var save=g.Save();g.IntersectClip(new XRect(a.X,a.Y,a.W,a.H));int i=0;
   foreach(var line in Lines(m)){
    if(line.Length!=0)g.DrawString(line,f,brush,a.X,a.Y+(t.baseline+i*t.step)*scale);i++;
   }
   g.Restore(save);
 }
 static void Draw(SKCanvas dc,Mark m){
  var a=m.Box;using var paint=new SKPaint{Color=SKColor.Parse(m.Color),IsAntialias=true};
  if(m.Kind==Tool.Ink&&m.Line is {Length:>0} pts){
   paint.StrokeWidth=(float)m.Size;paint.StrokeCap=SKStrokeCap.Round;paint.StrokeJoin=SKStrokeJoin.Round;paint.Style=SKPaintStyle.Stroke;
   using var path=new SKPath();path.MoveTo((float)pts[0].X,(float)pts[0].Y);foreach(var p in pts)path.LineTo((float)p.X,(float)p.Y);dc.DrawPath(path,paint);return;
  }
  dc.Save();dc.Translate((float)(a.X+a.W/2),(float)(a.Y+a.H/2));dc.RotateDegrees(90*m.Angle);
  float w=(float)(m.Angle%2==0?a.W:a.H),h=(float)(m.Angle%2==0?a.H:a.W);
  dc.Translate(-w/2,-h/2);var box=SKRect.Create(w,h);
  switch(m.Kind){
    case Tool.Text:case Tool.Replace:
      if(m.Kind==Tool.Replace){using var white=new SKPaint{Color=SKColors.White};dc.DrawRect(box,white);}
      dc.ClipRect(box);var t=Measure(m);dc.Scale((float)Math.Min(1,Math.Min(w/t.w,h/t.h)));
      using(var font=new SKFont(Face,(float)m.Size){Subpixel=true,LinearMetrics=true}){
       int i=0;foreach(var line in Lines(m))dc.DrawText(line,0,(float)(t.baseline+i++*t.step),SKTextAlign.Left,font,paint);
      }break;
    case Tool.Picture:using(var img=Decode(m.Image!))dc.DrawBitmap(img,box);break;
    case Tool.Marker:paint.Color=new(255,215,16,112);dc.DrawRect(box,paint);break;
    case Tool.Box:paint.Style=SKPaintStyle.Stroke;paint.StrokeWidth=1.6f;dc.DrawRect(box,paint);break;
    case Tool.Mask:paint.Color=SKColors.Black;paint.IsAntialias=false;box.Inflate(1,1);dc.DrawRect(box,paint);break;
  }
  dc.Restore();
 }
 public static SKBitmap Compose(Page p,SKBitmap? source,double z,bool transparent=false){
   var result=Canvas(p.Width,p.Height,z);using var dc=new SKCanvas(result);
   dc.Clear(transparent?SKColors.Transparent:SKColors.White);dc.Scale((float)(result.Width/p.Width),(float)(result.Height/p.Height));
   if(source!=null){
    dc.Save();dc.Translate((float)(p.Width/2),(float)(p.Height/2));dc.RotateDegrees(90*p.Turn);
    dc.DrawBitmap(source,SKRect.Create((float)-p.W/2,(float)-p.H/2,(float)p.W,(float)p.H));dc.Restore();
   }
   foreach(var item in p.Items.OrderBy(m=>m.Kind==Tool.Mask))Draw(dc,item);
   dc.Flush();return result;
 }
}

