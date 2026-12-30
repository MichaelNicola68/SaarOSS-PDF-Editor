using System.Diagnostics;
using System.Text.RegularExpressions;
using SkiaSharp;
using Avalonia.Input.Platform;
using static Saar.Drawing;
namespace Saar;
static class Devices{
 public static async Task<byte[]> Run(string file,string[] args,byte[]? input,CancellationToken cancel,int seconds=100){
   var info=new ProcessStartInfo("/usr/bin/"+file){UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
   if(file=="scanimage")info.Environment["LC_ALL"]="C";foreach(var a in args)info.ArgumentList.Add(a);
   if(!File.Exists(info.FileName))throw new IOException(T("Bitte nachinstallieren – ","Please install – ")+(file switch{"tesseract"=>"tesseract-ocr","scanimage"=>"sane-utils",_=>"cups-client"}));
   using var proc=Process.Start(info)??throw new IOException(file);
   using var cts=CancellationTokenSource.CreateLinkedTokenSource(cancel);cts.CancelAfter(TimeSpan.FromSeconds(seconds));
   using var kill=cts.Token.Register(()=>{try{proc.Kill(true);}catch{}});
   using var stream=new MemoryStream();
   var output=proc.StandardOutput.BaseStream.CopyToAsync(stream,cts.Token);
   var error=proc.StandardError.ReadToEndAsync(cts.Token);
   try{
    if(input!=null)await proc.StandardInput.BaseStream.WriteAsync(input,cts.Token);
    proc.StandardInput.Close();
    await Task.WhenAll(output,proc.WaitForExitAsync(cts.Token),error);
    if(proc.ExitCode!=0)throw new IOException(file+" · "+error.Result.Trim()[..Math.Min(360,error.Result.Trim().Length)]);
    if(file=="scanimage"&&args.Contains("--all-options"))stream.Write(Encoding.UTF8.GetBytes("\n"+error.Result));
    return stream.ToArray();
   }catch{try{if(!proc.HasExited)proc.Kill(true);}catch{}throw;}
 }
 public static string[] Lines(byte[] data)=>Encoding.UTF8.GetString(data).Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
 public static Page[] Range(State s,int mode,int first,int last){
   if(mode==0)return s.Pages;if(mode==1)return [s.Current];
   if(first<1||last>s.Pages.Length||first>last)throw new InvalidDataException(T("Ungültiger Seitenbereich.","Invalid page range."));
   return s.Pages[(first-1)..last];
 }
 public static async Task<byte[]> FromImages(List<byte[]> batch,CancellationToken cancel=default,IProgress<int>? progress=null){
   using var en=new Engine();var pp=new List<Page>();
   foreach(var raw in batch){cancel.ThrowIfCancellationRequested();
    using var img=Decode(raw);
    var p=Page.Blank();if(img.Width>img.Height)p=p with {W=p.H,H=p.W};
    var k=Math.Min(p.W/img.Width,p.H/img.Height);double w=img.Width*k,h=img.Height*k;
    pp.Add(p.Plus(new(Tool.Picture,new((p.W-w)/2,(p.H-h)/2,w,h),Image:raw)));
   }
   return await en.Export(pp.ToArray(),true,"",i=>progress?.Report(i),cancel);
 }
 public record Hit(string Text,Area? Bounds){public override string ToString()=>Text;}
 public static Hit[] Parse(string tsv,double sx,double sy){
   var result=new List<Hit>();
   foreach(var line in tsv.Split('\n').Select(l=>l.Split('\t',12)).Where(a=>a.Length==12&&a[0]=="5"&&!string.IsNullOrWhiteSpace(a[11])).GroupBy(a=>string.Join("-",a[1..5]))){
     double minX=line.Min(a=>int.Parse(a[6]))*sx,minY=line.Min(a=>int.Parse(a[7]))*sy;
     double maxX=line.Max(a=>int.Parse(a[6])+int.Parse(a[8]))*sx,maxY=line.Max(a=>int.Parse(a[7])+int.Parse(a[9]))*sy;
     result.Add(new(string.Join(" ",line.Select(a=>a[11].Trim())),new(Math.Max(0,minX-2),Math.Max(0,minY-2),maxX-minX+4,maxY-minY+4)));
   }
   return result.ToArray();
 }
}
partial class Editor{
 async Task<List<byte[]>> Images(bool multi,Window? owner=null){
   var files=await (owner??this).StorageProvider.OpenFilePickerAsync(new(){Title=T("Bilder öffnen","Load images"),AllowMultiple=multi,FileTypeFilter=[new FilePickerFileType("PNG, JPEG, BMP, WebP"){Patterns=["*.png","*.jpg","*.jpeg","*.bmp","*.webp","*.PNG","*.JPG","*.JPEG"]}]});
   var result=new List<byte[]>();long bytes=0;
   foreach(var f in files){
     var path=f.TryGetLocalPath()??throw new IOException();bytes+=new FileInfo(path).Length;
     if(bytes>120_000_000)throw new IOException(T("Bilder bis insgesamt 120 MB wählen.","Choose up to 120 MB of images."));
     result.Add(await File.ReadAllBytesAsync(path));
   }
   return result;
 }
 async Task Print(){
   Begin(T("Drucker suchen …","Finding printers …"));string[] printers;
   try{printers=Devices.Lines(await Devices.Run("lpstat",["-e"],null,cancel!.Token,20));}finally{End();}
   if(printers.Length==0){await Info(T("Keine Drucker gefunden. Bitte unter Linux Mint einen Drucker einrichten.","No printers found. Set up a printer in Linux Mint."));return;}
   var w=Dialog(T("Drucken","Print"),out var box);
   box.Children.Add(Text(T("Drucker","Printer"),14,Dark,true));
   var printer=new ComboBox{HorizontalAlignment=HorizontalAlignment.Stretch,ItemsSource=printers,SelectedIndex=0};box.Children.Add(printer);
   var choice=new ComboBox{HorizontalAlignment=HorizontalAlignment.Stretch,ItemsSource=new[]{T("Alle Seiten","All pages"),T("Aktuelle Seite","Current page"),T("Seitenbereich","Page range")},SelectedIndex=0};box.Children.Add(choice);
   NumericUpDown N(int val,int max)=>new(){Minimum=1,Maximum=max,Value=val,Width=110,FormatString="0",Increment=1};
   var first=N(1,state.Pages.Length);var last=N(state.Pages.Length,state.Pages.Length);var copies=N(1,99);
   var range=Row();range.Children.Add(Text(T("Von","From")));range.Children.Add(first);range.Children.Add(Text(T("bis","to")));range.Children.Add(last);box.Children.Add(range);
   range.IsVisible=false;choice.SelectionChanged+=(_,_)=>range.IsVisible=choice.SelectedIndex==2;
   var n=Row();n.Children.Add(Text(T("Exemplare","Copies")));n.Children.Add(copies);box.Children.Add(n);
   box.Children.Add(Text(T("Die bearbeiteten Seiten werden als unverschlüsselter Bilddruck an CUPS und den gewählten Drucker gesendet.","Edited pages are sent unencrypted as images to CUPS and the selected printer."),13));
   Buttons(w,box,T("Drucken","Print"),()=>printer.SelectedIndex>=0&&copies.Value.HasValue&&first.Value.HasValue&&last.Value.HasValue).IsDefault=false;
   if(!await w.ShowDialog<bool>(this))return;
   var pages=Devices.Range(state,choice.SelectedIndex,(int)first.Value!.Value,(int)last.Value!.Value);
   var cmd=new[]{"-d",printers[printer.SelectedIndex],"-n",((int)copies.Value!.Value).ToString(),"-t","SaarOSS PDF Editor","-o","fit-to-page","-"};
   Begin(T("Druck wird vorbereitet …","Preparing print job …"));
   try{
     var token=cancel!.Token;var data=await Task.Run(()=>engine.Export(pages,true,"",cancel:token),token);
     token.ThrowIfCancellationRequested();Status(T("Druckauftrag wird übergeben …","Submitting print job …"));
     await Devices.Run("lp",cmd,data,CancellationToken.None);
   }finally{End();}
   Status(T("Druckauftrag an CUPS übergeben.","Print job submitted to CUPS."));
 }
 async Task Search(){
  var p=Current;Devices.Hit[] native=p.Source>=0&&p.Items.Length==0?engine.Sources[p.Source].PDF.Text(p.Index).Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries).Select(t=>new Devices.Hit(t,null)).ToArray():[];
  var w=Dialog(T("Text auf dieser Seite","Text on this page"),out var box,645);
  var query=new TextBox{PlaceholderText=T("Suchbegriff eingeben","Type search term")};box.Children.Add(query);
  var info=Text(T("PDF-Text durchsuchen oder für Bearbeitungen OCR starten. Erkannte Zeilen vor der Weitergabe prüfen.","Search PDF text or run OCR to edit. Verify detected lines before sharing."),13);box.Children.Add(info);
  var filter=new CheckBox{Content=T("Nur mögliche Kontaktdaten und Nummern","Possible contact details and numbers only")};box.Children.Add(filter);
  var list=new ListBox{Height=204,SelectionMode=SelectionMode.Multiple|SelectionMode.Toggle};box.Children.Add(list);
  var hits=native;int act=0;void Filter()=>list.ItemsSource=hits.Where(l=>l.Text.Contains(query.Text??"",StringComparison.CurrentCultureIgnoreCase)&&(filter.IsChecked!=true||Regex.IsMatch(l.Text,@"@|\d[\d \-./]{5,}\d"))).ToList();
  query.TextChanged+=(_,_)=>Filter();filter.IsCheckedChanged+=(_,_)=>Filter();Filter();
  var row=Row();box.Children.Add(row);
  Button change=null!,mark=null!,redact=null!,ocr=null!;
  using var abort=new CancellationTokenSource();w.Closed+=(_,_)=>abort.Cancel();
  ocr=Btn(row,"search",T("OCR starten","Run OCR"),T("Lokal mit Tesseract erkennen","Recognize locally with Tesseract"),async()=>{
    ocr.IsEnabled=false;info.Text=T("Texterkennung läuft …","Recognizing text …");
    try{
     using var bmp=engine.Render(p,3);
     var output=await Devices.Run("tesseract",["stdin","stdout","-l",EN?"eng+deu":"deu+eng","tsv"],Png(bmp),abort.Token);
     hits=Devices.Parse(Encoding.UTF8.GetString(output),p.Width/bmp.Width,p.Height/bmp.Height);
     Filter();info.Text=T($"{hits.Length} Zeilen erkannt. Auswahl und Grenzen prüfen.",$"{hits.Length} lines found. Verify selection and bounds.");
    }catch(Exception e){info.Text=e.Message;}finally{ocr.IsEnabled=true;}
  });
  Btn(row,"copy",T("Kopieren","Copy"),T("Auswahl in die Zwischenablage","Copy selection to clipboard"),async()=>{
   if(list.SelectedItems!.Count>0&&w.Clipboard!=null)await w.Clipboard.SetTextAsync(string.Join(Environment.NewLine,list.SelectedItems.Cast<Devices.Hit>().Select(x=>x.Text)));
  });
  change=B(row,"",T("Ersetzen","Replace"),Tip(Tool.Replace),()=>{act=1;w.Close(true);});
  mark=B(row,"",T("Markieren","Highlight"),Tip(Tool.Marker),()=>{act=2;w.Close(true);});
  redact=B(row,"",T("Schwärzen","Redact"),Tip(Tool.Mask),()=>{act=3;w.Close(true);},0,true);
  change.IsEnabled=mark.IsEnabled=redact.IsEnabled=false;
  list.SelectionChanged+=(_,_)=>{var a=list.SelectedItems!;mark.IsEnabled=redact.IsEnabled=a.Count>0&&a.Cast<Devices.Hit>().All(x=>x.Bounds!=null);change.IsEnabled=mark.IsEnabled&&a.Count==1;};
  if(hits.Length==0)info.Text=T("Für diese Seite bitte OCR starten. Die Erkennung kann Angaben übersehen.","Run OCR on this page. Recognition may miss sensitive content.");
  if(!await w.ShowDialog<bool>(this))return;
  var chosen=list.SelectedItems!.Cast<Devices.Hit>().ToArray();
  if(act==1){var t=await Prompt(NameOf(Tool.Replace),chosen[0].Text);if(t!=null)Add(new(Tool.Replace,chosen[0].Bounds!.Value,t,size,color));}
  else{foreach(var h in chosen)p=p.Plus(new(act==2?Tool.Marker:Tool.Mask,h.Bounds!.Value));Change(state.With(p));}
 }
}

