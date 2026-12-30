using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PdfSharp.Pdf.IO;
using PdfSharp.Drawing;
using SkiaSharp;
using Doc=PdfSharp.Pdf.PdfDocument;
using static Saar.Lang;
using static Saar.Drawing;
namespace Saar;
class Source:IDisposable {
 public required byte[] Data;
 public required Poppler PDF;
 public bool Protected,ReadOnly;
 public static Source Load(byte[] data,string pwd=""){
   if(data.Length<5||data.Length>240_000_000)throw new IOException(T("PDF bis 240 MB wählen.","Choose a PDF up to 240 MB."));
   bool locked=false,ro=false;
   using(var input=PdfReader.Open(new MemoryStream(data),pwd,PdfDocumentOpenMode.Import)){
    if(input.PageCount<1||input.PageCount>3000)throw new InvalidDataException(T("Erlaubt sind 1 bis 3000 Seiten.","1 to 3000 pages are supported."));
    locked=input.SecuritySettings.IsEncrypted||pwd.Length>0||data.AsSpan().IndexOf("/Encrypt"u8)>=0;
    var sec=input.SecuritySettings;
    ro=locked&&(!sec.PermitPrint||!sec.PermitModifyDocument||!sec.PermitExtractContent||!sec.PermitAssembleDocument||!sec.PermitAnnotations);
    if(locked){
      using var clean=new Doc();foreach(var p in input.Pages)clean.AddPage(p);
      using var ms=new MemoryStream();clean.Save(ms,false);data=ms.ToArray();
    }
   }
   return new Source{Data=data,PDF=new Poppler(data),Protected=locked,ReadOnly=ro};
 }
 public Page Get(int id,int index){
   var (w,h)=PDF.Size(index);
   if(w<1||h<1||w>30000||h>30000||!double.IsFinite(w+h))throw new InvalidDataException(T("Ungeeignete Seitengröße.","Unsupported page dimensions."));
   return new(id,index,w,h,[]);
 }
 public void Dispose()=>PDF.Dispose();
}
record Snapshot(byte[][] Pdf,bool[] Locked,Page[] Pages,int At);
class Engine:IDisposable {
 public List<Source> Sources=new();
 public bool ReadOnly=>Sources.Any(s=>s.ReadOnly);
 public bool Locked=>Sources.Any(s=>s.Protected);
 public void Dispose(){foreach(var s in Sources)s.Dispose();}
 public Page[] Add(byte[] data,string pwd="",bool append=false){
   var s=Source.Load(data,pwd);
   try{
    if(append&&s.ReadOnly)throw new UnauthorizedAccessException(T("Geschützte PDF nur einzeln öffnen.","Open restricted PDFs separately."));
    var list=Enumerable.Range(0,s.PDF.Count).Select(i=>s.Get(Sources.Count,i)).ToArray();
    if(list.Length==0)throw new InvalidDataException();
    Sources.Add(s);return list;
   }catch{s.Dispose();throw;}
 }
 public SKBitmap? Base(Page p,double z)=>p.Source<0?null:Sources[p.Source].PDF.Render(p.Index,z);
 public SKBitmap Render(Page p,double z){
   using var basis=Base(p,z);return Compose(p,basis,z);
 }
 public static void Check(byte[] bytes,string password,Page[] pages){
   using var pdf=new Poppler(bytes,password.Length==0?null:password);
   if(pdf.Count!=pages.Length)throw new InvalidDataException(T("Seitenzahl weicht ab.","Page count mismatch."));
   for(int i=0;i<pages.Length;i++){
    var page=pages[i];var fields=page.Items.Where(m=>m.Kind==Tool.Mask).ToArray();
    if(fields.Length==0){if(i==0){using var probe=pdf.Render(0,.35);}continue;}
    using var bmp=pdf.Render(i,1.9);double x=bmp.Width/page.Width,y=bmp.Height/page.Height;
    foreach(var f in fields){
     int l=(int)Math.Ceiling(f.Box.X*x)+1,t=(int)Math.Ceiling(f.Box.Y*y)+1;
     int r=(int)Math.Floor(f.Box.Right*x)-1,b=(int)Math.Floor(f.Box.Bottom*y)-1;
     if(l>=r||t>=b||l<0||t<0||r>bmp.Width||b>bmp.Height)throw new InvalidDataException(T($"Schwärzung auf Seite {i+1} vergrößern.",$"Enlarge redaction on page {i+1}."));
     var pixels=bmp.GetPixelSpan();
     for(int row=t;row<b;row++)for(int col=l;col<r;col++){
      int k=row*bmp.RowBytes+col*4;
      if(pixels[k]>18||pixels[k+1]>18||pixels[k+2]>18||pixels[k+3]<245)throw new InvalidDataException(T($"Schwärzung auf Seite {i+1} unvollständig.",$"Incomplete redaction on page {i+1}."));
     }
    }
   }
 }
 public static byte[] Project(byte[] data,string password,bool encrypt){
   if(password.Length==0)throw new CryptographicException();
   if(!encrypt&&(data.Length<52||!data.AsSpan(0,8).SequenceEqual("SAARMNT1"u8)))throw new InvalidDataException();
   var result=new byte[encrypt?data.Length+52:data.Length-52];var buf=encrypt?result:data;
   if(encrypt){"SAARMNT1"u8.CopyTo(result);RandomNumberGenerator.Fill(result.AsSpan(8,28));}
   var key=Rfc2898DeriveBytes.Pbkdf2(password,buf.AsSpan(8,16),600000,HashAlgorithmName.SHA256,32);
   try{
    using var cipher=new AesGcm(key,16);
    if(encrypt)cipher.Encrypt(buf.AsSpan(24,12),data,buf.AsSpan(52),buf.AsSpan(36,16),buf.AsSpan(0,24));
    else cipher.Decrypt(buf.AsSpan(24,12),buf.AsSpan(52),buf.AsSpan(36,16),result,buf.AsSpan(0,24));
    return result;
   }finally{CryptographicOperations.ZeroMemory(key);}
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
       if(page.Items.Length>0 && (old.Rotate!=0 || Math.Abs(old.Width.Point-page.Width)>1 || Math.Abs(old.Height.Point-page.Height)>1|| old.CropBox.X1!=0 || old.CropBox.Y1!=0))raster=true;
       target=raster?dest.AddPage():dest.AddPage(old);
     }else target=dest.AddPage();
     if(raster||page.Source<0){target.Width=XUnit.FromPoint(page.Width);target.Height=XUnit.FromPoint(page.Height);}
     if(raster||page.Items.Length>0){
      const double scale=2.25;
      using var g=XGraphics.FromPdfPage(target);
      void Layer(Page set,SKBitmap? basis){
       using var bitmap=Compose(set,basis,scale,!raster);
       using var stream=new MemoryStream(Png(bitmap));
       using var image=XImage.FromStream(stream);
       g.DrawImage(image,0,0,target.Width.Point,target.Height.Point);
      }
      if(raster){using var background=Base(page,scale);Layer(page,background);}
      else{
       var stack=new List<Mark>();
       foreach(var mark in page.Items){
        if(!Drawing.Native(mark)){stack.Add(mark);continue;}
        if(stack.Count>0){Layer(page with {Items=stack.ToArray()},null);stack.Clear();}
        Drawing.WriteText(g,mark);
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
    if(bytes.Length>240000000)throw new IOException(T("PDF größer als 240 MB.","PDF over 240 MB."));Check(bytes,password,pages);return bytes;
   }finally{foreach(var d in docs.Values)d.Dispose();}
 }
 public static void WriteNew(string path,byte[] data){
   var tmp=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,Guid.NewGuid().ToString("N")+".part");
   try{
    var options=new FileStreamOptions{Mode=FileMode.CreateNew,Access=FileAccess.Write,Share=FileShare.None}; if(OperatingSystem.IsLinux())options.UnixCreateMode=UnixFileMode.UserRead|UnixFileMode.UserWrite; using(var file=new FileStream(tmp,options)){file.Write(data);file.Flush(true);}
    using(var saved=File.OpenRead(tmp))if(!SHA256.HashData(saved).SequenceEqual(SHA256.HashData(data)))throw new IOException(T("Prüfsumme falsch.","Checksum mismatch."));
    File.Move(tmp,path,false);
   }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 public byte[] Backup(State state,string password){
   if(ReadOnly)throw new UnauthorizedAccessException();
   var ids=state.Pages.Select(p=>p.Source).Where(i=>i>=0).Distinct().ToList();
   var snapshot=new Snapshot(ids.Select(i=>Sources[i].Data).ToArray(),ids.Select(i=>Sources[i].Protected).ToArray(),state.Pages.Select(p=>p with {Source=ids.IndexOf(p.Source)}).ToArray(),state.At);
   var data=JsonSerializer.SerializeToUtf8Bytes(snapshot);
   try{return Project(data,password,true);}finally{CryptographicOperations.ZeroMemory(data);}
 }
 public State Restore(byte[] bytes,string password){
   var data=Project(bytes,password,false);
   try{
    var snap=JsonSerializer.Deserialize<Snapshot>(data)??throw new InvalidDataException();
    for(int i=0;i<snap.Pdf.Length;i++){var s=Source.Load(snap.Pdf[i]);s.Protected=snap.Locked[i];Sources.Add(s);}
    if(snap.At<0||snap.At>=snap.Pages.Length||snap.Pages.Any(p=>p.W<1||p.H<1||p.W>30000||p.H>30000||p.Source< -1||p.Source>=Sources.Count||p.Index<0||p.Source>=0&&p.Index>=Sources[p.Source].PDF.Count||p.Turn<0||p.Turn>3||p.Items.Any(m=>m.Box.W<=0||m.Box.H<=0||m.Size<=0||m.Size>500)))throw new InvalidDataException();
    return new State(snap.Pages,snap.At);
   }finally{CryptographicOperations.ZeroMemory(data);}
 }
}
