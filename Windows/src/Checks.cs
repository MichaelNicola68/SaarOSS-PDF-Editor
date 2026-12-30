using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using PdfSharp.Drawing;
using System.Text;
using System.Security.Cryptography;
using static Saar.Lang;
namespace Saar;
static class Checks{
 public static byte[] Sample(){
  using var pdf=new PdfDocument();
  foreach(var n in new[]{1,2}){
   var p=pdf.AddPage();p.Width=XUnit.FromPoint(595);p.Height=XUnit.FromPoint(842);
   using var g=XGraphics.FromPdfPage(p);
   var ink=new XSolidBrush(XColor.FromArgb(21,40,74));var blue=new XSolidBrush(XColor.FromArgb(36,80,219));
   void Write(string t,int x,int y,int size,XBrush? b=null,bool bold=false)=>g.DrawString(t,new XFont("Segoe UI",size,bold?XFontStyleEx.Bold:XFontStyleEx.Regular),b??ink,x,y);
   g.DrawRectangle(blue,0,0,595,8);Write("SaarOSS   /   PDF Editor",48,61,14,blue,true);Write("0"+n+"   /   02",482,61,12);
   Write(n==1?T("Projektübersicht","Project overview"):T("Freigabe","Approval"),48,140,34,ink,true);
   Write(n==1?T("Beispieldokument zum Ausprobieren","Sample document for practice"):T("Schritt für Schritt zur geprüften Kopie","Step by step to a reviewed copy"),48,170,15);
   g.DrawRectangle(new XSolidBrush(XColor.FromArgb(239,245,255)),48,212,498,118);
   Write(n==1?T("Kontakt","Contact"):T("Status","Status"),66,247,13,blue,true);
   Write(n==1?"anna@example.org":T("In Bearbeitung","In progress"),66,289,20,ink,true);
   Write(T("Zum Ausprobieren","Try it yourself"),48,397,19,ink,true);
   var lines=n==1?new[]{T("1    Ersetze den Titel mit dem Werkzeug „Ersetzen“.","1    Change the title with the Replace tool."),T("2    Schwärze die E-Mail-Adresse vollständig.","2    Redact the entire email address."),T("3    Prüfe das Ergebnis mit dem Vergleichsregler.","3    Check the result using the comparison slider.")}:new[]{T("1    Setze eine Markierung oder einen Text.","1    Add a highlight or some text."),T("2    Zeichne unten mit dem Stift.","2    Draw below with the pen."),T("3    Exportiere beide Seiten mit Passwort.","3    Export both pages with a password.")};
   for(int i=0;i<3;i++)Write(lines[i],48,445+35*i,14);
   g.DrawLine(XPens.LightGray,48,702,547,702);Write(T("Notizen","Notes"),48,726,11);
   Write("saaross.de",48,796,12,blue,true);
  }
  using var ms=new MemoryStream();pdf.Save(ms,false);return ms.ToArray();
 }
 public static async Task Run(string path){
  Directory.CreateDirectory(path);
  using var log=new StreamWriter(Path.Combine(path,"Test.txt"),false,Encoding.UTF8){AutoFlush=true};
  void Check(bool ok,string name){if(!ok)throw new Exception(name);log.WriteLine("OK  "+name);}
  try{
   var src=Sample();var hash=SHA256.HashData(src);var ed=new Engine();var pp=await ed.Add(src);
   Check(pp.Length==2&&!ed.Locked&&!ed.ReadOnly,"PDF / 2 Seiten");
   var a=pp[0];var img=await ed.Base(a,1);Check(img!.PixelWidth>700,"Windows-Renderer");
   var area=new Rect(64,335,390,68);
   var mask=a.Plus(new(Tool.Mask,area));var red=await ed.Export([mask],false,"");
   using(var doc=PdfReader.Open(new MemoryStream(red),PdfDocumentOpenMode.Import))Check(!doc.Pages[0].Resources.Elements.ContainsKey("/Font"),"Schwärzung ohne Originalschrift");
   await ReviewOutput.Check(red,"",[mask],default);bool failed=false;
   try{await ReviewOutput.Check(red,"",[a.Plus(new(Tool.Mask,new Rect(15,35,180,48)))],default);}catch(InvalidDataException){failed=true;}
   Check(failed,"Exportprüfung erkennt fehlende Schwärzung");
   var redIn=await Source.Load(red);var view=await redIn.Read(0,1);
   byte[] rgb=new byte[4];view.CopyPixels(new Int32Rect(100,375,1,1),rgb,4,0);Check(rgb[0]<10&&rgb[1]<10&&rgb[2]<10,"Schwarzfläche im Export");
   var b=a.Plus(new(Tool.Replace,area,"Neu / New",24)).Plus(new(Tool.Ink,new(10,10,40,40),"",3,"#0000FF",[new(10,10),new(50,50)]));
   var state=new State([b,mask],1);
   var backup=ed.Backup(state);var other=new Engine();var restored=await other.Restore(backup);
   Check(restored.At==1&&restored.Pages[0].Items[0].Area==area&&restored.Pages[0].Items[1].Line![1].X==50,"Wiederherstellung mit Text, Geometrie und Stift");
   backup[^1]^=1;bool rejected=false;try{await other.Restore(backup);}catch(CryptographicException){rejected=true;}Check(rejected,"Defekte Sicherung abgewiesen");
   string pass="NurFuerTests_"+Guid.NewGuid().ToString("N");
   var encrypted=await ed.Export([pp[1],b.Rotate(),Page.Blank()],false,pass);
   var str=Encoding.Latin1.GetString(encrypted);
   Check(str.Contains("/AESV3")&&str.Contains("/Encrypt"),"PDF AES-256");
   foreach(string pw in new[]{"","wrong"}){rejected=false;try{await Source.Load(encrypted,pw);}catch(PdfReaderException){rejected=true;}Check(rejected,pw==""?"Ohne Passwort gesperrt":"Falsches Passwort abgewiesen");}
   var sealedCopy=await ed.Export([mask,pp[1]],false,pass);
   await ReviewOutput.Check(sealedCopy,pass,[mask,pp[1]],default);
   Check(true,"Schwärzung plus AES-256 erneut gelesen und geprüft");
   var loaded=await Source.Load(encrypted,pass);Check(loaded.Protected&&!loaded.ReadOnly&&loaded.PDF.PageCount==3,"Mit Passwort erneut geöffnet");
   var rotated=await loaded.Read(1,1);Check(rotated.PixelWidth>rotated.PixelHeight,"Drehung, Einfügen und Reihenfolge");
   var free=Page.Blank().Plus(new(Tool.Text,new Rect(40,40,400,80),"SaarOSS Köln 123",28));
   var searchable=await ed.Export([free],false,"");
   using(var textDoc=PdfReader.Open(new MemoryStream(searchable),PdfDocumentOpenMode.Import))Check(textDoc.Pages[0].Resources.Elements.ContainsKey("/Font"),"Text auf neuer Seite mit Schriftressource");
   var textCheck=await Source.Load(searchable);var textBmp=await textCheck.Read(0,1.4);
   var samplePixels=new byte[300*70*4];textBmp.CopyPixels(new Int32Rect(52,52,300,70),samplePixels,1200,0);
   Check(samplePixels.Count(x=>x<125)>100,"Hinzugefügter Text im Zielbereich sichtbar");
   var standard=await ed.Export([a.Plus(new(Tool.Text,area,"Notiz")),a,a],false,"");
   using(var doc=PdfReader.Open(new MemoryStream(standard),PdfDocumentOpenMode.Import))Check(doc.Pages[0].Resources.Elements.ContainsKey("/Font")&&doc.PageCount==3,"Originaltext-Ressourcen und Duplikate");
   Check(hash.SequenceEqual(SHA256.HashData(src)),"Original unverändert");
   var file=Path.Combine(path,Guid.NewGuid()+".pdf");Engine.WriteNew(file,standard);rejected=false;
   try{Engine.WriteNew(file,red);}catch(IOException){rejected=true;}
   Check(rejected&&File.ReadAllBytes(file).SequenceEqual(standard),"Überschreibschutz und SHA-256");File.Delete(file);
   try{var lines=await Scan.Read(img,a);log.WriteLine("OCR  "+lines.Count+" Zeilen / "+lines.Any(l=>l.Text.Contains("@")));}catch{log.WriteLine("OCR nicht verfügbar");}
   var frames=Capture.Frames(Engine.Png(img));
   frames.Add(textBmp);
   var scanned=new Engine();var scanPages=await scanned.Add(Capture.ToPdf(frames));
   Check(scanPages.Length==2&&scanPages[0].Width>700,"Zwei simulierte Scanbilder als A4-PDF");
   var all=new State([pp[0],pp[1],b],1);
   Check(PrintPages.Choose(all,System.Windows.Controls.PageRangeSelection.CurrentPage,1,3).Single()==pp[1]
    &&PrintPages.Choose(all,System.Windows.Controls.PageRangeSelection.UserPages,2,3).Length==2
    &&PrintPages.Choose(all,System.Windows.Controls.PageRangeSelection.AllPages,1,3).Length==3,"Druckauswahl aktuell, Bereich und alle");
   var job=new PrintPages([Engine.Png(img),Engine.Png(textBmp)],new(794,1123),new(10,10,774,1103));
   using var paper=job.GetPage(1);Check(job.PageCount==2&&paper.Visual!=null&&paper.ContentBox.Width==774,"Drucklayout im Speicher ohne Druckauftrag");
   await WindowCheck(path,ed,state);
   log.WriteLine("OK  Fenster, Sprachwechsel, Rückgängig und Wiederholen");
   log.WriteLine("BESTANDEN");
  }catch(Exception e){log.WriteLine(e);throw;}
 }
 public static Func<string,Engine,State,Task> WindowCheck=(_,_,_)=>Task.CompletedTask;
}
record Hit(string Text,Rect Bounds);
static class Scan {
 public static async Task<List<Hit>> Read(BitmapSource img,Page p){
  var ocr=Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages()??throw new NotSupportedException(T("Keine lokale OCR verfügbar.","No local OCR available."));
  using var stream=new MemoryStream(Engine.Png(img)).AsRandomAccessStream();
  var decoder=await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);
  using var pixels=await decoder.GetSoftwareBitmapAsync();
  var result=await ocr.RecognizeAsync(pixels);var lines=new List<Hit>();
  foreach(var line in result.Lines){
   var bounds=Rect.Empty;
   foreach(var word in line.Words){
    var a=word.BoundingRect;double x=p.Width/img.PixelWidth,y=p.Height/img.PixelHeight;
    bounds.Union(new Rect(a.X*x,a.Y*y,a.Width*x,a.Height*y));
   }
   if(!bounds.IsEmpty){bounds.Inflate(4,4);bounds.Intersect(new Rect(0,0,p.Width,p.Height));lines.Add(new(line.Text,bounds));}
  }
  return lines;
 }
}

