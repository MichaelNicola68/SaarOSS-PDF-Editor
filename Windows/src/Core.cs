using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using PdfSharp.Drawing;
using Windows.Storage.Streams;
using Windows.Data.Pdf;
using Doc=PdfSharp.Pdf.PdfDocument;
using Reader=Windows.Data.Pdf.PdfDocument;
using static Saar.Lang;
namespace Saar;
static class Lang {
 public static bool EN;
 public static string T(string de,string en)=>EN?en:de;
}
enum Tool {Select, Text, Replace, Marker, Ink, Picture, Mask, Box}
record Mark(Tool Kind, Rect Area, string Text="", double Size=18, string Color="#162947",Point[]? Line=null,byte[]? Image=null,int Angle=0);
record Page(int Source,int Index,double W,double H, Mark[] Items,int Turn=0){
 public static Page Blank()=>new(-1,0,793.7,1122.52,[]);
 public double Width=>Turn%2==0?W:H;
 public double Height=>Turn%2==0?H:W;
 public Page Plus(Mark m)=>this with {Items=[..Items,m]};
 public Page Rotate(){
   Point Map(Point a)=>new(Height-a.Y,a.X);
   var items=Items.Select(m=>m with {Angle=(m.Angle+1)%4,Area=new Rect(Map(m.Area.TopLeft),Map(m.Area.BottomRight)),Line=m.Line?.Select(Map).ToArray()}).ToArray();
   return this with {Turn=(Turn+1)%4, Items=items};
 }
}
record State(Page[] Pages,int At){
 public Page Current=>Pages[At];
 public State With(Page p){var a=Pages.ToArray();a[At]=p;return new(a,At);}
}
class Source {
 public required byte[] Data;
 public required Reader PDF;
 public bool Protected,ReadOnly;
 public static async Task<Source> Load(byte[] data,string pwd=""){
   if(data.Length<5||data.Length>240_000_000)throw new IOException(T("Dateigröße außerhalb des Bereichs (max. 240 MB).","Invalid file size (maximum 240 MB)."));
   bool locked=false,ro=false;
   using(var input=PdfReader.Open(new MemoryStream(data),pwd,PdfDocumentOpenMode.Import)){
    if(input.PageCount<1||input.PageCount>3000)throw new InvalidDataException(T("Erlaubt sind 1 bis 3000 Seiten.","1 to 3000 pages are supported."));
    locked=input.SecuritySettings.IsEncrypted || pwd.Length>0 || data.AsSpan().IndexOf("/Encrypt"u8)>=0;
    var sec=input.SecuritySettings;
    ro=locked && (!sec.PermitPrint||!sec.PermitModifyDocument||!sec.PermitExtractContent||!sec.PermitAssembleDocument||!sec.PermitAnnotations);
    if(locked){
      using var clean=new Doc();
      foreach(var p in input.Pages)clean.AddPage(p);
      using var ms=new MemoryStream();clean.Save(ms,false);data=ms.ToArray();
    }
   }
   var pdf=await Reader.LoadFromStreamAsync(new MemoryStream(data).AsRandomAccessStream());
   return new Source{Data=data,PDF=pdf,Protected=locked,ReadOnly=ro};
 }
 public Page Get(int id,int index){
   using var p=PDF.GetPage((uint)index);
   if(p.Size.Width<1||p.Size.Height<1||p.Size.Width>30000||p.Size.Height>30000)throw new InvalidDataException(T("Ungeeignete Seitengröße.","Unsupported page dimensions."));
   return new(id,index,p.Size.Width,p.Size.Height,[]);
 }
 public async Task<BitmapSource> Read(int i,double scale){
   using var p=PDF.GetPage((uint)i);
   using var buffer=new InMemoryRandomAccessStream();
   var opt=new PdfPageRenderOptions{DestinationWidth=(uint)Math.Max(1,Math.Round(p.Size.Width*scale)),DestinationHeight=(uint)Math.Max(1,Math.Round(p.Size.Height*scale))};
   await p.RenderToStreamAsync(buffer,opt);
   buffer.Seek(0);using var stream=buffer.AsStreamForRead();
   return Engine.Decode(stream);
 }
}
record Snapshot(byte[][] Pdf,bool[] Locked,Page[] Pages,int At);
class Engine {
 public List<Source> Sources=new();
 public bool ReadOnly=>Sources.Any(s=>s.ReadOnly);
 public bool Locked=>Sources.Any(s=>s.Protected);
 public async Task<Page[]> Add(byte[] data,string pwd=""){
   var s=await Source.Load(data,pwd);
   var list=Enumerable.Range(0,(int)s.PDF.PageCount).Select(i=>s.Get(Sources.Count,i)).ToArray();
   Sources.Add(s);return list;
 }
 public static BitmapSource Decode(Stream stream){
   var f=BitmapFrame.Create(stream,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad);f.Freeze();return f;
 }
 public static byte[] Png(BitmapSource image){
   var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(image));using var s=new MemoryStream();enc.Save(s);return s.ToArray();
 }
 public static double Scale(Page p,double z)=>Math.Min(z,Math.Min(5800/Math.Max(p.Width,p.Height),Math.Sqrt(16000000/(p.Width*p.Height))));
 public async Task<BitmapSource?> Base(Page p,double scale)=>p.Source<0?null:await Sources[p.Source].Read(p.Index,Scale(p,scale));
 public static Brush Hex(string color)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
 public static FormattedText Words(Mark m)=>new(m.Text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),m.Size,Hex(m.Color),1);
 public static void Draw(DrawingContext dc,Mark m){
   var a=m.Area;var b=Hex(m.Color);
   if(m.Angle!=0 && m.Kind is Tool.Picture or Tool.Text or Tool.Replace){
     dc.PushTransform(new TranslateTransform(a.X+a.Width/2,a.Y+a.Height/2));dc.PushTransform(new RotateTransform(m.Angle*90));
     double w=m.Angle%2==1?a.Height:a.Width,h=m.Angle%2==1?a.Width:a.Height;
     Draw(dc,m with {Angle=0,Area=new Rect(-w/2,-h/2,w,h)});dc.Pop();dc.Pop();return;
   }
   switch(m.Kind){
    case Tool.Text:case Tool.Replace:
      if(m.Kind==Tool.Replace)dc.DrawRectangle(Brushes.White,null,a);
      var text=Words(m);
      var k=Math.Min(1,Math.Min(a.Width/Math.Max(1,text.WidthIncludingTrailingWhitespace),a.Height/text.Height));
      dc.PushClip(new RectangleGeometry(a));dc.PushTransform(new TranslateTransform(a.Left,a.Top));
      dc.PushTransform(new ScaleTransform(k,k));dc.DrawText(text,new());dc.Pop();dc.Pop();dc.Pop();break;
    case Tool.Picture:
      using(var ms=new MemoryStream(m.Image!))dc.DrawImage(Decode(ms),a);break;
    case Tool.Ink:
      var pen=new Pen(b,m.Size){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
      var g=new StreamGeometry();using(var c=g.Open()){c.BeginFigure(m.Line![0],false,false);c.PolyLineTo(m.Line,true,true);}dc.DrawGeometry(null,pen,g);break;
    case Tool.Marker:dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(105,255,214,21)),null,a);break;
    case Tool.Box:dc.DrawRectangle(null,new Pen(b,2),a);break;
    case Tool.Mask:dc.DrawRectangle(Brushes.Black,null,new Rect(a.X-1,a.Y-1,a.Width+2,a.Height+2));break;
   }
 }
 public static BitmapSource Compose(Page p,BitmapSource? basis,double scale,bool transparent=false){
   scale=Scale(p,scale);
   int w=Math.Max(1,(int)Math.Round(p.Width*scale)),h=Math.Max(1,(int)Math.Round(p.Height*scale));
   var visual=new DrawingVisual();
   using(var dc=visual.RenderOpen()){
    dc.PushTransform(new ScaleTransform(w/p.Width,h/p.Height));
    if(!transparent)dc.DrawRectangle(Brushes.White,null,new(0,0,p.Width,p.Height));
    if(basis!=null){
      dc.PushTransform(new TranslateTransform(p.Width/2,p.Height/2));dc.PushTransform(new RotateTransform(p.Turn*90));
      dc.DrawImage(basis,new Rect(-p.W/2,-p.H/2,p.W,p.H));dc.Pop();dc.Pop();
    }
    foreach(var item in p.Items.OrderBy(m=>m.Kind==Tool.Mask))Draw(dc,item);
    dc.Pop();
   }
   var result=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);result.Render(visual);result.Freeze();return result;
 }
 public static bool Private(IEnumerable<Page> pages)=>pages.Any(p=>p.Items.Any(m=>m.Kind==Tool.Mask));
 public async Task<byte[]> Export(Page[] pages,bool flat,string password,Action<int>? progress=null,CancellationToken cancel=default){
   flat|=Private(pages);
   if(ReadOnly)throw new UnauthorizedAccessException();
   using var dest=new Doc();
   var docs=new Dictionary<int,Doc>();
   try{
    int n=0;
    foreach(var page in pages){
     cancel.ThrowIfCancellationRequested();progress?.Invoke(++n);
     var raster=flat||page.Items.Any(x=>x.Kind==Tool.Replace)||page.Turn!=0;
     PdfSharp.Pdf.PdfPage target;
     if(!raster && page.Source>=0){
       if(!docs.TryGetValue(page.Source,out var src))docs[page.Source]=src=PdfReader.Open(new MemoryStream(Sources[page.Source].Data),PdfDocumentOpenMode.Import);
       var old=src.Pages[page.Index];
       if(page.Items.Length>0 && (old.Rotate!=0 || Math.Abs(old.Width.Point-page.Width*.75)>1 || Math.Abs(old.Height.Point-page.Height*.75)>1|| old.CropBox.X1!=0 || old.CropBox.Y1!=0))raster=true;
       target=raster?dest.AddPage():dest.AddPage(old);
     }else target=dest.AddPage();
     if(raster||page.Source<0){target.Width=XUnit.FromPoint(page.Width*.75);target.Height=XUnit.FromPoint(page.Height*.75);}
     if(raster||page.Items.Length>0){
      const double scale=2.25;
      using var g=XGraphics.FromPdfPage(target);
      void Layer(Page set,BitmapSource? basis){
       var bitmap=Compose(set,basis,scale,!raster);
       using var stream=new MemoryStream(Png(bitmap));
       using var image=XImage.FromStream(stream);
       g.DrawImage(image,0,0,target.Width.Point,target.Height.Point);
      }
      if(raster)Layer(page,await Base(page,scale));
      else{
       var stack=new List<Mark>();
       foreach(var mark in page.Items){
        if(!ReviewOutput.NativeText(mark)){stack.Add(mark);continue;}
        if(stack.Count>0){Layer(page with {Items=stack.ToArray()},null);stack.Clear();}
        ReviewOutput.WriteText(g,mark);
       }
       if(stack.Count>0)Layer(page with {Items=stack.ToArray()},null);
      }
     }
     await Task.Yield();
    }
    if(password.Length!=0){
      dest.SecuritySettings.UserPassword=password;dest.SecuritySettings.OwnerPassword=password;
      dest.SecurityHandler.SetEncryptionToV5();
    }
    using var result=new MemoryStream();dest.Save(result,false);
    cancel.ThrowIfCancellationRequested();
    var bytes=result.ToArray();
    using var verified=PdfReader.Open(new MemoryStream(bytes),password,PdfDocumentOpenMode.Import);
    if(verified.PageCount!=pages.Length || (password.Length>0 && bytes.AsSpan().IndexOf("/AESV3"u8)<0))throw new InvalidDataException(T("PDF-Prüfung fehlgeschlagen.","PDF verification failed."));
    if(password.Length>0){
      bool rejected=false;
      try{using var probe=PdfReader.Open(new MemoryStream(bytes),"",PdfDocumentOpenMode.Import);}catch(PdfReaderException){rejected=true;}
      if(!rejected)throw new InvalidDataException(T("Passwortschutz fehlt.","Password protection missing."));
    }
    return bytes;
   }finally{foreach(var d in docs.Values)d.Dispose();}
 }
 public static void WriteNew(string path,byte[] data){
   var tmp=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,Guid.NewGuid().ToString("N")+".part");
   try{
    using(var file=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){file.Write(data);file.Flush(true);}
    using(var saved=File.OpenRead(tmp))if(!SHA256.HashData(saved).SequenceEqual(SHA256.HashData(data)))throw new IOException(T("Prüfsumme falsch.","Checksum mismatch."));
    File.Move(tmp,path,false);
   }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 public byte[] Backup(State state){
   if(ReadOnly)throw new UnauthorizedAccessException();
   var ids=state.Pages.Select(p=>p.Source).Where(i=>i>=0).Distinct().ToList();
   var snapshot=new Snapshot(ids.Select(i=>Sources[i].Data).ToArray(),ids.Select(i=>Sources[i].Protected).ToArray(),state.Pages.Select(p=>p with {Source=ids.IndexOf(p.Source)}).ToArray(),state.At);
   var data=JsonSerializer.SerializeToUtf8Bytes(snapshot);
   try{return ProtectedData.Protect(data,null,DataProtectionScope.CurrentUser);}finally{CryptographicOperations.ZeroMemory(data);}
 }
 public async Task<State> Restore(byte[] bytes){
   var data=ProtectedData.Unprotect(bytes,null,DataProtectionScope.CurrentUser);
   try{
    var snap=JsonSerializer.Deserialize<Snapshot>(data)??throw new InvalidDataException();
    for(int i=0;i<snap.Pdf.Length;i++){var s=await Source.Load(snap.Pdf[i]);s.Protected=snap.Locked[i];Sources.Add(s);}
    if(snap.At<0||snap.At>=snap.Pages.Length||snap.Pages.Any(p=>p.W<1||p.H<1||p.Source>=Sources.Count))throw new InvalidDataException();
    return new State(snap.Pages,snap.At);
   }finally{CryptographicOperations.ZeroMemory(data);}
 }
}


