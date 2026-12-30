using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using static Saar.Lang;
namespace Saar;
static class ReviewOutput {
 public static async Task Check(byte[] bytes,string password,Page[] pages,CancellationToken stop){
  var check=await Source.Load(bytes,password);
  if(check.PDF.PageCount!=pages.Length)throw new InvalidDataException(T("Abweichende Seitenzahl.","Unexpected page count."));
  for(int i=0;i<pages.Length;i++){
   stop.ThrowIfCancellationRequested();var page=pages[i];var fields=page.Items.Where(m=>m.Kind==Tool.Mask).ToArray();
   if(fields.Length==0){if(i==0)await check.Read(i,Engine.Scale(page,.35));continue;}
   var bmp=await check.Read(i,Engine.Scale(page,1.5));
   var pixels=new FormatConvertedBitmap(bmp,PixelFormats.Bgra32,null,0);
   double x=bmp.PixelWidth/page.Width,y=bmp.PixelHeight/page.Height;
   foreach(var f in fields){
    int l=(int)Math.Ceiling(f.Area.Left*x)+1,t=(int)Math.Ceiling(f.Area.Top*y)+1;
    int r=(int)Math.Floor(f.Area.Right*x)-1,b=(int)Math.Floor(f.Area.Bottom*y)-1;
    if(l>=r||t>=b||l<0||t<0||r>bmp.PixelWidth||b>bmp.PixelHeight)
      throw new InvalidDataException(T($"Schwärzung auf Seite {i+1} zu klein oder am Rand. Bitte vergrößern.",$"Redaction on page {i+1} too small or outside the page. Enlarge it."));
    var area=new Int32Rect(l,t,r-l,b-t);int stride=area.Width*4;
    byte[] data=new byte[stride*area.Height];pixels.CopyPixels(area,data,stride,0);
    for(int k=0;k<data.Length;k+=4)
     if(data[k]>18||data[k+1]>18||data[k+2]>18||data[k+3]<245)throw new InvalidDataException(T($"Schwärzung auf Seite {i+1} nicht durchgehend schwarz. Keine Datei gespeichert.",$"Redaction on page {i+1} is not solid black. No file saved."));
   }
  }
 }
 public static bool NativeText(Mark m)=>m.Kind==Tool.Text&&m.Angle==0&&m.Text.All(c=>c is '\r' or '\n'||(c>=' '&&c<='\u024F')||c is '€' or '–' or '—' or '„' or '“' or '”' or '’');
 public static void WriteText(XGraphics g,Mark m){
   var ft=Engine.Words(m);
   double d=.75*Math.Min(1,Math.Min(m.Area.Width/Math.Max(1,ft.WidthIncludingTrailingWhitespace),m.Area.Height/ft.Height));
   var f=new XFont("Segoe UI",m.Size*d,XFontStyleEx.Regular,new XPdfFontOptions(PdfFontEncoding.Unicode));
   var c=(Color)ColorConverter.ConvertFromString(m.Color);var brush=new XSolidBrush(XColor.FromArgb(c.R,c.G,c.B));
   var lines=m.Text.Replace("\r\n","\n").Replace('\r','\n').Split('\n');
   var s=g.Save();
   g.IntersectClip(new XRect(m.Area.Left*.75,m.Area.Top*.75,m.Area.Width*.75,m.Area.Height*.75));
   for(int i=0;i<lines.Length;i++)if(lines[i].Length>0)g.DrawString(lines[i],f,brush,m.Area.Left*.75,m.Area.Top*.75+(ft.Baseline+ft.Height*i/lines.Length)*d);
   g.Restore(s);
 }
}
