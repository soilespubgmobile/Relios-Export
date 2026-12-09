param([Parameter(Mandatory)][string]$AppExe, [Parameter(Mandatory)][string]$SmokeExe, [Parameter(Mandatory)][string]$RunDir, [switch]$Firewall)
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
$rapor = Join-Path $dir 'motor.txt'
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
$rules = @()
try {
    if($Firewall){
        # Sadece bu iş için oluşturulan geçici GitHub Windows makinesinde çalışır.
        if ($env:GITHUB_ACTIONS -ne 'true') {throw 'Güvenlik duvarı deneyi GitHub test makinesine özeldir.'}
        Set-NetFirewallProfile -Profile Domain,Private,Public -Enabled True
        $group = 'ReliosOffline-'  + [Guid]::NewGuid().ToString('N')
        foreach($prog in $targets){
            $rules += New-NetFirewallRule -DisplayName $group -Direction Outbound -Program $prog -Action Block -Profile Any
        }
        $aktif = Get-NetFirewallRule -PolicyStore ActiveStore -DisplayName $group |Where-Object {$_.Enabled -eq 'True' -and $_.Action -eq 'Block'}
        if(@($aktif).Count -ne $targets.Count){throw 'Giden bağlantı engelleri doğrulanamadı'}
        if(@(Get-NetFirewallProfile -PolicyStore ActiveStore |Where-Object {!$_.Enabled}).Count){throw 'Windows güvenlik duvarı profili kapalı'}
        auditpol /set '/subcategory:{0CCE9226-69AE-11D9-BED3-505054503030}' /success:enable /failure:enable | Out-Host
        if($LASTEXITCODE -ne 0){throw 'Bağlantı denetimi etkinleştirilemedi'}
        $since = Get-Date
    }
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
    Invoke-TestProgram $AppExe @('--pencere-kontrol',(Join-Path $dir 'arayuz.txt'),'--ab-kaynak',$kaynak)
    foreach($codec in 'X264','X265','Kopyala'){
        $dest=Join-Path $dir $codec
        $args2=@($kaynak,$dest,'--ses',$ses,'--ayarla',"Video.Kodlayici=$codec",'--ayarla','Video.Hevc10Bit=True')
        if($codec -ne 'Kopyala'){$args2+=@('--ayarla','Video.HedefMb=1')}
        Invoke-TestProgram $SmokeExe $args2
        $f=Get-ChildItem $dest -File|Sort-Object LastWriteTime -Descending|Select-Object -First 1
        if(!$f -or $f.Length -gt 1000000){throw "Boyut: $codec"}
        $m= (& $fp -v error -show_streams -of json $f.FullName |Out-String|ConvertFrom-Json).streams
        $v=$m|Where-Object codec_type -eq video
        $a=$m|Where-Object codec_type -eq audio
        if(!$v -or !$a -or $a.codec_name -ne 'aac' -or [Math]::Abs([double]::Parse($a.duration,[cultureinfo]::InvariantCulture)-3) -gt .1){throw "Ses süresi / biçimi: $codec"}
        if($codec -eq 'X265' -and ($v.codec_name -ne 'hevc' -or $v.pix_fmt -ne 'yuv420p10le')){throw 'HEVC Main 10 eksik'}
        if($codec -eq 'Kopyala'){
            $hash1=& $ff -loglevel error -i $kaynak -map 0:v:0 -c copy -f hash -
            $hash2=& $ff -loglevel error -i $f.FullName -map 0:v:0 -c copy -f hash -
            if(!$hash1 -or $hash1 -ne $hash2){throw 'Görüntü paketlerinin özeti değişti'}
        }
        Write-Output "$codec çalıştı, $($f.Length) bayt, ses $($a.duration) sn"
    }
    if($Firewall){
        $paths=@($targets|ForEach-Object {$_.Substring(2).ToLowerInvariant()})
        # Olay erişimini ayrıca doğrula. Hiç bağlantı denemesi olmayan bir çalışmada olay filtresi boş dönebilir.
        $null = Get-WinEvent -ListLog Security -ErrorAction Stop
        $events=Get-WinEvent -FilterHashtable @{LogName='Security';Id=5156,5157;StartTime=$since} -ErrorAction SilentlyContinue
        foreach($event in $events){
            $xml=[xml]$event.ToXml()
            $app=($xml.Event.EventData.Data|Where-Object Name -eq 'Application').'#text'
            if($app -and @($paths|Where-Object {$app.EndsWith($_,[StringComparison]::OrdinalIgnoreCase)}).Count){throw "Ağ girişimi: $app olay $($event.Id)"}
        }
        Write-Output 'Giden bağlantılar engelliyken pencere ve export testleri geçti. Denetim günlüğünde uygulama ve motorlarına ait bağlantı olayı yok.'
    }
} finally {foreach($rule in $rules){$rule|Remove-NetFirewallRule}}
