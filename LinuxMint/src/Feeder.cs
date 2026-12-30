using System.Diagnostics;
using System.Text.RegularExpressions;
using SkiaSharp;
namespace Saar;

// SANE source names belong to the backend. Keep the original value separate
// from the text displayed to the user and pass it as one process argument.
record FeedSource(string? Raw,bool Batch,bool Duplex=false,string? Switch=null,bool? Both=null,bool Manual=false){
 public override string ToString(){
   if(Manual)return T("Einzug (ADF) · Gerät voreingestellt","Feeder (ADF) · device preset");
   if(!Batch)return Raw==null?T("Einzelblatt · Gerätestandard","Single sheet · device default"):
     Raw.Contains("Flatbed",StringComparison.OrdinalIgnoreCase)?T("Flachbett","Flatbed"):Raw;
   string label=Duplex?T("Einzug (ADF) · beidseitig","Feeder (ADF) · double-sided"):
     T("Einzug (ADF) · einseitig","Feeder (ADF) · single-sided");
   if(Raw==null||Raw is "ADF" or "ADF Front" or "ADF Duplex" or "Automatic Document Feeder")return label;
   return label+"  ·  "+Raw;
 }
 public string[] Options(){
   var list=new List<string>();
   if(Raw!=null)list.Add("--source="+Raw);
   if(Switch!=null)list.Add("--"+Switch+"=yes");
   if(Both.HasValue)list.Add("--duplex="+(Both.Value?"yes":"no"));
   return list.ToArray();
 }
}
static class Feeder{
 public const long MaxBytes=140_000_000;
 const string Pattern="saaross-%04d.png";
 public static FeedSource[] Parse(string help){
   var options=new List<FeedSource>();
   var source=Regex.Match(help,@"(?im)^[ \t]*--source(?:[ \t]+|=)([^\r\n]+)");
   var flag=Regex.Match(help,@"(?im)^[ \t]*--(adf|use-adf|feeder)\[=\(yes\|no\)\](?![^\r\n]*\[inactive\])");
   bool duplex=Regex.IsMatch(help,@"(?im)^[ \t]*--duplex\[=\(yes\|no\)\]");
   if(source.Success&&!source.Value.Contains("[inactive]",StringComparison.OrdinalIgnoreCase)){
     var names=Regex.Replace(source.Groups[1].Value,@"\s*\[[^\]]*\]\s*$","").Trim();
     foreach(var n in names.Split('|',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).Distinct()){
       if(n.Length>180||n.Contains('[')||n.Contains('<')||n.Equals("string",StringComparison.OrdinalIgnoreCase))continue;
       bool both=Regex.IsMatch(n,@"duplex|two.sided|double.sided|both sides",RegexOptions.IgnoreCase);
       bool feeder=both||Regex.IsMatch(n,@"adf|feeder|einzug|sheet.?fed",RegexOptions.IgnoreCase);
       bool bed=Regex.IsMatch(n,@"flat.?bed|platen|flachbett|glass|transparency|film",RegexOptions.IgnoreCase);
       if(names.Contains('|')||feeder||bed)options.Add(new(n,feeder,both));
     }
   }
   if(options.Count==0)options.Add(new(null,false));
   if(!options.Any(o=>o.Batch)){
     if(flag.Success)options.Add(new(null,true,Switch:flag.Groups[1].Value));
     else if(!source.Success||options[0].Raw==null)options.Add(new(null,true,Manual:true));
   }
   if(duplex&&options.Any(o=>o.Batch&&!o.Manual)&&!options.Any(o=>o.Duplex)){
     var simplex=options.First(o=>o.Batch);
     var i=options.IndexOf(simplex);
     options[i]=simplex with{Both=false};
     options.Insert(i+1,simplex with{Both=true,Duplex=true,Manual=false});
   }
   return options.OrderBy(o=>o.Batch?1:0).ToArray();
 }
 public static string[] Args(string device,FeedSource source,int dpi,int limit){
   if(string.IsNullOrWhiteSpace(device)||dpi is not (150 or 200 or 300)||limit is <1 or >200)throw new ArgumentException();
   if(source.Duplex&&limit%2!=0)throw new ArgumentException(T("Für Duplex bitte eine gerade Seitenzahl wählen.","Choose an even page limit for duplex."));
   var args=new List<string>{"--device-name="+device,"--format=png"};
   if(source.Batch){args.Add("--batch="+Pattern);args.Add("--batch-start=1");args.Add("--batch-count="+limit);}
   args.AddRange(source.Options());args.Add("--resolution");args.Add(dpi.ToString(System.Globalization.CultureInfo.InvariantCulture));return args.ToArray();
 }
 public static string FileAt(string dir,int index)=>Path.Combine(dir,"saaross-"+index.ToString("D4",System.Globalization.CultureInfo.InvariantCulture)+".png");
 public static async Task<string> Probe(string device,CancellationToken cancel){
   var result=await Devices.Run("scanimage",["--device-name="+device,"--all-options"],null,cancel,35);
   return Encoding.UTF8.GetString(result);
 }
 public static string Result(int exit,string stderr,int count,int limit,bool canceled,bool timeout,bool full,bool broken){
   var msg=stderr.Trim();
   if(broken)return T("Eine Seite war unvollständig. Bitte ab dieser Seite neu scannen.","A page was incomplete. Rescan from that page.");
   if(full)return T("Speichergrenze erreicht. Vor dem Fortsetzen die übernommenen Seiten prüfen.","Size limit reached. Check the pages received before continuing.");
   if(canceled)return T("Scan gestoppt. Übernommene Seiten bleiben erhalten.","Scan stopped. Captured pages are kept.");
   if(timeout)return T("Zeitüberschreitung. Gerät und letzte Seite prüfen.","Timed out. Check the device and the last page.");
   if(exit==6||msg.Contains("jammed",StringComparison.OrdinalIgnoreCase))return T("Papierstau. Letzte Seite prüfen und nach Behebung erneut starten.","Paper jam. Check the last page and restart after clearing the jam.");
   if(exit==8||msg.Contains("cover is open",StringComparison.OrdinalIgnoreCase))return T("Die Scannerabdeckung ist offen.","The scanner cover is open.");
   if(exit==3)return T("Scanner belegt. Bitte später erneut versuchen.","Scanner busy. Try again later.");
   if(exit==7||msg.Contains("out of documents",StringComparison.OrdinalIgnoreCase)||msg.Contains("no documents",StringComparison.OrdinalIgnoreCase))
    return count==0?T("Einzug leer. Bitte Papier einlegen.","Feeder empty. Please load paper."):T("Stapel fertig. Einzug leer.","Batch finished. Feeder empty.");
   if(exit!=0)return T("Scan unterbrochen. ","Scan interrupted. ")+(msg.Length==0?"SANE "+exit:msg[^Math.Min(230,msg.Length)..]);
   if(count==0)return T("Keine Seiten erhalten. Papier und Quelle prüfen.","No pages received. Check paper and source.");
   return count>=limit?T("Seitenlimit erreicht. Restlichen Stapel bei Bedarf erneut starten.","Page limit reached. Start another batch if needed."):T("Stapel fertig.","Batch finished.");
 }
 public static bool Complete(byte[] data){
   if(data.Length<45||!data.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})||
      !data.AsSpan(data.Length-12).SequenceEqual(new byte[]{0,0,0,0,73,69,78,68,174,66,96,130}))return false;
   using var stream=new SKMemoryStream(data);using var codec=SKCodec.Create(stream);
   if(codec==null||(long)codec.Info.Width*codec.Info.Height>52_000_000)return false;
   using var image=new SKBitmap(codec.Info.Width,codec.Info.Height,SKColorType.Bgra8888,SKAlphaType.Premul);return codec.GetPixels(image.Info,image.GetPixels())==SKCodecResult.Success;
 }
 // Only final PNG names are imported. scanimage can leave a .part after an
 // interrupted transfer. Never add a later page before its predecessor.
 internal static async Task<string> Collect(string folder,int limit,long used,Action<byte[]> add,
    Func<CancellationToken,Task<(int code,string error)>> start,CancellationToken cancel){
   using var stop=CancellationTokenSource.CreateLinkedTokenSource(cancel);
   int n=0;bool full=false,broken=false,timeout=false;
   var clock=Stopwatch.StartNew();
   var running=start(stop.Token);
   try{
    while(true){
     bool finished=running.IsCompleted;
     while(n<limit){
      string file=FileAt(folder,n+1);
      if(!File.Exists(file))break;
      byte[]? data=null;
      try{
        var info=new FileInfo(file);
        if(info.LinkTarget!=null||info.Length>MaxBytes){full=true;stop.Cancel();break;}
        data=await File.ReadAllBytesAsync(file);
      }catch(IOException) when(!finished){break;}
      if(!await Task.Run(()=>Complete(data))){if(finished)broken=true;break;}
      n++;used+=data.Length;add(data);File.Delete(file);clock.Restart();
      if(used>=MaxBytes&&!full){full=true;stop.Cancel();}
     }
     if(finished)break;
     if(!timeout&&clock.Elapsed>TimeSpan.FromMinutes(4)){timeout=true;stop.Cancel();}
     await Task.WhenAny(running,Task.Delay(160));
    }
    var result=await running;
    if(n<limit&&File.Exists(FileAt(folder,n+1))&&!full)broken=true;
    if(Directory.EnumerateFiles(folder,"saaross-*.png").Any()&&!full)broken=true;
    return Result(result.code,result.error,n,limit,cancel.IsCancellationRequested,timeout,full,broken);
   }finally{
    if(!running.IsCompleted){stop.Cancel();try{await running;}catch{}}
   }
 }
 public static async Task<string> Scan(string[] args,int limit,long used,Action<byte[]> add,CancellationToken cancel){
   var dir=Directory.CreateTempSubdirectory("saaross-adf-");
   try{
    if(OperatingSystem.IsLinux())File.SetUnixFileMode(dir.FullName,UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute);
    return await Collect(dir.FullName,limit,used,add,async token=>{
     token.ThrowIfCancellationRequested();
     var info=new ProcessStartInfo("/usr/bin/scanimage"){WorkingDirectory=dir.FullName,UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
     info.Environment["LC_ALL"]="C";foreach(var a in args)info.ArgumentList.Add(a);
     using var process=Process.Start(info)??throw new IOException("scanimage");
     process.StandardInput.Close();
     using var registration=token.Register(()=>{try{if(!process.HasExited)process.Kill(true);}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}});
     var stderr=process.StandardError.ReadToEndAsync();
     var drain=process.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
     await Task.WhenAll(process.WaitForExitAsync(),stderr,drain);
     return (process.ExitCode,await stderr);
    },cancel);
   }finally{dir.Delete(true);}
 }
}

