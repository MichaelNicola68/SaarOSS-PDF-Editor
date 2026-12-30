using System.Security.Cryptography;
using System.Text;
using PdfSharp.Pdf.IO;
using static Saar.Lang;
namespace Saar;
static class Checks {
 public static async Task<byte[]> Sample(){
  using var en=new Engine();
  Page Sheet(int n){
   var p=Page.Blank();
   void Text(string s,double x,double y,double size,string color="#112944")=>p=p.Plus(new(Tool.Text,new(x,y,550-x,size*1.6),s,size,color));
   Text("SaarOSS   /   PDF Editor",44,42,14,"#007C76");Text($"0{n}   /   02",482,42,12);
   Text(n==1?T("Projektübersicht","Project overview"):T("Freigabe","Approval"),44,112,32);
   Text(T("Dein Beispieldokument für Linux Mint","Your Linux Mint sample document"),44,166,15);
   p=p.Plus(new(Tool.Box,new(44,225,506,105),Color:"#008779"));
   Text(n==1?T("Kontakt","Contact"):T("Status","Status"),60,240,13,"#007C76");
   Text(n==1?"anna@example.org":T("In Bearbeitung","In progress"),60,274,20);
   Text(T("Zum Ausprobieren","Try it yourself"),44,400,21);
   Text(T("1     Ersetze den Titel mit dem Werkzeug „Ersetzen“.","1     Change the title with the Replace tool."),44,456,14);
   Text(T("2     Schwärze vertrauliche Angaben mit etwas Rand.","2     Redact sensitive details with a margin."),44,500,14);
   Text(T("3     Vergleiche beide Ansichten im Doppelblick.","3     Compare both views using the slider."),44,544,14);
   Text(T("4     Exportiere die PDF mit einem Passwort.","4     Export the PDF with a password."),44,588,14);
   Text("saaross.de",44,773,12,"#007C76");return p;
  }
  return await en.Export([Sheet(1),Sheet(2)],false,"");
 }
 public static async Task Run(){
  void Ok(bool ok,string t){if(!ok)throw new Exception(t);Console.WriteLine("OK  "+t);}
  EN=false;var bytes=await Sample();var hash=SHA256.HashData(bytes);using var engine=new Engine();var pp=engine.Add(bytes);
  Ok(pp.Length==2,"PDF lesen / Poppler");
  Ok(engine.Sources[0].PDF.Text(0).Contains("anna@example.org"),"Textsuche");
  using var rendered=engine.Render(pp[0],1.2);Ok(rendered.Width>700,"Seitendarstellung mit Cairo und Skia");
  var mask=pp[0].Plus(new(Tool.Mask,new(50,267,330,46)));
  var pass="Test-"+Guid.NewGuid().ToString("N");var secure=await engine.Export([mask,pp[1]],false,pass);
  Ok(secure.AsSpan().IndexOf("/AESV3"u8)>0,"AES-256 / PDF");
  foreach(string pw in new[]{"","wrong"}){
   bool blocked=false;try{using var probe=Source.Load(secure,pw);}catch(PdfReaderException){blocked=true;}
   Ok(blocked,pw==""?"Ohne Passwort gesperrt":"Falsches Passwort abgelehnt");
  }
  using var loaded=Source.Load(secure,pass);Ok(loaded.Protected&&loaded.PDF.Count==2,"Mit Passwort erneut geöffnet");
  Ok(!loaded.PDF.Text(0).Contains("anna@")&&loaded.PDF.Text(1).Trim().Length==0,"Schwärzung ohne ursprüngliche Textebene");
  bool caught=false;
  try{Engine.Check(secure,pass,[pp[0].Plus(new(Tool.Mask,new(60,40,90,30))),pp[1]]);}catch(InvalidDataException){caught=true;}
  Ok(caught,"Fehlende Schwärzung erkannt");
  var p=pp[1].Plus(new(Tool.Replace,new(42,107,360,56),"Neu",18)).Plus(new(Tool.Ink,new(10,10,40,50),Line:[new(10,10),new(50,60)]));
  var project=engine.Backup(new([p,mask],0),pass);
  using var second=new Engine();var restore=second.Restore(project,pass);
  Ok(restore.Current.Items[0].Text=="Neu"&&restore.Current.Items[1].Line![1].Y==60,"Passwortgeschützte Projektwiederherstellung");
  project[^1]^=64;caught=false;
  try{second.Restore(project,pass);}catch(CryptographicException){caught=true;}
  Ok(caught,"Beschädigte Sicherung erkannt");
  var rotated=await engine.Export([p.Rotate(),pp[0],pp[0],Page.Blank()],false,"");
  using var r=new Poppler(rotated);var (w,h)=r.Size(0);
  Ok(r.Count==4&&w>h&&r.Text(1).Contains("anna@"),"Drehung, Textwechsel, Duplizieren und Einfügen");
  Ok(hash.SequenceEqual(SHA256.HashData(bytes)),"Original unverändert");
  var f=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".pdf");
  try{
   Engine.WriteNew(f,secure);bool blocked=false;
   try{Engine.WriteNew(f,bytes);}catch(IOException){blocked=true;}
   Ok(blocked&&File.ReadAllBytes(f).SequenceEqual(secure),"SHA-256 und Überschreibschutz");
  }finally{if(File.Exists(f))File.Delete(f);}
 }
}
