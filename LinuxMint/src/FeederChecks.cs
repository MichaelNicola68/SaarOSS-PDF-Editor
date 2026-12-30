using SkiaSharp;
namespace Saar;
partial class Editor{
 const string ExampleSources="  --source Flatbed|ADF Front|ADF Duplex [Flatbed]\n  --mode Color|Gray [Gray]";
 internal static async Task TestFeeder(){
  EN=false;
  static void Expect(bool valid,string label){if(!valid)throw new Exception(label);Console.WriteLine("OK  "+label);}
  var sources=Feeder.Parse(ExampleSources);
  var args=Feeder.Args("airscan:e0:Test 01",sources[2],300,40);
  Expect(sources.Length==3&&sources[1].Batch&&!sources[1].Duplex&&sources[2].Duplex&&args.Contains("--source=ADF Duplex")&&args.Contains("--batch-count=40")&&args.Contains("--batch=saaross-%04d.png")&&!args.Contains("--batch-double"),"ADF Front und Duplex mit Seitenlimit und unverändertem Treibernamen");
  var bed=Feeder.Parse(" --source Flatbed [Flatbed]").Single();
  Expect(!bed.Batch&&!Feeder.Args("test",bed,150,1).Any(x=>x.StartsWith("--batch")),"Flachbett bleibt im Einzelmodus");
  var toggles=Feeder.Parse(" --source Flatbed|Automatic Document Feeder [Flatbed]\n --duplex[=(yes|no)] [inactive]");
  Expect(toggles[1].Options().SequenceEqual(new[]{"--source=Automatic Document Feeder","--duplex=no"})&&toggles[2].Options().Last()=="--duplex=yes","Separate Duplexoption mit mehrteiligem Quellennamen");
  Expect(Feeder.Parse(" --adf[=(yes|no)] [no]")[1].Options().Single()=="--adf=yes"&&Feeder.Parse("")[1].Manual&&!Feeder.Parse("")[0].Batch,"ADF-Schalter und ausdrücklich gewählter Gerätestandard");
  bool refused=false;try{Feeder.Args("test",sources[1],200,201);}catch(ArgumentException){refused=true;}
  Expect(refused,"Seitenlimit über 200 abgelehnt");
  refused=false;try{Feeder.Args("test",sources[2],200,3);}catch(ArgumentException){refused=true;}
  Expect(refused,"Ungerades Duplexlimit vor dem Start abgelehnt");
  using var im=new SKBitmap(55,40);im.Erase(SKColors.Red);var front=Drawing.Png(im);im.Erase(SKColors.Blue);var back=Drawing.Png(im);
  Expect(Feeder.Complete(front)&&!Feeder.Complete(back[..^12]),"PNG vollständig decodiert, fehlendes Ende erkannt");
  var pages=new List<byte[]>();var dir=Directory.CreateTempSubdirectory("saaross-test-");
  string FileName(int i)=>Feeder.FileAt(dir.FullName,i);
  try{
   var res=await Feeder.Collect(dir.FullName,50,0,pages.Add,t=>Task.FromResult((7,"Document feeder out of documents")),default);
   Expect(pages.Count==0&&res.Contains("Einzug leer"),"Leerer Einzug ohne leere PDF");
   res=await Feeder.Collect(dir.FullName,50,0,pages.Add,async t=>{
    await File.WriteAllBytesAsync(FileName(2),back,t);await Task.Delay(180,t);
    await File.WriteAllBytesAsync(FileName(1),front,t);return (7,"Document feeder out of documents");
   },default);
   Expect(pages.Count==2&&pages[0].SequenceEqual(front)&&pages[1].SequenceEqual(back)&&res.Contains("fertig")&&!Directory.EnumerateFiles(dir.FullName).Any(),"Einzugsreihenfolge und Ende nach zwei vollständigen Seiten");
   pages.Clear();
   res=await Feeder.Collect(dir.FullName,50,0,pages.Add,async t=>{
    await File.WriteAllBytesAsync(FileName(1),front,t);await File.WriteAllBytesAsync(FileName(2)+".part",back[..^12],t);return (6,"Document feeder jammed");
   },default);
   Expect(pages.Count==1&&pages[0].SequenceEqual(front)&&res.Contains("Papierstau"),"Papierstau behält fertige Seite und verwirft Teilübertragung");
   pages.Clear();using var cts=new CancellationTokenSource();
   res=await Feeder.Collect(dir.FullName,50,0,pages.Add,async t=>{
    await File.WriteAllBytesAsync(FileName(1),back,t);cts.Cancel();return (137,"");
   },cts.Token);
   Expect(pages.Count==1&&pages[0].SequenceEqual(back)&&res.Contains("gestoppt"),"Stopp übernimmt letzte vollständige Seite");
   res=await Feeder.Collect(dir.FullName,1,0,pages.Add,async t=>{
    await File.WriteAllBytesAsync(FileName(1),front,t);return (0,"");
   },default);
   Expect(pages.Count==2&&pages[1].SequenceEqual(front)&&res.Contains("Seitenlimit"),"Weiterer Stapel wird angehängt und Limit gemeldet");
   res=await Feeder.Collect(dir.FullName,50,0,pages.Add,async t=>{
    await File.WriteAllBytesAsync(FileName(1),back[..^12],t);return (0,"");
   },default);
   Expect(pages.Count==2&&res.Contains("unvollständig"),"Unvollständige Bilddatei nicht importiert");
   using var en=new Engine();var pp=en.Add(await Devices.FromImages(pages));
   using var first=en.Render(pp[0],.25);using var second=en.Render(pp[1],.25);
   var x=first.Width/2;var y=first.Height/2;
   Expect(first.GetPixel(x,y).Blue>240&&second.GetPixel(x,y).Red>240,"Reihenfolge der gescannten Testbilder im gerenderten PDF kontrolliert");
   EN=true;
   Expect(Feeder.Result(6,"",1,50,false,false,false,false).Contains("jam")&&sources[2].ToString().Contains("double-sided"),"Englische Status- und Duplexanzeige");
   EN=false;
   Expect(pp.Length==2,"Stapel nach Stopp und Fortsetzung als zweiseitige PDF geöffnet");
  }finally{dir.Delete(true);}
 }
}
