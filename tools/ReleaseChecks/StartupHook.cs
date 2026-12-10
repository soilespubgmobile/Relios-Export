using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

public static class StartupHook
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static readonly string Root = Environment.GetEnvironmentVariable("RELIOS_CHECK_DIR")!;
    static readonly string Mode = Environment.GetEnvironmentVariable("RELIOS_CHECK_MODE")!;
    static Window Win = null!;
    static string Out => Path.Combine(Root, "outputs");
    static string Setting => Path.Combine(Path.GetDirectoryName(Environment.ProcessPath!)!, "ayarlar.json");
    static object Get(object obj, string name) => obj.GetType().GetProperty(name, Flags)!.GetValue(obj)!;
    static void Set(object obj, string name, object val)
    {
        var p = obj.GetType().GetProperty(name, Flags)!;
        p.SetValue(obj, p.PropertyType.IsEnum ? Enum.Parse(p.PropertyType,(string)val) : val);
    }
    static object? Call(string name, params object?[] args) => Win.GetType().GetMethod(name,Flags)!.Invoke(Win,args);
    static object[] Rows() => ((IEnumerable)Get(Win,"KontrolSatirlar")).Cast<object>().ToArray();
    static string State(object row) => Get(row,"State").ToString()!;
    static void Click(Window w,string id) => ((ButtonBase)w.FindName(id)).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    static void Profile(string id) => ((RadioButton)Win.FindName(id)).IsChecked=true;
    static void Add(params string[] paths) => Call("KontrolEkle",(object)paths);
    static Task Render(object? row = null) => (Task)Call("VideolariIsle",new object?[]{row})!;
    static void Check(bool ok,string message)
    {
        if(!ok) throw new InvalidOperationException(message);
        Log(message);
    }
    static void Log(string s) => File.AppendAllText(Path.Combine(Root,"events.log"),DateTimeOffset.UtcNow.ToString("O")+" "+s+"\n");
    static async Task Until(Func<bool> done,int seconds=60)
    {
        var clock=Stopwatch.StartNew();
        while (!done()) { if(clock.Elapsed.TotalSeconds>seconds)throw new TimeoutException("Condition timeout"); await Task.Delay(50); }
    }
    public static void Initialize()
    {
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(async () =>
        {
            try
            {
                Win = Application.Current.MainWindow;
                Check(Win?.GetType().FullName=="ReliosExport.MainWindow","Release main window opened");
                Application.Current.ShutdownMode=ShutdownMode.OnExplicitShutdown;
                Win!.ShowInTaskbar=false;
                Win.WindowState=WindowState.Minimized;
                Directory.CreateDirectory(Out);
                Log("App "+FileVersionInfo.GetVersionInfo(Environment.ProcessPath!).ProductVersion);
                Call("KontrolCiktiKlasoru",Out);
                Profile("RbYouTube");
                if(Mode=="close") await CloseTest();
                else
                {
                    Setup();
                    if(Mode=="cancel") await CancelTest();
                    else if(Mode=="disk") await DiskTest();
                    else if(Mode=="soak") await Soak();
                    else if(Mode=="footage") await TestCaptureQueue();
                    else if(Mode=="target") await TestSmallTarget();
                    else throw new InvalidOperationException(Mode);
                }
                Log("PASS "+Mode);
                Application.Current.Shutdown(0);
            }
            catch(Exception ex)
            {
                Log("FAIL "+ex);
                Environment.Exit(3);
            }
        }));
    }
    static void Setup()
    {
        var a=Get(Win,"KontrolAyarlari");var v=Get(a,"Video");var s=Get(a,"Ses");
        Set(v,"Kodlayici","X264");Set(v,"BoyutSecimi","kaynak");Set(v,"KareHiziSecimi","kaynak");
        Set(v,"Kap","Mp4");Set(v,"HedefMb",0);
        var x=Get(v,"X264");Set(x,"Mod","Crf");Set(x,"Crf",22);
        Set(x,"OnAyar",(Mode=="soak" || Mode=="footage")?"slow":"veryfast");Set(x,"IsParcacigi",2);
        Set(s,"Kaynak","VideonunSesi");Set(s,"Kodlayici","FdkAac");Set(s,"Esitleme",false);Set(s,"Sinirlayici",false);
    }
    static async Task CloseTest()
    {
        var x=Get(Get(Get(Win,"KontrolAyarlari"),"Video"),"X264");
        Set(x,"Crf",20);Call("KaydetHemen");
        byte[] saved=File.ReadAllBytes(Setting);
        using var hold=File.Open(Setting,FileMode.Open,FileAccess.Read,FileShare.Read);
        Set(x,"Crf",31);
        await Until(()=>((FrameworkElement)Win.FindName("KayitUyarisi")).Visibility==Visibility.Visible);
        bool closed=false;Win.Closed+=(_,_)=>closed=true;
        foreach(var choice in new[]{("BtnNo","Pencereye dön"),("BtnYes","Kaydetmeden kapat")})
        {
            bool clicked=false;
            _ = Win.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>
            {
                try {
                    var d=Application.Current.Windows.Cast<Window>().Single(q=>q.GetType().Name=="ConfirmDialog");
                    Check(((Button)d.FindName(choice.Item1)).Content.ToString()==choice.Item2,"Modal "+choice.Item2);
                    clicked=true;Click(d,choice.Item1);
                } catch(Exception e){ Log("FAIL "+e);Environment.Exit(3); }
            }));
            Win.Close();
            Check(clicked && closed==(choice.Item1=="BtnYes"),"Window state after "+choice.Item2);
            Check(File.ReadAllBytes(Setting).SequenceEqual(saved),"Persisted file intact");
            if(!closed) Check(Convert.ToDouble(Get(x,"Crf"))==31,"Unsaved value still active after return");
        }
    }
    static async Task CancelTest()
    {
        var src=Path.Combine(Root,"source.mkv");Add(src);
        var row=Rows().Single();await Until(()=>Get(row,"Medya")!=null);
        var job=Render(row);await Until(()=>(double)Get(row,"Progress")>0 || job.IsCompleted,150);
        Check(!job.IsCompleted && State(row)=="Running","First export making progress");
        Click(Win,"BtnStart");await job;
        Check(State(row)=="Canceled" && !Directory.EnumerateFileSystemEntries(Out).Any(),"First export canceled, no files");
        Profile("RbInstagram");Check(State(row)=="Waiting","Other profile waiting");
        Profile("RbYouTube");Check(State(row)=="Canceled" && Get(row,"GunlukYolu")==null,"Canceled state restored to original profile");
        await Render(row);
        Profile("RbInstagram");Profile("RbYouTube");Check(State(row)=="Done","Successful retry preserved across profile change");
        await Verify(src,(string)Get(row,"OutputPath"));
    }
    static string Tool(string name) => (string)Win.GetType().Assembly.GetType("ReliosExport.Core.Tools")!.GetProperty(name)!.GetValue(null)!;
    static async Task<string> Run(string exe,params string[] args)
    {
        var cmd=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true};
        cmd.Environment.Remove("DOTNET_STARTUP_HOOKS");
        foreach(var arg in args)cmd.ArgumentList.Add(arg);
        using var process=Process.Start(cmd)!;
        var stdout=process.StandardOutput.ReadToEndAsync();var stderr=process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        string err=await stderr;if(process.ExitCode!=0)throw new IOException(exe+" "+err);
        return await stdout;
    }
    static async Task Verify(string src,string dest)
    {
        async Task<JsonElement[]> Streams(string file)
        {
            string json=await Run(Tool("Ffprobe"),"-v","error","-threads","3","-count_frames","-show_streams","-of","json",file);
            using var d=JsonDocument.Parse(json);return d.RootElement.GetProperty("streams").EnumerateArray().Select(x=>x.Clone()).ToArray();
        }
        var input=await Streams(src);var output=await Streams(dest);
        var v=input.First(x=>x.GetProperty("codec_type").GetString()=="video");var ov=output.First(x=>x.GetProperty("codec_type").GetString()=="video");
        if(ov.GetProperty("codec_name").GetString()!="h264" || new[]{"width","height","nb_read_frames"}.Any(k=>v.GetProperty(k).ToString()!=ov.GetProperty(k).ToString()) ||
           !output.Any(x=>x.GetProperty("codec_name").GetString()=="aac"))
            throw new InvalidDataException("Unexpected video or audio stream "+dest+" "+string.Join(",",output));
        await Run(Tool("Ffmpeg"),"-v","error","-xerror","-i",dest,"-map","0:v:0","-map","0:a:0","-f","null","-");
        Log("Decoded "+Path.GetFileName(dest)+" "+ov.GetProperty("nb_read_frames")+" frames "+new FileInfo(dest).Length+" bytes");
    }
    static async Task DiskTest()
    {
        string mount=Environment.GetEnvironmentVariable("RELIOS_TEST_DISK")!;
        string volume=Path.GetPathRoot(mount)!;var drive=new DriveInfo(volume);
        if(drive.TotalSize>180*1024*1024 || drive.VolumeLabel!="ReliosTest")throw new InvalidOperationException("Unexpected scratch volume");
        var dest=Directory.CreateDirectory(Path.Combine(volume,"output")).FullName;
        var ballast=Path.Combine(volume,"ballast.bin");
        using(var f=new FileStream(ballast,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {
            byte[] block=new byte[65536];
            while(drive.AvailableFreeSpace>2*1024*1024+block.Length)f.Write(block);
            f.Flush(true);
        }
        string src=Path.Combine(Root,"source.mkv");Add(src);var row=Rows().Single();await Until(()=>Get(row,"Medya")!=null);
        Call("KontrolCiktiKlasoru",dest);
        long before=drive.AvailableFreeSpace, lowest=before; bool partial=false;
        Log("VHD bytes free at start "+before);
        var job=Render(row);
        while(!job.IsCompleted && !((UIElement)Win.FindName("KlasorUyarisi")).IsVisible)
        {
            lowest=Math.Min(lowest,drive.AvailableFreeSpace);
            partial |= Directory.EnumerateFiles(dest,"*.part*").Any();
            await Task.Delay(10);
        }
        var err=(string?)Get(row,"GunlukYolu");string detail=(string?)Get(row,"Detail")??"";
        string errorText=err!=null && File.Exists(err)?File.ReadAllText(err):"";
        File.WriteAllText(Path.Combine(Root,"disk-error.txt"),detail+"\n"+errorText);
        bool diagnostic=(detail+errorText).Contains("No space left",StringComparison.OrdinalIgnoreCase) ||
              (detail+errorText).Contains("disk full",StringComparison.OrdinalIgnoreCase) || (detail+errorText).Contains("yer kalmadı",StringComparison.OrdinalIgnoreCase);
        Log($"After write: state={State(row)} status={Get(row,"Status")} minFree={lowest} partial={partial} errorLog={err}");
        Check(before>0 && (diagnostic || (partial && lowest<65536)),"Actual volume exhaustion during export");
        Check(State(row)!="Done" && !Directory.EnumerateFiles(dest).Any(),"No false success, partial cleaned");
        File.Delete(ballast);
        if(!job.IsCompleted)Click(Win,"KlasoruTekrarDene");
        else { await job;job=Render(row); }
        await job;
        Check(State(row)=="Done","Retry after restoring space succeeded");
        await Verify(src,(string)Get(row,"OutputPath"));
    }
    static async Task TestSmallTarget()
    {
        var src = Path.Combine(Root, "source.mkv");
        var settings = Get(Win, "KontrolAyarlari");
        var video = Get(settings, "Video");
        Set(Get(video, "X264"), "OnAyar", "veryfast");
        Set(video, "HedefMb", 1);
        var audio = Get(settings, "Ses");
        Set(audio, "Kanal", "Stereo");
        Set(audio, "OrnekHizi", 48000);
        Add(src);
        var item = Rows().Single();
        await Until(() => Get(item, "Medya") != null);
        await Render(item);
        string firstState = State(item);
        Log($"Small target: {firstState} {Get(item, "Status")} {Get(item, "Detail")}");
        if (firstState == "Done")
        {
            var file = (string)Get(item, "OutputPath");
            Check(new FileInfo(file).Length <= 1_000_000L, "Accepted media within 1 MB");
            await Verify(src, file);
        }
        else
        {
            Check(firstState == "Failed" && !Directory.EnumerateFiles(Out).Any(), "Over-limit first attempt left no output");
        }
        Set(video, "HedefMb", 2);
        await Render(item);
        Check(State(item) == "Done", "Window operational; second request completed");
        string path = (string)Get(item, "OutputPath");
        Check(new FileInfo(path).Length <= 2_000_000L, "Second output within 2 MB");
        await Verify(src, path);
    }

    private sealed record CaptureSource(string Path, double Seconds);

    static async Task TestCaptureQueue()
    {
        string scratch = Environment.GetEnvironmentVariable("RELIOS_CAPTURE_DIR")
            ?? throw new InvalidOperationException("Missing isolated input directory");
        var inputs = JsonSerializer.Deserialize<CaptureSource[]>(
            File.ReadAllText(Path.Combine(Root, "capture-manifest.json")))!;
        if (inputs.Length < 40 || !File.Exists(Path.Combine(scratch, "relios-test-0232.marker")))
            throw new InvalidOperationException("Missing test files or scratch marker");

        double sampleSeconds = 0;
        var timer = new Stopwatch();
        foreach (var input in inputs.Take(4))
        {
            string sample = Path.Combine(Root, $"pilot-{sampleSeconds:0}.mkv");
            double seconds = Math.Min(20, Math.Floor(input.Seconds) - 1);
            await Run(Tool("Ffmpeg"), "-v", "error", "-nostdin", "-i", input.Path, "-t",
                seconds.ToString(System.Globalization.CultureInfo.InvariantCulture), "-map", "0:v:0",
                "-map", "0:a:0", "-c", "copy", sample);
            Add(sample);
            var row = Rows().Single();
            await Until(() => Get(row, "Medya") != null);
            timer.Start();
            await Render(row);
            timer.Stop();
            Check(State(row) == "Done", "Pilot completed");
            sampleSeconds += seconds;
            Call("KontrolCikar", row);
        }
        int count = 0;
        int batches = 0;
        double sourceSeconds = 0;
        TimeSpan active = TimeSpan.Zero;
        double speed = sampleSeconds / timer.Elapsed.TotalSeconds;
        Log(FormattableString.Invariant($"Measured pilot rate {speed:F2}x across {sampleSeconds:F1} seconds"));
        while (active.TotalHours < 2 || count < 40)
        {
            double target = Math.Max(60, (8350 - active.TotalSeconds) * speed);
            double added = 0;
            var aliases = new List<string>();
            foreach (var input in inputs.Skip(count))
            {
                int index = count + aliases.Count + 1;
                string alias = Path.Combine(scratch, $"capture-{index:000}{Path.GetExtension(input.Path)}");
                if (new DriveInfo(Path.GetPathRoot(scratch)!).AvailableFreeSpace < new FileInfo(input.Path).Length + 20L * 1024 * 1024 * 1024)
                    throw new IOException("Insufficient scratch space for another source copy");
                File.Copy(input.Path, alias, false);
                aliases.Add(alias);
                added += input.Seconds;
                if (added >= target && count + aliases.Count >= 40) break;
            }
            if (aliases.Count == 0) throw new InvalidOperationException("Capture collection exhausted");
            Add(aliases.ToArray());
            await Until(() => Rows().All(r => Get(r, "Medya") != null), 600);
            batches++;
            Log(FormattableString.Invariant($"Capture batch {batches}: {aliases.Count} different recordings, {added:F1}s footage"));
            var clock = Stopwatch.StartNew();
            var job = Render();
            int last = -1;
            var errors = new HashSet<object>();
            while (!job.IsCompleted)
            {
                var rows = Rows();
                foreach (var failed in rows.Where(r => State(r) == "Failed" && errors.Add(r)))
                    Log($"ROW FAILED {Path.GetFileName((string)Get(failed, "Path"))}: {Get(failed, "Status")} {Get(failed, "Detail")}");
                int done = rows.Count(r => State(r) == "Done");
                if (done != last)
                {
                    Log(FormattableString.Invariant($"Queue completed={done}/{count + aliases.Count}, activeSeconds={(active + clock.Elapsed).TotalSeconds:F0}"));
                    last = done;
                }
                await Task.WhenAny(job, Task.Delay(1500));
            }
            await job;
            clock.Stop();
            active += clock.Elapsed;
            Check(Rows().All(r => State(r) == "Done"), "All capture queue rows completed");
            count += aliases.Count;
            sourceSeconds += added;
            speed = sourceSeconds / active.TotalSeconds;
        }
        Log(FormattableString.Invariant($"Render completed: {count} recordings, {batches} batch(es), {active.TotalSeconds:F1}s active, {sourceSeconds:F1}s source"));
        var failures = new List<string>();
        foreach (var row in Rows())
        {
            string src = (string)Get(row, "Path");
            try { await Verify(src, (string)Get(row, "OutputPath")); }
            catch (Exception e)
            {
                failures.Add(Path.GetFileName(src));
                Log($"VERIFY REVIEW {Path.GetFileName(src)} {e.Message}");
            }
        }
        if (failures.Count > 0) throw new InvalidDataException("Review required for " + string.Join(", ", failures));
        var files = Rows().Select(r => (string)Get(r, "OutputPath")).ToArray();
        Check(files.Distinct(StringComparer.OrdinalIgnoreCase).Count() == count &&
              !Directory.EnumerateFiles(Out, "*.part*").Any(), "Distinct outputs, no partial files");
        Log(FormattableString.Invariant($"Endurance: {count} different recordings, {active.TotalSeconds:F1} seconds of actual queue time, {files.Sum(f=>new FileInfo(f).Length)} bytes"));
    }

    static async Task Soak()
    {
        var pilot=Path.Combine(Root,"base0.mkv");Add(pilot);var row=Rows().Single();await Until(()=>Get(row,"Medya")!=null);
        var measure=Stopwatch.StartNew();await Render(row);measure.Stop();
        Check(State(row)=="Done","Calibration export succeeded");Call("KontrolCikar",row);
        double rate=12/measure.Elapsed.TotalSeconds;
        int duration=Math.Clamp((int)(rate*7600/36),20,720);
        Log($"Calibration {measure.Elapsed.TotalSeconds:F2}s; each source ~{duration}s");
        int count=0;TimeSpan elapsed=TimeSpan.Zero;
        while(elapsed.TotalHours<2 || count<36)
        {
            int batch=count==0?72:Math.Clamp((int)Math.Ceiling((7500-elapsed.TotalSeconds)*count/elapsed.TotalSeconds),1,16);
            string[] sources=new string[batch];
            for(int i=0;i<batch;i++)
            {
                int seq=count+i;
                sources[i]=Path.Combine(Root,$"clip-{seq+1:000}.mkv");
                if(File.Exists(sources[i])) continue;
                await Run(Tool("Ffmpeg"),"-v","error","-nostdin","-stream_loop","-1","-i",Path.Combine(Root,$"base{seq%4}.mkv"),
                    "-t",(duration+seq%9+seq/9).ToString(),"-map","0","-c","copy",sources[i]);
            }
            Add(sources);
            await Until(()=>Rows().All(r=>Get(r,"Medya")!=null),180);
            var clock=Stopwatch.StartNew();var job=Render();
            int last=-1;
            while(!job.IsCompleted)
            {
                int done=Rows().Count(r=>State(r)=="Done");
                if(done!=last){Log($"Queue completed={done}/{count+batch}, activeSeconds={(elapsed+clock.Elapsed).TotalSeconds:F0}");last=done;}
                await Task.WhenAny(job,Task.Delay(1500));
            }
            await job;clock.Stop();elapsed+=clock.Elapsed;
            Check(Rows().All(r=>State(r)=="Done"),"Whole batch completed");
            foreach(var item in Rows().Skip(count))
                await Verify((string)Get(item,"Path"),(string)Get(item,"OutputPath"));
            count+=batch;
        }
        var files=Rows().Select(r=>(string)Get(r,"OutputPath")).ToArray();
        Check(files.Distinct(StringComparer.OrdinalIgnoreCase).Count()==count &&
              !Directory.EnumerateFiles(Out,"*.part*").Any(),"Every row has a distinct finished output, no partial files");
        Log($"Endurance: {count} files, {elapsed.TotalSeconds:F1} seconds of actual queue time, {files.Sum(f=>new FileInfo(f).Length)} bytes");
    }
}
