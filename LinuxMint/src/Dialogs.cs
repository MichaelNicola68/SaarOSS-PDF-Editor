using PdfSharp.Pdf.IO;
using System.Security.Cryptography;
using static Saar.Engine;
using Path=System.IO.Path;
namespace Saar;
partial class Editor{
 async Task Safe(Func<Task> run){
  try{await run();}
  catch(OperationCanceledException){Status(T("Abgebrochen.","Canceled."));}
  catch(Exception e){
   string t=e switch{
    CryptographicException=>T("Falsches Projektpasswort oder beschädigte Sicherung.","Wrong project password or damaged backup."),
    PdfReaderException=>T("Bitte PDF und Passwort prüfen.","Check PDF and password."),
    DllNotFoundException=>T("Eine Systembibliothek fehlt. Bitte die Paketabhängigkeiten prüfen.","A system library is missing. Check package dependencies."),
    _=>e.Message};
   await Info(T("Vorgang fehlgeschlagen.\n","Operation failed.\n")+t);
  }
 }
 Window Dialog(string heading,out StackPanel box,int width=490){
   box=new(){Margin=new(22,18),Spacing=9};
   var w=new Window{Icon=Icon,WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=width,SizeToContent=SizeToContent.Height,MaxHeight=Math.Max(440,Math.Min(760,Bounds.Height-30)),CanResize=false,Title=heading+"   ·   SaarOSS",FontSize=14,Background=Brushes.White,Content=new ScrollViewer{Content=box},ShowInTaskbar=false};
   box.Children.Add(Text(heading,21,Dark,true));
   w.KeyDown+=(_,e)=>{if(e.Key==Key.Escape)w.Close(false);};return w;
 }
 Button Buttons(Window w,Panel box,string action,Func<bool>? check=null,bool only=false){
   var row=Row();row.Margin=new(0,8,0,0);row.HorizontalAlignment=HorizontalAlignment.Right;box.Children.Add(row);
   if(!only)B(row,"",T("Abbrechen","Cancel"),T("Fenster schließen","Close window"),()=>w.Close(false));
   var b=B(row,"",action,action,()=>{if(check==null||check())w.Close(true);},0,true);
   b.IsDefault=true;return b;
 }
 async Task Info(string t){var w=Dialog("SaarOSS PDF Editor",out var box);box.Children.Add(Text(t));Buttons(w,box,"OK",only:true);await w.ShowDialog<bool>(this);}
 async Task<bool> Ask(string t){var w=Dialog(T("Bitte bestätigen","Please confirm"),out var box);box.Children.Add(Text(t));Buttons(w,box,T("Bestätigen","Confirm")).IsDefault=false;return await w.ShowDialog<bool>(this);}
 async Task<bool> CanLeave(){
   if(!dirty)return true;
   var w=Dialog(T("Änderungen sichern?","Save your changes?"),out var box,510);
   box.Children.Add(Text(T("Das Original bleibt unverändert. Sichere ein Projekt, um später alle Objekte weiterzubearbeiten. Über „Abbrechen“ kommst du zum PDF-Export zurück.","Your original stays unchanged. Save a project to edit objects later. Cancel to return to PDF export.")));
   int choice=0;var row=Row();box.Children.Add(row);
   B(row,"",T("Abbrechen","Cancel"),T("Zurück zum Dokument","Return to document"),()=>w.Close(false));
   B(row,"",T("Verwerfen","Discard"),T("Änderungen verwerfen","Discard unsaved changes"),()=>{choice=1;w.Close(true);});
   B(row,"",T("Projekt sichern","Save project"),T("Verschlüsseltes Projekt","Encrypted project"),()=>{choice=2;w.Close(true);},0,true);
   await w.ShowDialog<bool>(this);if(choice==2){await Safe(Backup);return !dirty;}return choice==1;
 }
 async Task<string?> Prompt(string heading,string value){
   var w=Dialog(heading,out var box);var input=new TextBox{Text=value,AcceptsReturn=true,Height=118,Padding=new(8),MaxLength=5000};
   box.Children.Add(input);box.Children.Add(Text(T("Der Text wird in den Rahmen eingepasst. Zeilen mit Eingabe umbrechen.","Text fits the frame. Use Enter for line breaks."),13));
   Buttons(w,box,T("Übernehmen","Apply"),()=>!string.IsNullOrWhiteSpace(input.Text));w.Opened+=(_,_)=>{input.Focus();input.SelectAll();};
   return await w.ShowDialog<bool>(this)?input.Text:null;
 }
 async Task<string?> Password(string heading,bool twice,string? hint=null){
   var w=Dialog(heading,out var box);
   if(hint!=null)box.Children.Add(Text(hint,14,Green,true));
   box.Children.Add(Text(twice?T("Mindestens 12 Zeichen. Passwort sicher aufbewahren. Eine Wiederherstellung ist nicht möglich.","At least 12 characters. Keep this password safe. It cannot be recovered."):T("Passwort eingeben","Enter password")));
   var a=new TextBox{PasswordChar='●',MaxLength=256};var b=new TextBox{PasswordChar='●',MaxLength=256};box.Children.Add(a);
   if(twice){box.Children.Add(Text(T("Passwort wiederholen","Repeat password")));box.Children.Add(b);}
   var error=Text("",13,Brushes.Firebrick);box.Children.Add(error);
   Buttons(w,box,T("Weiter","Continue"),()=>{
    if(!string.IsNullOrEmpty(a.Text)&&(!twice||a.Text==b.Text&&a.Text.Trim().Length>=12&&Encoding.UTF8.GetByteCount(a.Text)<=120&&!a.Text.Any(char.IsControl)))return true;
    error.Text=T("Passwort prüfen. Beim Anlegen mindestens 12 Zeichen, höchstens 120 UTF-8-Bytes und identische Eingaben.","Check password. Use 12+ characters, up to 120 UTF-8 bytes and matching entries for new passwords.");return false;
   });
   w.Opened+=(_,_)=>a.Focus();var answer=await w.ShowDialog<bool>(this)?a.Text:null;a.Text=b.Text=null;return answer;
 }
 async Task<string?> NewFile(string ext,string suffix){
   var path=await StorageProvider.SaveFilePickerAsync(new(){Title=T("Neue Datei speichern","Save new file"),SuggestedFileName=Path.GetFileNameWithoutExtension(name)+suffix+"."+ext,DefaultExtension=ext,ShowOverwritePrompt=false,FileTypeChoices=[new FilePickerFileType(ext){Patterns=["*."+ext]}]});
   var f=path?.TryGetLocalPath();if(f==null)return null;
   if(!f.EndsWith("."+ext,StringComparison.OrdinalIgnoreCase))f+="."+ext;
   if(File.Exists(f)){await Info(T("Bitte einen neuen Dateinamen wählen. Bestehende Dateien bleiben unverändert.","Choose a new file name. Existing files are preserved."));return null;}
   return f;
 }
 void Begin(string t){
  busy=true;cancel=new();Status(t);head.IsEnabled=leftFrame.IsEnabled=toolbar.IsEnabled=nav.IsEnabled=rightFrame.IsEnabled=desk.IsEnabled=false;
 }
 void End(){
  busy=false;cancel?.Dispose();cancel=null;
  head.IsEnabled=leftFrame.IsEnabled=toolbar.IsEnabled=nav.IsEnabled=rightFrame.IsEnabled=desk.IsEnabled=true;Refresh();
 }
 void Reset(Engine en,State s,string file){
   past.Clear();future.Clear();dirty=false;reading=false;engine.Dispose();engine=en;name=file;mode=Tool.Select;fit=true;viewer.Offset=default;Set(s);
 }
 async Task New(){if(await CanLeave())Reset(new(),new([Page.Blank()],0),T("Unbenannt.pdf","Untitled.pdf"));}
 async Task Sample(){
   if(!await CanLeave())return;Begin("SaarOSS…");
   try{var en=new Engine();var pp=en.Add(await Checks.Sample());Reset(en,new(pp,0),T("Beispiel.pdf","Sample.pdf"));}finally{End();}
 }
 async Task Pick(bool append){
   var files=await StorageProvider.OpenFilePickerAsync(new(){Title=append?T("PDF anhängen","Append PDF"):T("PDF oder Projekt öffnen","Open PDF or project"),FileTypeFilter=[new FilePickerFileType(append?"PDF":"PDF / SaarOSS"){Patterns=append?["*.pdf","*.PDF"]:["*.pdf","*.PDF","*.saarmint"]}]});
   if(files.FirstOrDefault()?.TryGetLocalPath() is string f)await LoadPath(f,append);
 }
 internal async Task LoadPath(string path,bool append){
   if(busy||(!append&&!await CanLeave()))return;
   bool project=path.EndsWith(".saarmint",StringComparison.OrdinalIgnoreCase);
   if(!project&&!path.EndsWith(".pdf",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException(T("Bitte PDF oder .saarmint wählen.","Choose a PDF or .saarmint file."));
   if(new FileInfo(path).Length>(project?500_000_000:240_000_000))throw new IOException(T("Datei zu groß.","File too large."));
   var en=append?engine:new Engine();var display=Path.GetFileName(path);
   try{
    Begin(T("Wird geöffnet…","Opening…"));var data=await File.ReadAllBytesAsync(path);
    if(project){
     End();var pwd=await Password(T("Projekt öffnen","Open project"),false);if(pwd==null)return;
     Begin(T("Projekt öffnen…","Opening project…"));var restored=await Task.Run(()=>en.Restore(data,pwd));Reset(en,restored,display);return;
    }
    Page[] pages;
    try{pages=await Task.Run(()=>en.Add(data,"",append));}
    catch(PdfReaderException) when(data.AsSpan().IndexOf("/Encrypt"u8)>=0){
      End();var pwd=await Password(T("Geschützte PDF öffnen","Open protected PDF"),false);if(pwd==null)return;
      Begin(T("Passwort wird geprüft…","Checking password…"));pages=await Task.Run(()=>en.Add(data,pwd,append));
    }
    if(!append){Reset(en,new(pages,0),display);return;}
    End();Change(new([..state.Pages,..pages],state.Pages.Length));
   }finally{if(busy)End();if(en!=engine)en.Dispose();}
 }
 async Task Backup(){
   var pwd=await Password(T("Projekt sichern","Save project"),true,T("Die Projektsicherung enthält alle Originale, auch geschwärzte Inhalte. Nur zur eigenen Bearbeitung. Nicht weitergeben.","The project includes original documents and redacted content. For editing only. Do not share."));if(pwd==null)return;
   var path=await NewFile("saarmint",T("-Sicherung","-backup"));if(path==null)return;
   Begin(T("Projekt wird gesichert…","Saving project…"));
   try{
    await Task.Run(()=>{var data=engine.Backup(state,pwd);if(data.Length>500_000_000)throw new IOException(T("Projekt zu groß.","Project too large."));WriteNew(path,data);});dirty=false;
   }finally{End();}
   Status(T("Projekt gesichert · ","Backup saved · ")+Path.GetFileName(path));
 }
 async Task Export(bool forcePassword=false){
   var w=Dialog(forcePassword?T("PDF verschlüsseln","Encrypt PDF"):T("PDF exportieren","Export PDF"),out var box,550);
   box.Children.Add(Text(T("Neue PDF für die Weitergabe. Das Original bleibt erhalten.","New PDF for sharing. The original stays unchanged."),14,Green,true));
   var one=new CheckBox{Content=T("Nur aktuelle Seite","Current page only")};box.Children.Add(one);
   bool must=Private(state.Pages);
   var flat=new CheckBox{Content=T("Bildkopie für die Weitergabe","Image copy for sharing"),IsChecked=must,IsEnabled=!must};box.Children.Add(flat);
   box.Children.Add(Text(T("Eine Bildkopie enthält nur das sichtbare Ergebnis. Textsuche, Formulare und Links entfallen. Bei Schwärzungen ist sie verpflichtend. Ersetzte und gedrehte Seiten werden immer als Bild gespeichert.","The image copy keeps visible content only. Search, forms and links are lost. Required for redactions. Replaced and rotated pages are always saved as images."),13));
   box.Children.Add(Text(T("Auch im Standardexport können Lesezeichen, Kommentare, Formulare und Signaturen verloren gehen. Verdeckte Inhalte können erhalten bleiben. Ergebnis prüfen.","Standard export may lose bookmarks, annotations, forms and signatures. Hidden content may remain. Review the result."),13,Hex("#904215")));
   var secure=new CheckBox{Content=T("Öffnungspasswort setzen · AES-256","Require password · AES-256"),FontWeight=FontWeight.SemiBold,IsChecked=forcePassword||engine.Locked,IsEnabled=!forcePassword};box.Children.Add(secure);
   Buttons(w,box,T("Weiter","Continue"));if(!await w.ShowDialog<bool>(this))return;
   if(secure.IsChecked!=true&&engine.Locked&&!await Ask(T("Die neue PDF wird ohne Passwort gespeichert. Fortfahren?","This PDF will have no password. Continue?")))return;
   var pwd=secure.IsChecked==true?await Password(T("PDF-Passwort","PDF password"),true):"";if(pwd==null)return;
   var path=await NewFile("pdf",one.IsChecked==true?$"-{state.At+1}":T("-Bearbeitet","-edited"));if(path==null)return;
   Page[] pages=one.IsChecked==true?[Current]:state.Pages;
   Begin(T("Export läuft…","Exporting…"));
   try{
    var token=cancel!.Token;var flattened=flat.IsChecked==true;
    await Task.Run(async()=>{
      var data=await engine.Export(pages,flattened,pwd,i=>Dispatcher.UIThread.Post(()=>Status(T($"Export   {i} / {pages.Length}   ·   Esc zum Abbrechen",$"Export   {i} / {pages.Length}   ·   Esc to cancel"))),token);
      token.ThrowIfCancellationRequested();WriteNew(path,data);
    },token);
    if(one.IsChecked!=true)dirty=false;
   }finally{End();}
   Status(T("Geprüft und gespeichert   ·   ","Verified and saved   ·   ")+Path.GetFileName(path));
 }
 Task Help()=>Info(T("Öffne eine PDF oder ziehe sie in das Fenster. Zum Ersetzen einen Rahmen um den alten Text ziehen. Über „Auswählen“ kannst du neue Objekte bewegen und rechts unten skalieren.\n\nStrg+S exportiert eine Kopie. Strg+Umschalt+S sichert dein Projekt mit Passwort. Die Sicherung enthält auch verdeckte Inhalte. Nur die geprüfte PDF weitergeben.\n\nStapel scannen · Scanner suchen, unter Papierquelle den Einzug (ADF) wählen und den Stapel starten.\n\nStrg+Z / Y · Rückgängig / Wiederholen\nStrg+F · Textsuche und OCR\nStrg+P · Drucken\nF11 · Leseansicht","Open or drag a file here. Draw a rectangle around old text to replace it. Select new objects to move or resize them at the lower right.\n\nCtrl+S exports a copy. Ctrl+Shift+S saves a project with a password. The backup includes hidden content. Only share the reviewed PDF.\n\nScan batch · Find scanners, choose the feeder (ADF) under Paper source and start the batch.\n\nCtrl+Z / Y · Undo / Redo\nCtrl+F · Search and OCR\nCtrl+P · Print\nF11 · Reading mode")+"\n\nSaarOSS PDF Editor 1.1.0   ·   GPL-3.0\nMichael Nicola   ·   saaross.de\n"+T("Programmiert von ChatGPT","Programmed by ChatGPT"));
}

