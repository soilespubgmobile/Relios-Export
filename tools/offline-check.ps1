param([Parameter(Mandatory)][string]$AppExe, [Parameter(Mandatory)][string]$SmokeExe, [Parameter(Mandatory)][string]$RunDir, [switch]$Firewall, [scriptblock]$MedyaKontrolleri)
$ErrorActionPreference = 'Stop'
$AppExe = (Resolve-Path $AppExe).Path
$SmokeExe = (Resolve-Path $SmokeExe).Path
$dir = (New-Item -ItemType Directory -Force $RunDir).FullName
function Invoke-TestProgram([string]$exe,[string[]]$arguments) {
    $si = [Diagnostics.ProcessStartInfo]::new($exe)
    $si.UseShellExecute = $false
    $si.CreateNoWindow = $true
    foreach($arg in $arguments){$si.ArgumentList.Add($arg)}
    $p=[Diagnostics.Process]::Start($si)
    if(!$p.WaitForExit(360000)){ $p.Kill($true); throw "Zaman aşımı: $exe" }
    if($p.ExitCode -ne 0){throw "$exe çıkış kodu $($p.ExitCode)"}
}
# Pencere testi kendi taşınabilir ayar dosyasını oluşturur. Daima temiz bir test kopyasında çalıştır.
$appDir = (New-Item -ItemType Directory -Force (Join-Path $dir 'uygulama')).FullName
Copy-Item -LiteralPath $AppExe -Destination $appDir -Force
$AppExe = Join-Path $appDir (Split-Path $AppExe -Leaf)
$rapor = Join-Path $dir 'motor.txt'
$rules = @()
$oncekiBundle = $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR
# İlk başlatmada da ağ engelli olsun. Çalışmaya özgü boş bir dizine EXE içinden açılır.
$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = Join-Path $dir ('bundle-' + [Guid]::NewGuid().ToString('N'))
try {
    if($Firewall){
        # Sadece bu iş için oluşturulan geçici GitHub Windows makinesinde çalışır.
        if ($env:GITHUB_ACTIONS -ne 'true') {throw 'Güvenlik duvarı deneyi GitHub test makinesine özeldir.'}
        Set-NetFirewallProfile -Profile Domain,Private,Public -Enabled True
        $group = 'ReliosOffline-'  + [Guid]::NewGuid().ToString('N')
        # Kısa çevrimdışı deneyinde ayrılmış runner'ın tüm süreçlerini engelle.
        # Böylece Windows bileşenleri veya başka bir alt süreç de uygulama adına ağa çıkamaz.
        $rules += New-NetFirewallRule -Name $group -DisplayName $group -Direction Outbound -Action Block -Profile Any
        $aktif = Get-NetFirewallRule -PolicyStore ActiveStore -Name $group
        if($aktif.Enabled -ne 'True' -or $aktif.Action -ne 'Block' -or $aktif.Direction -ne 'Outbound'){throw 'Giden bağlantı engeli doğrulanamadı'}
        if(@(Get-NetFirewallProfile -PolicyStore ActiveStore |Where-Object {!$_.Enabled}).Count){throw 'Windows güvenlik duvarı profili kapalı'}
        auditpol /set '/subcategory:{0CCE9226-69AE-11D9-BED3-505054503030}' /success:enable /failure:enable | Out-Host
        if($LASTEXITCODE -ne 0){throw 'Bağlantı denetimi etkinleştirilemedi'}
        $since = Get-Date
        # Yalnızca test aracında çalışan kontrol. RFC 5737 dokümantasyon adresi kullanılır.
        $probe = [Net.Sockets.TcpClient]::new()
        try {
            try {
                $t = $probe.ConnectAsync('192.0.2.1', 443)
                if ($t.Wait(1500) -and $probe.Connected) {throw 'Denetim bağlantısı engellenmedi'}
            } catch [AggregateException] { }
        } finally { $probe.Dispose() }
    }
    Invoke-TestProgram $AppExe @('--ffmpeg-kontrol',$rapor)
    $motor = ((Get-Content $rapor | Where-Object {$_ -like 'klasor=*'}) -replace '^klasor=','')
    if(!$motor){throw 'Gömülü motor bulunamadı'}
    $smokeMotor = Join-Path (Split-Path $SmokeExe) 'ffmpeg'
    $null = New-Item -ItemType Directory -Force $smokeMotor
    $names = 'ffmpeg.exe','ffprobe.exe','hevc.exe'
    foreach($name in $names){Copy-Item (Join-Path $motor $name) (Join-Path $smokeMotor $name) -Force}
    $ff = Join-Path $motor 'ffmpeg.exe'
    $fp = Join-Path $motor 'ffprobe.exe'
    $targets = @($AppExe,$SmokeExe) + @($names|ForEach-Object {Join-Path $motor $_;Join-Path $smokeMotor $_})
    $assembly = Join-Path (Split-Path $motor) 'Relios Export.dll'
    $stream = [IO.File]::OpenRead($assembly)
    try {
        $pe = [Reflection.PortableExecutable.PEReader]::new($stream)
        $md = [Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
        $refs = @($md.AssemblyReferences | ForEach-Object {$md.GetString($md.GetAssemblyReference($_).Name)})
        if(!$refs.Count -or $refs -like 'System.Net*'){throw 'Uygulama derlemesinde ağ kitaplığı başvurusu bulundu.'}
        Write-Output "Uygulama: $($refs.Count) doğrudan derleme başvurusu, 0 System.Net başvurusu."
    } finally {if($pe){$pe.Dispose()};$stream.Dispose()}
    $netApis = 'System\.Net\b|WinHttp(Open|Connect)|Internet(Open|Connect)|WSAStartup|TcpClient|UdpClient|HttpClient|WebRequest'
    $src = Join-Path $PSScriptRoot '../app/ReliosExport'
    $hits = Get-ChildItem $src -Recurse -Filter '*.cs' | Where-Object {$_.FullName -notmatch '[\\/](bin|obj)[\\/]'} | Select-String -Pattern $netApis
    if($hits){throw ("Uygulama kodunda ağ API kullanımı: " + ($hits -join ', '))}
    foreach($name in $names){
        $binary=Join-Path $motor $name
        $version=& $binary -version
        if($LASTEXITCODE -ne 0 -or !($version[0] -match '9\.0\.3') -or !($version -match '--disable-network')){throw "$name ağsız 9.0.3 doğrulanamadı"}
        $protocols = & $binary -hide_banner -protocols 2>&1
        if($LASTEXITCODE -ne 0 -or $protocols -match '^\s*(https?|tcp|tls|udp|rtmps?|rtp|srt|ftp|smb|ssh|zmq|ipfs|ipns)\s*$'){throw "$name ağ protokolü içeriyor"}
    }
    $kaynak=Join-Path $dir 'hareket.mkv'
    $ses=Join-Path $dir 'elle seçilen.wav'
    Invoke-TestProgram $ff @('-loglevel','error','-y','-f','lavfi','-i','testsrc2=size=320x180:rate=30','-t','3','-c:v','libx264',$kaynak)
    Invoke-TestProgram $ff @('-loglevel','error','-y','-f','lavfi','-i','sine=frequency=700','-t','1','-c:a','pcm_s16le',$ses)
    Invoke-TestProgram $AppExe @('--pencere-kontrol',(Join-Path $dir 'arayuz.txt'),'--ab-kaynak',$kaynak,'--kuyruk-kontrol')
    $arayuz = Get-Content (Join-Path $dir 'arayuz.txt') -Raw
    if($arayuz -notmatch 'Kararlılık: kayıt hatası'){throw 'Beş kararlılık denemesi tamamlanmadı'}
    if($arayuz -notmatch 'Dosya akışı: değişen kaynağı oku'){throw 'Kaynak, klasör, ses, ön ayar ve liste denemeleri tamamlanmadı'}
    if($arayuz -notmatch 'Kuyruk: kaydet' -or $arayuz -notmatch 'A/B: A' -or $arayuz -notmatch 'A/B aynı kodlayıcı: A'){throw 'A/B veya kuyruk sınaması tamamlanmadı'}
    foreach($codec in 'X264','X265','Kopyala'){
        $dest=Join-Path $dir $codec
        $args2=@($kaynak,$dest,'--ses',$ses,'--ayarla',"Video.Kodlayici=$codec",'--ayarla','Video.Hevc10Bit=True')
        if($codec -ne 'Kopyala'){$args2+=@('--ayarla','Video.HedefMb=1')}
        if($codec -eq 'X265'){$args2+=@('--ayarla','Video.X265.Mod=IkiGecis','--ayarla','Video.X265.OnAyar=fast','--ayarla','Video.X265.AqModu=3','--ayarla','Video.X265.UyarlamaliB=2','--ayarla','Video.X265.BPiramit=True','--ayarla','Video.X265.QpMin=9','--ayarla','Video.X265.QpMax=47','--ayarla','Video.X265.CbQpOfseti=-2','--ayarla','Video.X265.DeblockTc=-2','--ayarla','Video.X265.DeblockBeta=1')}
        Invoke-TestProgram $SmokeExe $args2
        $f=Get-ChildItem $dest -File|Sort-Object LastWriteTime -Descending|Select-Object -First 1
        if(!$f -or $f.Length -gt 1000000){throw "Boyut: $codec"}
        $m= (& $fp -v error -show_streams -of json $f.FullName |Out-String|ConvertFrom-Json).streams
        $v=$m|Where-Object codec_type -eq video
        $a=$m|Where-Object codec_type -eq audio
        if(!$v -or !$a -or $a.codec_name -ne 'aac' -or [Math]::Abs([double]::Parse($a.duration,[cultureinfo]::InvariantCulture)-3) -gt .1){throw "Ses süresi / biçimi: $codec"}
        if($codec -eq 'X265' -and ($v.codec_name -ne 'hevc' -or $v.pix_fmt -ne 'yuv420p10le')){throw 'HEVC Main 10 eksik'}
        if($codec -eq 'X265' -and ($v.color_primaries -ne 'bt709' -or $v.color_transfer -ne 'bt709' -or $v.color_space -ne 'bt709' -or $v.color_range -ne 'tv')){throw 'HEVC renk etiketi eksik'}
        if($codec -eq 'Kopyala'){
            $hash1=& $ff -loglevel error -i $kaynak -map 0:v:0 -c copy -f hash -
            $hash2=& $ff -loglevel error -i $f.FullName -map 0:v:0 -c copy -f hash -
            if(!$hash1 -or $hash1 -ne $hash2){throw 'Görüntü paketlerinin özeti değişti'}
        }
        Write-Output "$codec çalıştı, $($f.Length) bayt, ses $($a.duration) sn"
    }
    $ref = Join-Path $dir 'bt709-kayipsiz.mkv'
    Invoke-TestProgram $ff @('-v','error','-y','-f','lavfi','-i','testsrc2=size=384x216:rate=24','-t','2','-c:v','libx264','-pix_fmt','yuv420p10le','-color_range','tv','-colorspace','bt709','-color_trc','bt709','-color_primaries','bt709',$ref)
    $lossDir = Join-Path $dir 'kayipsiz-hevc'
    Invoke-TestProgram $SmokeExe @($ref,$lossDir,'--ayarla','Video.Kodlayici=X265','--ayarla','Video.X265.OnBit=True','--ayarla','Video.X265.Mod=Kayipsiz')
    $lossFile = Get-ChildItem $lossDir -File | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    $once = & $ff -v error -i $ref -map 0:v:0 -fps_mode passthrough -f hash -
    $sonra = & $ff -v error -i $lossFile.FullName -map 0:v:0 -fps_mode passthrough -f hash -
    if (!$once -or $once -ne $sonra) { throw 'Kayıpsız x265 çıktı kareleri kaynaktan farklı.' }
    Write-Output 'Kayıpsız x265 Main 10: çözülen kareler bit bit aynı.'
    if ($MedyaKontrolleri) { & $MedyaKontrolleri $SmokeExe $smokeMotor }
    if($Firewall){
        $paths=@($targets|ForEach-Object {$_.Substring(2).ToLowerInvariant()})
        # Olay erişimini ayrıca doğrula. Hiç bağlantı denemesi olmayan bir çalışmada olay filtresi boş dönebilir.
        $null = Get-WinEvent -ListLog Security -ErrorAction Stop
        $events=Get-WinEvent -FilterHashtable @{LogName='Security';Id=5156,5157;StartTime=$since} -ErrorAction SilentlyContinue
        $kontrolGoruldu = $false
        foreach($event in $events){
            $xml=[xml]$event.ToXml()
            $app=($xml.Event.EventData.Data|Where-Object Name -eq 'Application').'#text'
            $dst=($xml.Event.EventData.Data|Where-Object Name -eq 'DestAddress').'#text'
            if($event.Id -eq 5157 -and $dst -eq '192.0.2.1' -and $app -like '*\pwsh.exe'){ $kontrolGoruldu = $true }
            if($app -and @($paths|Where-Object {$app.EndsWith($_,[StringComparison]::OrdinalIgnoreCase)}).Count){throw "Ağ girişimi: $app olay $($event.Id)"}
        }
        if(!$kontrolGoruldu){throw 'Engellenen denetim bağlantısının 5157 olayı görülmedi.'}
        Write-Output 'Giden bağlantılar engelliyken pencere ve export testleri geçti. Denetim günlüğünde uygulama ve motorlarına ait bağlantı olayı yok.'
    }
} finally {
    foreach($rule in $rules){$rule|Remove-NetFirewallRule}
    # Engel sırasında önbelleğe giren olumsuz DNS yanıtları sonraki yükleme adımını düşürmesin (ENOTFOUND, 0.23.9).
    if($rules.Count){Clear-DnsClientCache -ErrorAction SilentlyContinue}
    $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = $oncekiBundle
}
