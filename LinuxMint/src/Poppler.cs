using System.Runtime.InteropServices;
using SkiaSharp;
using static Saar.Lang;
namespace Saar;
sealed class Poppler:IDisposable {
 const string P="libpoppler-glib.so.8",G="libglib-2.0.so.0",O="libgobject-2.0.so.0",C="libcairo.so.2";
 [DllImport(G)] static extern nint g_bytes_new(byte[] data,nuint size);
 [DllImport(G)] static extern void g_bytes_unref(nint bytes);
 [DllImport(G)] static extern void g_error_free(nint error);
 [DllImport(G)] static extern void g_free(nint str);
 [DllImport(O)] static extern void g_object_unref(nint obj);
 [DllImport(P)] static extern nint poppler_document_new_from_bytes(nint bytes,[MarshalAs(UnmanagedType.LPUTF8Str)]string? password,out nint error);
 [DllImport(P)] static extern int poppler_document_get_n_pages(nint document);
 [DllImport(P)] static extern nint poppler_document_get_page(nint doc,int page);
 [DllImport(P)] static extern void poppler_page_get_size(nint page,out double w,out double h);
 [DllImport(P)] static extern nint poppler_page_get_text(nint page);
 [DllImport(P)] static extern void poppler_page_render(nint page,nint context);
 [DllImport(C)] static extern nint cairo_image_surface_create_for_data(nint data,int format,int w,int h,int stride);
 [DllImport(C)] static extern nint cairo_create(nint surface);
 [DllImport(C)] static extern void cairo_scale(nint cr,double x,double y);
 [DllImport(C)] static extern int cairo_status(nint cr);
 [DllImport(C)] static extern void cairo_surface_flush(nint surface);
 [DllImport(C)] static extern void cairo_surface_destroy(nint surface);
 [DllImport(C)] static extern void cairo_destroy(nint context);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern nint LoadLibraryExW(string file,nint reserved,uint flags);
 static Poppler(){
   if(OperatingSystem.IsWindows())NativeLibrary.SetDllImportResolver(typeof(Poppler).Assembly,(name,_,_)=>{
    string? f=name switch{P=>"libpoppler-glib-8.dll",G=>"libglib-2.0-0.dll",O=>"libgobject-2.0-0.dll",C=>"libcairo-2.dll",_=>null};
    return f==null?0:LoadLibraryExW(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Inkscape","bin",f),0,0x1100);
   });
 }
 nint doc;
 public int Count {get;}
 public Poppler(byte[] pdf,string? pwd=null){
   nint bytes=g_bytes_new(pdf,(nuint)pdf.Length);
   try{doc=poppler_document_new_from_bytes(bytes,pwd,out var error);
     if(error!=0)g_error_free(error);
     if(doc==0)throw new InvalidDataException(T("PDF nicht lesbar oder Passwort falsch.","PDF unreadable or wrong password."));
     Count=poppler_document_get_n_pages(doc);
   }finally{g_bytes_unref(bytes);}
 }
 nint At(int i){
   if(doc==0||i<0||i>=Count)throw new InvalidDataException();
   var page=poppler_document_get_page(doc,i);if(page==0)throw new InvalidDataException();return page;
 }
 public (double w,double h) Size(int i){
   var p=At(i);try{poppler_page_get_size(p,out var w,out var h);return(w,h);}finally{g_object_unref(p);}
 }
 public string Text(int i){
   var page=At(i);try{var s=poppler_page_get_text(page);try{return Marshal.PtrToStringUTF8(s)??"";}finally{g_free(s);}}finally{g_object_unref(page);}
 }
 public SKBitmap Render(int i,double zoom){
   var (w,h)=Size(i);
   if(w<1||h<1||w>30000||h>30000||!double.IsFinite(w+h))throw new InvalidDataException();
   var bmp=Drawing.Canvas(w,h,zoom);bmp.Erase(SKColors.White);
   var p=At(i);var surface=cairo_image_surface_create_for_data(bmp.GetPixels(),0,bmp.Width,bmp.Height,bmp.RowBytes);
   var cr=cairo_create(surface);
   try{
    cairo_scale(cr,bmp.Width/w,bmp.Height/h);poppler_page_render(p,cr);cairo_surface_flush(surface);
    if(cairo_status(cr)!=0)throw new InvalidDataException(T("PDF konnte nicht dargestellt werden.","Could not render PDF."));
    bmp.NotifyPixelsChanged();return bmp;
   }catch{bmp.Dispose();throw;}finally{cairo_destroy(cr);cairo_surface_destroy(surface);g_object_unref(p);GC.KeepAlive(bmp);}
 }
 public void Dispose(){if(doc!=0){g_object_unref(doc);doc=0;}GC.SuppressFinalize(this);}
 ~Poppler(){Dispose();}
}
