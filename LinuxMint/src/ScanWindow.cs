using SkiaSharp;
using static Saar.Drawing;
namespace Saar;
partial class Editor{
 async Task Acquire(){
   var w=ScannerDialog();
   var prepared=await w.ShowDialog<byte[]?>(this);
   if(prepared==null)return;
   var en=LoadedDoc?engine:new Engine();var pages=en.Add(prepared);
   if(!LoadedDoc){Reset(en,new(pages,0),"Scan.pdf");dirty=true;Refresh();}
   else Insert(pages);
 }
 Window ScannerDialog(string? testOptions=null){
   var w=new Window{Icon=Icon,WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=695,SizeToContent=SizeToContent.Height,MaxHeight=Math.Max(445,Math.Min(745,Bounds.Height-22)),CanResize=false,Title=T("Scannen oder Bilder laden","Scan or load images")+"   ·   SaarOSS",FontSize=14,Background=Brushes.White,ShowInTaskbar=false};
   var box=new StackPanel{Spacing=10,Margin=new(22,16)};w.Content=new ScrollViewer{Content=box};
   box.Children.Add(Text(T("Scannen oder Bilder laden","Scan or load images"),21,Dark,true));
   box.Children.Add(Text(LoadedDoc?T($"Seiten nach Seite {state.At+1} einfügen.",$"Insert pages after page {state.At+1}."):T("Aus den ausgewählten Seiten wird eine neue PDF im A4-Format.","Create a new A4 PDF from the selected pages."),13));
   var grid=Columns("*,235");grid.ColumnSpacing=18;box.Children.Add(grid);
   var settings=new StackPanel{Spacing=7};Put(grid,settings);
   var batch=new List<byte[]>();Bitmap? preview=null;int at=-1;
   var devices=new ComboBox{HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=T("Zuerst Scanner suchen","Find scanners first")};
   var source=new ComboBox{HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=T("Geräteabhängige Auswahl","Depends on scanner")};
   var resolutions=new ComboBox{ItemsSource=new[]{"150 dpi","200 dpi","300 dpi"},SelectedIndex=1,Width=128};
   var max=new NumericUpDown{Minimum=1,Maximum=200,Value=50,Width=118,FormatString="0",Increment=1};
   var hint=Text("",13);var msg=Text(T("Scanner suchen oder vorhandene Bilder laden.","Find scanners or load existing images."),13,Green,true);
   var top=Row();settings.Children.Add(top);top.Children.Add(Text(T("Gerät","Device"),14,Dark,true));
   Button scan=null!,stop=null!,finish=null!,remove=null!,before=null!,after=null!,load=null!,close=null!,find=null!;
   var previewPanel=new StackPanel{Spacing=6};Put(grid,previewPanel,1);
   var pic=new Image{Height=216,Stretch=Stretch.Uniform};
   var placeholder=Text(T("Seitenvorschau","Page preview"),14,Hex("#536D8A"));placeholder.HorizontalAlignment=HorizontalAlignment.Center;
   var imageArea=new Grid();Put(imageArea,pic);Put(imageArea,placeholder);
   previewPanel.Children.Add(PanelBox(imageArea,Hex("#E8F0FB"),new(9),10));
   var pager=Row();pager.HorizontalAlignment=HorizontalAlignment.Center;previewPanel.Children.Add(pager);
   var position=Text("",13,Dark,true);var meter=new ProgressBar{Minimum=0,Maximum=1,Height=4,Foreground=Green,IsVisible=false};
   CancellationTokenSource? active=null;bool allowClose=false,confirming=false,changing=false;
   FeedSource? Selected()=>source.SelectedItem as FeedSource;
   void Controls(){
     bool idle=active==null;
     settings.IsEnabled=load.IsEnabled=idle;
     stop.IsVisible=!idle;stop.IsEnabled=active?.IsCancellationRequested==false;
     scan.IsVisible=idle;scan.IsEnabled=idle&&Selected()!=null&&devices.SelectedIndex>=0&&batch.Sum(i=>(long)i.Length)<Feeder.MaxBytes;
     before.IsEnabled=idle&&at>0;after.IsEnabled=idle&&at+1<batch.Count;remove.IsEnabled=finish.IsEnabled=idle&&batch.Count>0;
     close.IsEnabled=idle;position.Text=batch.Count>0?$"{at+1}   /   {batch.Count}":"0   /   0";
     placeholder.IsVisible=at<0;meter.IsVisible=!idle;
     max.IsEnabled=Selected()?.Batch==true;
     if(scan.Content is StackPanel content && content.Children.Last() is TextBlock title){
       title.Text=Selected()?.Batch==true?T("Stapel scannen","Scan batch"):T("Blatt scannen","Scan sheet");
       Avalonia.Automation.AutomationProperties.SetName(scan,title.Text);
     }
   }
   void ShowPage(int index){
     at=index;pic.Source=null;preview?.Dispose();preview=null;
     if(index>=0){
       using var img=Decode(batch[index]);double f=Math.Min(1,520d/Math.Max(img.Width,img.Height));
       using var small=img.Resize(new SKImageInfo(Math.Max(1,(int)(img.Width*f)),Math.Max(1,(int)(img.Height*f))),new SKSamplingOptions(SKFilterMode.Linear));
       preview=View(small??img);pic.Source=preview;
     }
     Controls();
   }
   void AddImage(byte[] data){
     batch.Add(data);ShowPage(batch.Count-1);
   }
   void Stop(){
     if(active==null)return;msg.Text=T("Vorgang wird gestoppt …","Stopping …");active.Cancel();Controls();
   }
   async Task Job(Func<CancellationToken,Task> job){
     if(active!=null)return;
     using var cts=new CancellationTokenSource();active=cts;meter.IsIndeterminate=true;msg.Text=T("Bitte warten …","Please wait …");Controls();
     try{await job(cts.Token);}
     catch(OperationCanceledException){msg.Text=cts.IsCancellationRequested?T("Gestoppt. Übernommene Seiten bleiben erhalten.","Stopped. Captured pages are kept."):T("Zeitüberschreitung. Gerät prüfen.","Timed out. Check the scanner.");}
     catch(Exception e){msg.Text=T("Vorgang unterbrochen. ","Operation interrupted. ")+e.Message;}
     finally{active=null;Controls();}
   }
   void SourceHint(){
     var s=Selected();
     max.Increment=s?.Duplex==true?2:1;
     hint.Text=s==null?T("Das Gerät bestimmt die verfügbaren Quellen.","The scanner determines the available sources."):
       s.Manual?T("Nur bei bereits eingestelltem Einzug verwenden. Das Seitenlimit verhindert eine Endlosschleife.","Use only if the feeder is already selected on the device. Page limit prevents repeated scans."):
       s.Duplex?T("Vorder- und Rückseiten zählen einzeln. Ein gerades Limit wählen, z. B. 20 Seiten für 10 Blätter.","Both sides count separately. Choose an even limit, e.g. 20 pages for 10 sheets."):
       s.Batch?T("Bis der Einzug leer oder das Seitenlimit erreicht ist. Danach kannst du weitere Blätter nachlegen.","Scans until empty or the page limit is reached. Load another batch to continue."):
       T("Ein Blatt pro Start. Für einen Stapel die Quelle „Einzug (ADF)“ wählen, sofern angeboten.","One sheet per start. For a stack choose the feeder (ADF) source if available.");
     Controls();
   }
   void Options(string help){
     var options=Feeder.Parse(help);source.ItemsSource=options;source.SelectedIndex=0;
     msg.Text=options.Any(o=>o.Batch&&!o.Manual)?T("Einzug verfügbar. Papier einlegen und Quelle wählen.","Feeder available. Load paper and choose a source."):
       T("Keine eindeutige ADF-Quelle gemeldet. Bitte Papierquelle prüfen.","No explicit ADF source detected. Check the paper source.");
     SourceHint();
   }
   async Task Probe(CancellationToken token){
     source.ItemsSource=null;if(devices.SelectedItem is not string dev)return;
     msg.Text=T("Papierquellen werden abgefragt …","Reading paper sources …");
     try{var help=await Feeder.Probe(dev,token);token.ThrowIfCancellationRequested();Options(help);}
     catch(Exception)when(!token.IsCancellationRequested){Options("");msg.Text=T("Quellenabfrage fehlgeschlagen. Gerätestandard prüfen.","Could not read sources. Check the device preset.");}
   }
   find=Btn(top,"search",T("Scanner suchen","Find scanners"),T("SANE-Geräte suchen und Papierquellen abfragen","Find SANE devices and paper sources"),()=>Job(async token=>{
     changing=true;
     try{
       source.ItemsSource=null;devices.ItemsSource=null;
       var names=Devices.Lines(await Devices.Run("scanimage",["-f","%d%n"],null,token,35));
       devices.ItemsSource=names;devices.SelectedIndex=names.Length==0?-1:0;
       if(names.Length==0){msg.Text=T("Kein SANE-Scanner gefunden. Gerät und Treiber prüfen.","No SANE scanner found. Check device and drivers.");return;}
     }finally{changing=false;}
     await Probe(token);
   }));find.Background=Pale;find.Margin=new(12,0,0,0);
   settings.Children.Add(devices);settings.Children.Add(Text(T("Papierquelle","Paper source"),14,Dark,true));settings.Children.Add(source);
   var fields=Row();fields.Spacing=18;settings.Children.Add(fields);
   var dpi=new StackPanel{Spacing=4};dpi.Children.Add(Text(T("Auflösung","Resolution"),13));dpi.Children.Add(resolutions);fields.Children.Add(dpi);
   var limit=new StackPanel{Spacing=4};limit.Children.Add(Text(T("Max. Seiten","Max. pages"),13));limit.Children.Add(max);fields.Children.Add(limit);
   settings.Children.Add(hint);ToolTip.SetTip(max,T("Sicherheitslimit je Durchgang, 1 bis 200 Seiten. Duplex zählt beide Seiten.","Safety limit per batch, 1 to 200 pages. Duplex counts both sides."));
   before=B(pager,"left","",T("Vorherige Seite","Previous page"),()=>ShowPage(at-1));pager.Children.Add(position);
   after=B(pager,"right","",T("Nächste Seite","Next page"),()=>ShowPage(at+1));
   remove=B(previewPanel,"delete",T("Diese Seite entfernen","Remove this page"),T("Angezeigte Seite aus dem Stapel entfernen","Remove displayed page from batch"),()=>{
     batch.RemoveAt(at);ShowPage(Math.Min(batch.Count-1,at));msg.Text=T("Seite entfernt.","Page removed.");
   });
   box.Children.Add(PanelBox(msg,Hex("#E1F7F1"),new(10),7));box.Children.Add(meter);
   var row=Row();box.Children.Add(row);
   scan=Btn(row,"scan",T("Blatt scannen","Scan sheet"),T("Gewählte Quelle mit der eingestellten Auflösung scannen","Scan the selected source at the chosen resolution"),()=>Job(async token=>{
      if(Selected() is not FeedSource s||devices.SelectedItem is not string device)return;
      if(s.Batch&&(max.Value is null||decimal.Truncate(max.Value.Value)!=max.Value.Value)){
        msg.Text=T("Bitte eine ganze Seitenzahl eingeben.","Enter a whole number of pages.");return;
      }
      int count=Math.Clamp((int)(max.Value??50),1,200);
      var args=Feeder.Args(device,s,new[]{150,200,300}[resolutions.SelectedIndex],count);
      long used=batch.Sum(d=>(long)d.Length);
      if(!s.Batch){
        var raw=await Devices.Run("scanimage",args,null,token,240);
        if(!await Task.Run(()=>Feeder.Complete(raw)))throw new InvalidDataException(T("Bild unvollständig.","Incomplete image."));
        AddImage(raw);msg.Text=T("Seite übernommen.","Page received.");return;
      }
      meter.IsIndeterminate=false;meter.Maximum=count;meter.Value=0;
      int n=0;msg.Text=T("Einzug gestartet …","Feeder started …");
      var result=await Feeder.Scan(args,count,used,data=>{
        AddImage(data);meter.Value=++n;msg.Text=T($"Stapel läuft · {n} Seiten übernommen",$"Scanning batch · {n} pages received");
      },token);
      msg.Text=T($"{n} neue Seiten. ",$"{n} new pages. ")+result;
   }),0,true);
   stop=B(row,"","Stopp",T("Vorgang stoppen und vollständige Seiten behalten","Stop and keep complete pages"),Stop);stop.Content=T("Stopp","Stop");stop.Background=Hex("#FFE7DE");
   load=Btn(row,"Picture",T("Bilder laden","Load images"),"PNG · JPEG · BMP · WebP",()=>Job(async token=>{
     foreach(var raw in await Images(true,w)){
       token.ThrowIfCancellationRequested();
       if(batch.Sum(d=>(long)d.Length)+raw.Length>Feeder.MaxBytes)throw new IOException(T("Bitte zuerst vorhandene Seiten übernehmen.","Insert the existing pages first."));
       using var check=Decode(raw);AddImage(raw);
     }
     msg.Text=T("Bilderauswahl beendet.","Image selection complete.");
   }));
   var bottom=Row();bottom.HorizontalAlignment=HorizontalAlignment.Right;box.Children.Add(bottom);
   close=B(bottom,"",T("Schließen","Close"),T("Scanfenster schließen","Close scan window"),()=>w.Close());
   finish=Btn(bottom,"",LoadedDoc?T("Seiten einfügen","Insert pages"):T("Dokument erstellen","Create document"),T("Alle Seiten in der angezeigten Reihenfolge übernehmen","Use all pages in the displayed order"),async()=>{
     byte[]? result=null;
     await Job(async token=>{
       msg.Text=T("Seiten werden verarbeitet …","Processing pages …");
       meter.IsIndeterminate=false;meter.Maximum=batch.Count;meter.Value=0;
       var progress=new Progress<int>(n=>{if(active?.Token!=token||token.IsCancellationRequested)return;
         meter.Value=n;msg.Text=T($"PDF wird erstellt · Seite {n} von {batch.Count}",$"Creating PDF · page {n} of {batch.Count}");});
       result=await Task.Run(()=>Devices.FromImages(batch,token,progress),token);if(token.IsCancellationRequested)result=null;
     });
     if(result!=null){allowClose=true;w.Close(result);}
   },0,true);
   source.SelectionChanged+=(_,_)=>{
     SourceHint();
     if(active==null&&Selected() is FeedSource selected){
       msg.Text=selected.Batch?T("Papier in den Einzug legen und „Stapel scannen“ wählen.","Load the feeder and select Scan batch."):
         T("Blatt einlegen und „Blatt scannen“ wählen.","Load a sheet and select Scan sheet.");
     }
   };
   devices.SelectionChanged+=async(_,_)=>{if(!changing&&active==null&&devices.SelectedIndex>=0)await Job(Probe);};
   w.KeyDown+=(_,e)=>{if(e.Key==Key.Escape){e.Handled=true;if(active!=null)Stop();else w.Close();}};
   w.Closing+=async(_,e)=>{
     if(allowClose)return;
     if(active!=null){e.Cancel=true;Stop();return;}
     if(batch.Count==0)return;
     e.Cancel=true;if(confirming)return;confirming=true;
     var question=Dialog(T("Seiten verwerfen?","Discard pages?"),out var q);
     q.Children.Add(Text(T($"Noch nicht übernommene Seiten verwerfen ({batch.Count})?",$"Discard pages not yet inserted ({batch.Count})?")));
     Buttons(question,q,T("Verwerfen","Discard")).IsDefault=false;
     if(await question.ShowDialog<bool>(w)){allowClose=true;Dispatcher.UIThread.Post(w.Close);}confirming=false;
   };
   w.Closed+=(_,_)=>preview?.Dispose();
   SourceHint();
   if(testOptions!=null){
     changing=true;devices.ItemsSource=new[]{"SANE · Testgerät"};devices.SelectedIndex=0;changing=false;
     Options(testOptions);source.SelectedIndex=1;
   }
   return w;
 }
}
