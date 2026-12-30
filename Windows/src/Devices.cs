using System.Windows;
using System.Windows.Documents;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using static Saar.Lang;
using static Saar.Engine;
using PdfSharp.Drawing;
namespace Saar;
class PrintPages(List<byte[]> pages,Size size,Rect printable):DocumentPaginator {
 public override bool IsPageCountValid=>true;
 public override int PageCount=>pages.Count;
 public override Size PageSize {get;set;}=size;
 public override IDocumentPaginatorSource Source=>null!;
 public override DocumentPage GetPage(int pageNumber){
   if(pageNumber<0||pageNumber>=PageCount)return DocumentPage.Missing;
   var picture=Decode(new MemoryStream(pages[pageNumber]));
   var visual=new DrawingVisual();
   using(var dc=visual.RenderOpen()){
     var k=Math.Min(printable.Width/picture.PixelWidth,printable.Height/picture.PixelHeight);
     var w=k*picture.PixelWidth;var h=k*picture.PixelHeight;
     dc.DrawImage(picture,new Rect(printable.Left+(printable.Width-w)/2,printable.Top+(printable.Height-h)/2,w,h));
   }
   return new DocumentPage(visual,PageSize,new Rect(PageSize),printable);
 }
 public static Page[] Choose(State state,PageRangeSelection selection,int first,int last){
   if(selection==PageRangeSelection.CurrentPage)return [state.Current];
   if(selection!=PageRangeSelection.UserPages)return state.Pages;
   if(first<1||last>state.Pages.Length||first>last)throw new ArgumentException(T("Ungültiger Seitenbereich.","Invalid page range."));
   return state.Pages[(first-1)..last];
 }
}
static class Capture {
 public static byte[]? Scanner(){
   var type=Type.GetTypeFromProgID("WIA.CommonDialog")??throw new NotSupportedException();
   dynamic dialog=Activator.CreateInstance(type)!;dynamic? image=null;dynamic? data=null;
   try{
    image=dialog.ShowAcquireImage(1,0,131072,"{B96B3CAB-0728-11D3-9D7B-0000F81EF32E}",true,true,false);
    if(image==null)return null;
    data=image.FileData;return (byte[])data.BinaryData;
   }finally{
    if(data!=null)Marshal.FinalReleaseComObject(data);
    if(image!=null)Marshal.FinalReleaseComObject(image);
    Marshal.FinalReleaseComObject(dialog);
   }
 }
 public static List<BitmapSource> Frames(byte[] image){
   if(image.Length>150_000_000)throw new InvalidDataException(T("Zu große Bilddatei.","Image file too large."));
   using var stream=new MemoryStream(image);
   var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad);
   var frames=new List<BitmapSource>();
   foreach(var f in decoder.Frames){
    if((long)f.PixelWidth*f.PixelHeight>55000000)throw new InvalidDataException(T("Bitte eine niedrigere Scanauflösung wählen.","Please lower the scan resolution."));
    f.Freeze();frames.Add(f);
   }
   return frames;
 }
 public static byte[] ToPdf(List<BitmapSource> images){
   using var pdf=new PdfSharp.Pdf.PdfDocument();
   foreach(var f in images){
    var p=pdf.AddPage();double w=595.28,h=841.89;if(f.PixelWidth>f.PixelHeight)(w,h)=(h,w);
    p.Width=XUnit.FromPoint(w);p.Height=XUnit.FromPoint(h);
    var scale=Math.Min(w/f.PixelWidth,h/f.PixelHeight);
    double iw=scale*f.PixelWidth, ih=scale*f.PixelHeight;
    using var file=new MemoryStream(Png(f));using var x=XImage.FromStream(file);
    using var g=XGraphics.FromPdfPage(p);g.DrawImage(x,(w-iw)/2,(h-ih)/2,iw,ih);
   }
   using var dest=new MemoryStream();pdf.Save(dest,false);return dest.ToArray();
 }
}
public partial class Editor {
 async void Print(){
  try{
   if(engine.Locked&&!Ask(T("Die Seiten werden unverschlüsselt zum Drucker gesendet. Fortfahren?","Pages will be sent to the printer without encryption. Continue?")))return;
   var d=new PrintDialog{CurrentPageEnabled=true,UserPageRangeEnabled=true,MinPage=1,MaxPage=(uint)state.Pages.Length,PageRange=new PageRange(1,state.Pages.Length),PageRangeSelection=PageRangeSelection.AllPages};
   if(d.ShowDialog()!=true)return;
   var pages=PrintPages.Choose(state,d.PageRangeSelection,d.PageRange.PageFrom,d.PageRange.PageTo);
   var cap=d.PrintQueue.GetPrintCapabilities(d.PrintTicket);var area=cap.PageImageableArea;
   double pw=cap.OrientedPageMediaWidth??d.PrintableAreaWidth,ph=cap.OrientedPageMediaHeight??d.PrintableAreaHeight;
   var rect=area==null?new Rect(12,12,pw-24,ph-24):new Rect(area.OriginWidth,area.OriginHeight,area.ExtentWidth,area.ExtentHeight);
   var frames=new List<byte[]>();long bytes=0;
   Begin(T("Druck wird vorbereitet…","Preparing print job…"));
   foreach(var p in pages){
    Status.Text=T($"Druck vorbereiten   {frames.Count+1} / {pages.Length}   ·   Esc zum Abbrechen",$"Preparing print job   {frames.Count+1} / {pages.Length}   ·   Esc to cancel");
    await Dispatcher.Yield(DispatcherPriority.Background);cancel!.Token.ThrowIfCancellationRequested();
    var bmp=Compose(p,await engine.Base(p,2.25),2.25);var png=Png(bmp);
    bytes+=png.Length;if(bytes>400_000_000)throw new IOException(T("Bitte kleinere Seitenbereiche drucken.","Please print smaller ranges."));
    frames.Add(png);
   }
   cancel!.Token.ThrowIfCancellationRequested();
   d.PrintDocument(new PrintPages(frames,new Size(pw,ph),rect),"SaarOSS PDF Editor");
   End();Status.Text=T("Druckauftrag übergeben.","Print job submitted.");
  }catch(OperationCanceledException){}catch(Exception e){Error(e);}finally{if(busy)End();}
 }
 async void Acquire(){
   if(engine.ReadOnly)return;
   var w=Dialog(T("Scannen","Scan"),out var box,555);
   var intro=Text(Opened?T("Die neuen A4-Seiten werden nach der aktuellen Seite eingefügt.","New A4 pages will be inserted after this page."):T("Erstelle eine PDF aus Scans oder gespeicherten Bildern.","Create a PDF from scans or saved images."));
   box.Children.Add(intro);
   var batch=new List<BitmapSource>();var preview=new Image{Height=218,Stretch=Stretch.Uniform};
   box.Children.Add(new Border{Background=Hex("#E8F0FB"),CornerRadius=new(8),Padding=new(8),Child=preview,Margin=new(0,12,0,8)});
   var status=Text("",13);box.Children.Add(status);
   var row=Row(box);row.Margin=new(0,8,0,4);
   Button del=null!,ok=null!;
   void UpdateView(){
    ok.IsEnabled=del.IsEnabled=batch.Count>0;
    preview.Source=batch.LastOrDefault();
    status.Text=batch.Count==0?T("Scanner mit WIA-Treiber oder Bilder auswählen.","Choose a WIA scanner or image files."):T($"Vorschau der letzten Seite   ·   insgesamt {batch.Count}",$"Last page preview   ·   {batch.Count} total");
   }
   void Collect(byte[] bytes){
    var frames=Capture.Frames(bytes);
    if(batch.Concat(frames).Sum(f=>(long)f.PixelWidth*f.PixelHeight)>110_000_000)throw new InvalidDataException(T("Bitte die bisherigen Seiten einfügen und danach weiterscannen.","Insert the existing pages before scanning more."));
    batch.AddRange(frames);UpdateView();
   }
   Btn(row,"\uE8FE",T("Blatt scannen","Scan sheet"),T("Windows-Scanner auswählen und eine Seite scannen","Choose a Windows scanner and scan one sheet"),()=>{
    try{var data=Capture.Scanner();if(data!=null)Collect(data);}
    catch(COMException ex) when((uint)ex.HResult is 0x800704C7 or 0x80210064){}
    catch(COMException ex){MessageBox.Show(w,T("Kein erreichbarer WIA-Scanner. Gerät, Treiber und Windows-Bilderfassung prüfen oder Bilder laden.","No accessible WIA scanner. Check device, driver and Windows Image Acquisition or load images.")+$"\n0x{ex.HResult:X8}","SaarOSS");}
    catch(NotSupportedException){MessageBox.Show(w,T("WIA ist nicht verfügbar. Bitte Bilder laden.","WIA unavailable. Please load images."));}
   },0,true);
   Btn(row,"\uEB9F",T("Bilder laden","Load images"),"PNG · JPEG · TIFF · BMP",()=>{
    var files=new OpenFileDialog{Multiselect=true,Filter="PNG, JPEG, TIFF, BMP|*.png;*.jpg;*.jpeg;*.tif;*.tiff;*.bmp"};
    if(files.ShowDialog(w)==true)foreach(var file in files.FileNames){
     if(new FileInfo(file).Length>150_000_000)throw new IOException(T("Bild zu groß.","Image too large."));
     Collect(File.ReadAllBytes(file));
    }
   });
   del=Btn(row,"\uE74D",T("Letzte löschen","Remove last"),T("Letztes Blatt entfernen","Remove the last sheet"),()=>{batch.RemoveAt(batch.Count-1);UpdateView();});
   box.Children.Add(Text(T("Für jedes weitere Blatt erneut scannen. Empfohlen sind 200 bis 300 dpi. Nach dem Einfügen steht OCR zur Verfügung.","Scan again for each additional sheet. We suggest 200 to 300 dpi. OCR is available after insertion."),13));
   ok=Buttons(w,box,Opened?T("Seiten einfügen","Insert pages"):T("Dokument erstellen","Create document"));UpdateView();
   if(w.ShowDialog()!=true||batch.Count==0)return;
   Begin(T("Verarbeite Scans…","Processing scans…"));
   try{
    var en=Opened?engine:new Engine();var pp=await en.Add(Capture.ToPdf(batch));End();
    if(!Opened){Reset(en,new(pp,0),"Scan.pdf");dirty=true;Refresh();}
    else{var a=state.Pages.ToList();a.InsertRange(state.At+1,pp);Change(new(a.ToArray(),state.At+1));}
   }catch(Exception e){Error(e);}finally{if(busy)End();}
 }
}

