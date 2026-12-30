using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using Microsoft.Win32;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using PdfSharp.Pdf.IO;
using static Saar.Lang;
using static Saar.Engine;
namespace Saar;
public partial class Editor {
 void Info(string text)=>MessageBox.Show(this,text,"SaarOSS PDF Editor",MessageBoxButton.OK,MessageBoxImage.Information);
 void Error(Exception e)=>MessageBox.Show(this,e is CryptographicException?T("Sicherung beschädigt oder anderes Windows-Konto.","Backup damaged or different Windows account."):e is PdfReaderException?T("PDF konnte nicht gelesen werden. Bitte Passwort und Dateiformat prüfen.","Could not read the PDF. Check password and file format."):T("Vorgang fehlgeschlagen.\n","Operation failed.\n")+e.Message,"SaarOSS PDF Editor",MessageBoxButton.OK,MessageBoxImage.Warning);
 bool Ask(string text)=>MessageBox.Show(this,text,"SaarOSS PDF Editor",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
 bool CanLeave(){
   if(!dirty)return true;
   var w=Dialog(T("Änderungen sichern?","Save your changes?"),out var box,510);
   box.Children.Add(Text(T("Das Original bleibt unverändert. Sichere ein Projekt, um später alle Objekte weiterzubearbeiten. Über „Abbrechen“ kommst du zurück zum PDF-Export.","The original stays unchanged. Save a project to edit objects later. Cancel to return to PDF export.")));
   int choice=0;
   var row=Row(box);row.Margin=new(0,20,0,0);
   Btn(row,"",T("Abbrechen","Cancel"),T("Zurück zum Dokument","Return to document"),()=>w.Close()).IsCancel=true;
   Btn(row,"",T("Verwerfen","Discard"),T("Ungesicherte Änderungen verwerfen","Discard unsaved changes"),()=>{choice=1;w.Close();});
   Btn(row,"",T("Projekt sichern","Save project"),T("Projekt im Windows-Profil sichern","Save project for this Windows account"),()=>{choice=2;w.Close();},0,true).IsDefault=true;
   w.ShowDialog();if(choice==2){Backup();return !dirty;}return choice==1;
 }
 Window Dialog(string name,out StackPanel box,int width=490){
   box=new(){Margin=new(22,16,22,18)};
   var w=new Window{Owner=this,Title=name+"   ·   SaarOSS",WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=width,SizeToContent=SizeToContent.Height,MaxHeight=SystemParameters.WorkArea.Height*.94,ResizeMode=ResizeMode.NoResize,Icon=Icon,FontFamily=FontFamily,FontSize=14,Background=Brushes.White,Content=new ScrollViewer{Content=box,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},ShowInTaskbar=false};
   w.Resources[typeof(Button)]=Resources[typeof(Button)];
   var t=Text(name,22,Dark,true);t.Margin=new(0,0,0,14);box.Children.Add(t);return w;
 }
 Button Buttons(Window w,Panel box,string action,Func<bool>? check=null){
   var row=Row(box);row.Margin=new(0,16,0,0);row.HorizontalAlignment=HorizontalAlignment.Right;
   Btn(row,"",T("Abbrechen","Cancel"),T("Fenster schließen","Close window"),()=>w.DialogResult=false).IsCancel=true;
   var b=Btn(row,"",action,action,()=>{if(check==null||check())w.DialogResult=true;},0,true);
   b.IsDefault=true;return b;
 }
 string? Prompt(string heading,string value){
   var w=Dialog(heading,out var box);var input=new TextBox{Text=value,AcceptsReturn=true,Height=118,Padding=new(8),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,MaxLength=5000};
   box.Children.Add(input);box.Children.Add(Text(T("Der Text wird in den Rahmen eingepasst. Zeilen mit Eingabe umbrechen.","Text fits the frame. Use Enter for line breaks."),13));
   Buttons(w,box,T("Übernehmen","Apply"),()=>!string.IsNullOrWhiteSpace(input.Text));w.Loaded+=(_,_)=>{input.Focus();input.SelectAll();};
   return w.ShowDialog()==true?input.Text:null;
 }
 string? Password(){
   var w=Dialog(T("Geschützte PDF öffnen","Open protected PDF"),out var box);var pwd=new PasswordBox{Padding=new(8)};
   box.Children.Add(Text(T("Öffnungspasswort eingeben","Enter the document password")));box.Children.Add(pwd);Buttons(w,box,T("Öffnen","Open"));
   w.Loaded+=(_,_)=>pwd.Focus();return w.ShowDialog()==true?pwd.Password:null;
 }
 string? NewFile(string extension,string suffix){
   var dlg=new SaveFileDialog{Filter=extension+"|*."+extension,FileName=Path.GetFileNameWithoutExtension(title)+suffix+"."+extension,DefaultExt="."+extension,OverwritePrompt=false,AddExtension=true};
   while(dlg.ShowDialog(this)==true){
     if(!File.Exists(dlg.FileName)&&string.Equals(Path.GetExtension(dlg.FileName),"."+extension,StringComparison.OrdinalIgnoreCase))return dlg.FileName;
     Info(T("Bitte einen neuen Dateinamen mit passender Endung wählen. Bestehende Dateien bleiben unverändert.","Choose a new name with the correct extension. Existing files are preserved."));
   }
   return null;
 }
 void Begin(string t){
  busy=true;cancel=new();Status.Text=t;Mouse.OverrideCursor=Cursors.Wait;
  Head.IsEnabled=LeftBar.IsEnabled=Actions.IsEnabled=Nav.IsEnabled=RightBar.IsEnabled=Middle.IsEnabled=false;
 }
 void End(){
  busy=false;cancel?.Dispose();cancel=null;Mouse.OverrideCursor=null;
  Head.IsEnabled=LeftBar.IsEnabled=Actions.IsEnabled=Nav.IsEnabled=RightBar.IsEnabled=Middle.IsEnabled=true;Refresh();
 }
 void Reset(Engine e,State s,string name){
  past.Clear();future.Clear();dirty=false;reading=false;engine=e;title=name;mode=Tool.Select;fit=true;Under.Source=Over.Source=null;Viewer.ScrollToHome();Set(s);
 }
 void New(){if(CanLeave())Reset(new(),new([Page.Blank()],0),T("Unbenannt.pdf","Untitled.pdf"));}
 async void Sample(){
   if(!CanLeave())return;Begin("SaarOSS…");
   try{var en=new Engine();var pp=await en.Add(Checks.Sample());Reset(en,new(pp,0),T("Beispiel.pdf","Sample.pdf"));}catch(Exception e){Error(e);}finally{End();}
 }
 void Pick(bool append){
   var d=new OpenFileDialog{Filter=append?"PDF|*.pdf":T("PDF oder Projekt|*.pdf;*.saarpdf|PDF|*.pdf|Projektsicherung|*.saarpdf","PDF or project|*.pdf;*.saarpdf|PDF|*.pdf|Project backup|*.saarpdf")};
   if(d.ShowDialog(this)==true)LoadPath(d.FileName,append);
 }
 internal async void LoadPath(string path,bool append){
   if(busy||(!append&&!CanLeave()))return;
   try{
    bool project=path.EndsWith(".saarpdf",StringComparison.OrdinalIgnoreCase);
    if(!project&&!path.EndsWith(".pdf",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException(T("Bitte eine PDF auswählen.","Please choose a PDF."));
    var limit=project?500_000_000:240_000_000;
    if(new FileInfo(path).Length>limit)throw new IOException(T("Datei zu groß.","File too large."));
    Begin(T("Wird geöffnet…","Opening…"));
    var data=await File.ReadAllBytesAsync(path);var en=new Engine();var name=Path.GetFileName(path);
    if(project){var restored=await en.Restore(data);Reset(en,restored,name);return;}
    Page[] pages;
    try{pages=await en.Add(data);}
    catch(PdfReaderException) when(data.AsSpan().IndexOf("/Encrypt"u8)>=0){
      End();var pwd=Password();if(string.IsNullOrEmpty(pwd))return;
      Begin(T("Passwort wird geprüft…","Checking password…"));pages=await en.Add(data,pwd);
    }
    if(!append){Reset(en,new(pages,0),name);return;}
    if(en.ReadOnly)throw new UnauthorizedAccessException(T("Diese PDF erlaubt nur das Lesen.","This PDF is read only."));
    int id=engine.Sources.Count;engine.Sources.Add(en.Sources[0]);End();
    Change(new([..state.Pages,..pages.Select(p=>p with {Source=id})],state.Pages.Length));
   }catch(Exception e){Error(e);}finally{if(busy)End();}
 }
 void Backup(){
   if(!Ask(T("Diese Projektsicherung enthält die Originale, auch geschwärzte Inhalte. Nur zur eigenen Bearbeitung im selben Windows-Profil. Nicht weitergeben.\n\nSicherung erstellen?","The project includes original documents and redacted content. For editing in this Windows profile only. Do not share.\n\nCreate backup?")))return;
   var path=NewFile("saarpdf",T("-Sicherung","-backup"));if(path==null)return;
   try{
    var data=engine.Backup(state);if(data.Length>500_000_000)throw new IOException(T("Projekt zu groß.","Project too large."));
    WriteNew(path,data);dirty=false;Refresh();Status.Text=T("Projekt gesichert · ","Backup saved · ")+Path.GetFileName(path);
   }catch(Exception e){Error(e);}
 }
 async void Export(bool forcePassword=false){
   var w=Dialog(forcePassword?T("PDF verschlüsseln","Encrypt PDF"):T("PDF exportieren","Export PDF"),out var box,555);
   box.Children.Add(Text(T("Neue PDF für die Weitergabe. Das Original bleibt erhalten.\n","New PDF for sharing. The original stays unchanged.\n"),14,Blue,true));
   var one=new CheckBox{Content=T("Nur aktuelle Seite","Current page only"),Margin=new(0,0,0,10)};
   box.Children.Add(one);
   bool must=Private(state.Pages);
   var flat=new CheckBox{Content=T("Bildkopie für die Weitergabe","Image copy for sharing"),IsChecked=must,IsEnabled=!must};
   box.Children.Add(flat);
   var note=Text(T("Die Bildkopie enthält nur das sichtbare Ergebnis. Textsuche, Formulare und Links entfallen. Bei Schwärzungen ist sie verpflichtend. Ersetzte und gedrehte Seiten werden immer als Bild gespeichert.","The image copy keeps visible content only. Search, forms and links are lost. Required for redactions. Replaced and rotated pages are always saved as images."),13);note.Margin=new(0,6,0,10);box.Children.Add(note);
   var warning=Text(T("Auch im Standardexport können Lesezeichen, Kommentare, Formulare und Signaturen verloren gehen. Verdeckte Inhalte können erhalten bleiben. Ergebnis prüfen.","Standard export may lose bookmarks, annotations, forms and signatures. Hidden content may remain. Review the result."),13,Hex("#904215"));box.Children.Add(warning);
   var secure=new CheckBox{Content=T("Öffnungspasswort setzen · AES-256","Require password · AES-256"),FontWeight=FontWeights.SemiBold,IsChecked=forcePassword||engine.Locked,IsEnabled=!forcePassword,Margin=new(0,16,0,6)};box.Children.Add(secure);
   var secret=new StackPanel();box.Children.Add(secret);
   secret.Children.Add(Text(T("Mindestens 12 Zeichen. Passwort sicher aufbewahren. Für PDF-2.0-kompatible Leser.","At least 12 characters. Keep it safe. Use a PDF 2.0 compatible reader."),13));
   var first=new PasswordBox{Padding=new(7),MaxLength=100,Margin=new(0,6,0,6)};var repeat=new PasswordBox{Padding=new(7),MaxLength=100};
   secret.Children.Add(first);secret.Children.Add(Text(T("Passwort wiederholen","Repeat password"),13));secret.Children.Add(repeat);
   secret.IsEnabled=secure.IsChecked==true;secure.Click+=(_,_)=>secret.IsEnabled=secure.IsChecked==true;
   var err=Text("",13,Brushes.Firebrick);box.Children.Add(err);
   Buttons(w,box,T("Speicherort wählen","Choose location"),()=>{
     if(secure.IsChecked!=true)return !engine.Locked||MessageBox.Show(w,T("Die neue PDF wird ohne Passwort gespeichert. Fortfahren?","The new PDF will have no password. Continue?"),"SaarOSS",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
     if(first.Password!=repeat.Password||first.Password.Trim().Length<12||Encoding.UTF8.GetByteCount(first.Password)>120||first.Password.Any(char.IsControl)){
      err.Text=T("Passwörter müssen übereinstimmen und 12–120 UTF-8-Bytes mit mindestens 12 Zeichen enthalten.","Match both passwords and use at least 12 characters, at most 120 UTF-8 bytes.");return false;}
     return true;
   });
   if(w.ShowDialog()!=true)return;
   var path=NewFile("pdf",one.IsChecked==true?$"-{state.At+1}":T("-Bearbeitet","-edited"));if(path==null)return;
   Page[] pages=one.IsChecked==true?[Current]:state.Pages;
   Begin(T("Export läuft…","Exporting…"));
   string status="";
   try{
    string pwd=secure.IsChecked==true?first.Password:"";first.Clear();repeat.Clear();
    var data=await engine.Export(pages,flat.IsChecked==true,pwd,i=>Status.Text=T($"Export   {i} / {pages.Length}   ·   Esc zum Abbrechen",$"Export   {i} / {pages.Length}   ·   Esc to cancel"),cancel!.Token);
    if(data.Length>240_000_000)throw new IOException(T("Ausgabe über 240 MB. Bitte in Teilen exportieren.","Output above 240 MB. Export fewer pages."));
    Status.Text=T("Prüfe PDF und Schwärzungen…","Checking PDF and redactions…");await ReviewOutput.Check(data,pwd,pages,cancel!.Token);
    cancel.Token.ThrowIfCancellationRequested();WriteNew(path,data);
    if(one.IsChecked!=true)dirty=false;
    status=T("Geprüft und gespeichert   ·   ","Verified and saved   ·   ")+Path.GetFileName(path);
   }catch(OperationCanceledException){status=T("Export abgebrochen.","Export canceled.");}catch(Exception e){Error(e);}finally{End();if(status!="")Status.Text=status;}
 }
 async void Ocr(){
   List<Hit> lines;Begin(T("Lokale Texterkennung…","Local text recognition…"));
   try{
    var p=Current;double scale=Math.Min(2.2,3000/Math.Max(p.Width,p.Height));
    lines=await Scan.Read(Compose(p,await engine.Base(p,scale),scale),p);
   }catch{Info(T("Die lokale Windows-Texterkennung ist hier nicht verfügbar. Verwende den manuellen Rahmen.","Windows OCR is unavailable here. Use the manual frame tool."));return;}finally{End();}
   var w=Dialog(T("Text auf dieser Seite","Text on this page"),out var box,660);
   box.Children.Add(Text(T("Lokale Texterkennung kann Wörter übersehen. Vor der Weitergabe jede Seite prüfen.","Local OCR can miss words. Check every page before sharing.")));
   var query=new TextBox{Padding=new(7),Margin=new(0,12,0,6),ToolTip=T("Suchbegriff","Search term")};box.Children.Add(query);
   var flag=new CheckBox{Content=T("Nur mögliche Kontaktdaten und Nummern","Possible contact details and numbers only"),Margin=new(0,4,0,10)};box.Children.Add(flag);
   var list=new ListBox{Height=254,DisplayMemberPath="Text",SelectionMode=SelectionMode.Extended};box.Children.Add(list);
   void Filter(){list.ItemsSource=lines.Where(l=>l.Text.Contains(query.Text,StringComparison.CurrentCultureIgnoreCase)&&(flag.IsChecked!=true||Regex.IsMatch(l.Text,@"@|\d[\d \-./]{5,}\d"))).ToList();}
   query.TextChanged+=(_,_)=>Filter();flag.Click+=(_,_)=>Filter();Filter();
   var row=Row(box);row.Margin=new(0,12,0,0);int act=0;
   Btn(row,"",T("Kopieren","Copy"),T("Auswahl in die Zwischenablage","Copy selection to clipboard"),()=>{if(list.SelectedItems.Count>0)Clipboard.SetText(string.Join(Environment.NewLine,list.SelectedItems.Cast<Hit>().Select(x=>x.Text)));});
   Btn(row,"",T("Ersetzen","Replace"),Tip(Tool.Replace),()=>{if(list.SelectedItems.Count==1){act=1;w.DialogResult=true;}});
   Btn(row,"",T("Markieren","Highlight"),Tip(Tool.Marker),()=>{if(list.SelectedItems.Count>0){act=2;w.DialogResult=true;}});
   Btn(row,"",T("Schwärzen","Redact"),Tip(Tool.Mask),()=>{if(list.SelectedItems.Count>0){act=3;w.DialogResult=true;}},0,true);
   if(w.ShowDialog()!=true)return;
   var hits=list.SelectedItems.Cast<Hit>().ToArray();
   if(act==1){var t=Prompt(NameOf(Tool.Replace),hits[0].Text);if(t!=null)Add(new(Tool.Replace,hits[0].Bounds,t,size,color));}
   else{var p=Current;foreach(var h in hits)p=p.Plus(new(act==2?Tool.Marker:Tool.Mask,h.Bounds));Change(state.With(p));}
 }
 void Help()=>Info(T("Öffnen oder eine Datei ins Fenster ziehen. Zum Ersetzen einen Rahmen um den alten Text ziehen. Über „Auswählen“ kannst du neue Objekte bewegen und rechts unten skalieren.\n\nStrg+S exportiert eine Kopie. Strg+Umschalt+S sichert das Projekt im aktuellen Windows-Profil. Die Sicherung enthält auch verdeckte Inhalte. Nur die geprüfte PDF weitergeben.\n\nStrg+Z / Y · Rückgängig / Wiederholen\nStrg+F · Lokale Texterkennung dieser Seite\nStrg+P · Drucken und Seiten wählen","Open or drag a file here. Draw a rectangle around old text to replace it. Select new objects to move or resize them at the lower right.\n\nCtrl+S exports a copy. Ctrl+Shift+S saves a project for this Windows profile. The backup includes hidden content. Only share the reviewed PDF.\n\nCtrl+Z / Y · Undo / Redo\nCtrl+F · Local OCR on this page\nCtrl+P · Print and select pages")+"\n\nSaarOSS PDF Editor 1.0.0   ·   GPL-3.0\nMichael Nicola   ·   saaross.de\n"+T("Programmiert von ChatGPT","Programmed by ChatGPT"));
}

