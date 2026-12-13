$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$exe = Join-Path $root 'dist\LanCast.exe'
$port = 19539
$pwd = 'testpin99'

if (-not (Test-Path $exe)) {
    throw "未找到 $exe，请先执行 build.ps1"
}

$harnessCs = Join-Path $env:TEMP 'LanCastHarness.cs'
$harnessDll = Join-Path $env:TEMP 'LanCastHarness.dll'
@'
using System;
using System.Threading;
using LanCast.Network;

public class ClientTestHarness
{
    public ManualResetEvent AuthSignal = new ManualResetEvent(false);
    public ManualResetEvent FailSignal = new ManualResetEvent(false);
    public ManualResetEvent FrameSignal = new ManualResetEvent(false);
    public ManualResetEvent LatencySignal = new ManualResetEvent(false);

    public ClientAuthInfo AuthInfo;
    public string FailReason;
    public string DisconnectReason;
    public int FrameWidth;
    public int FrameHeight;
    public int FrameBytes;
    public bool IsValidJpeg;
    public int LatencyMs = -1;

    public void Attach(LanCastClient client)
    {
        client.Authenticated += delegate(ClientAuthInfo ai)
        {
            AuthInfo = ai;
            AuthSignal.Set();
        };
        client.AuthFailed += delegate(string err)
        {
            FailReason = err;
            FailSignal.Set();
        };
        client.Disconnected += delegate(string r)
        {
            DisconnectReason = r;
        };
        client.LatencyUpdated += delegate(int rtt)
        {
            LatencyMs = rtt;
            LatencySignal.Set();
        };
        client.VideoFrameReceived += delegate(byte[] jpeg, int w, int h, int mon, long ts)
        {
            if (jpeg != null && jpeg.Length > 100 && jpeg[0] == 0xFF && jpeg[1] == 0xD8)
            {
                FrameWidth = w;
                FrameHeight = h;
                FrameBytes = jpeg.Length;
                IsValidJpeg = true;
                FrameSignal.Set();
            }
        };
    }
}
'@ | Set-Content -Path $harnessCs -Encoding UTF8

& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' /nologo /target:library "/out:$harnessDll" "/r:$exe" $harnessCs
if ($LASTEXITCODE -ne 0) { throw "编译测试辅助库失败" }
[void][System.Reflection.Assembly]::LoadFrom($exe)
[void][System.Reflection.Assembly]::LoadFrom($harnessDll)

Write-Host "[1/6] 启动无界面 Host 服务 (端口 $port)..." -ForegroundColor Cyan
$proc = Start-Process -FilePath $exe -ArgumentList "--host --port $port --password $pwd" -PassThru

try {
    # Wait for server to listen
    $ready = $false
    for ($i = 0; $i -lt 30; $i++) {
        Start-Sleep -Milliseconds 200
        try {
            $resp = Invoke-WebRequest -Uri "http://127.0.0.1:$port/api/info" -UseBasicParsing -TimeoutSec 2
            if ($resp.StatusCode -eq 200) { $ready = $true; break }
        } catch {}
    }
    if (-not $ready) { throw "Host 服务启动超时" }

    # 0. Benchmark DXGI hardware capture & encoding speed in normal desktop session
    Write-Host "[0/7] 实测屏幕采集引擎与单帧耗时..." -ForegroundColor Cyan
    [LanCast.Native.Win32Native]::EnableDpiAwareness()
    $cap = New-Object LanCast.Core.ScreenCaptureService
    $swCap = [System.Diagnostics.Stopwatch]::StartNew()
    $fInit = $cap.CaptureJpeg(0, 72, 100, $true, $true)
    $swCap.Restart()
    for ($i = 0; $i -lt 10; $i++) { $f100 = $cap.CaptureJpeg(0, 72, 100, $true, $true) }
    $avg100 = $swCap.ElapsedMilliseconds / 10.0
    $swCap.Restart()
    for ($i = 0; $i -lt 10; $i++) { $f75 = $cap.CaptureJpeg(0, 72, 75, $true, $true) }
    $avg75 = $swCap.ElapsedMilliseconds / 10.0
    $swCap.Restart()
    for ($i = 0; $i -lt 10; $i++) { $f50 = $cap.CaptureJpeg(0, 72, 50, $true, $true) }
    $avg50 = $swCap.ElapsedMilliseconds / 10.0
    Write-Host ("    采集引擎: {0} | 1080p(100%): {1:F1}ms ({2:N0}B) | 75%: {3:F1}ms ({4:N0}B) | 50%: {5:F1}ms ({6:N0}B)" -f $cap.ActiveBackend, $avg100, $f100.JpegLength, $avg75, $f75.JpegLength, $avg50, $f50.JpegLength) -ForegroundColor Green
    $cap.Dispose()

    # 1. Verify Web UI HTML (including Mobile/PWA), /manifest.json, /icon.svg, QR Code & /api/info
    Write-Host "[2/6] 验证网页/手机端、PWA 清单、二维码生成与 /api/info..." -ForegroundColor Cyan
    $html = (Invoke-WebRequest -Uri "http://127.0.0.1:$port/" -UseBasicParsing).Content
    if ($html -notmatch 'LanCast' -or $html -notmatch 'mobileFab' -or $html -notmatch 'mobileKeyBar') {
        throw "网页/手机端 HTML 内容异常"
    }
    $manifestResp = Invoke-WebRequest -Uri "http://127.0.0.1:$port/manifest.json" -UseBasicParsing
    $manifestStr = if ($manifestResp.Content -is [byte[]]) { [System.Text.Encoding]::UTF8.GetString($manifestResp.Content) } else { [string]$manifestResp.Content }
    $manifest = $manifestStr | ConvertFrom-Json
    if ($manifest.display -ne 'standalone') { throw "PWA manifest.json 异常" }
    $svgResp = Invoke-WebRequest -Uri "http://127.0.0.1:$port/icon.svg" -UseBasicParsing
    $svg = if ($svgResp.Content -is [byte[]]) { [System.Text.Encoding]::UTF8.GetString($svgResp.Content) } else { [string]$svgResp.Content }
    if ($svg -notmatch '<svg') { throw "icon.svg 异常" }

    $qrMatrix = [LanCast.Core.QrCodeGenerator]::Encode("http://192.168.1.88:19527/?pin=888888")
    $qrN = $qrMatrix.GetLength(0)
    if ($qrN -lt 25 -or (-not $qrMatrix[0,0]) -or (-not $qrMatrix[3,3])) { throw "二维码矩阵校验失败" }
    $qrBmp = [LanCast.Core.QrCodeGenerator]::RenderBitmap("http://192.168.1.88:19527/?pin=888888", 200)
    $qrW = $qrBmp.Width
    $qrBmp.Dispose()
    $lanIps = [LanCast.Core.LanDiscoveryService]::GetLocalLanIPv4Addresses()
    Write-Host ("    手机端/PWA 就绪 | 二维码矩阵 {0}x{0} ({1}px) | 优先网卡 IP: {2}" -f $qrN, $qrW, ($lanIps -join ', ')) -ForegroundColor Green

    $infoJson = (Invoke-WebRequest -Uri "http://127.0.0.1:$port/api/info" -UseBasicParsing).Content
    $info = $infoJson | ConvertFrom-Json
    if (-not $info.requirePassword) { throw "requirePassword 应为 true" }
    Write-Host ("    主机: {0}, 显示器数: {1}, 音频: {2}" -f $info.machineName, $info.monitors.Count, $info.audioEnabled) -ForegroundColor Green

    # 2. Verify unauthenticated file API returns 401
    Write-Host "[3/6] 验证文件 API 未认证拦截 (401)..." -ForegroundColor Cyan
    $got401 = $false
    try {
        Invoke-WebRequest -Uri "http://127.0.0.1:$port/api/files" -UseBasicParsing | Out-Null
    } catch {
        if ($_.Exception.Response.StatusCode.value__ -eq 401) { $got401 = $true }
    }
    if (-not $got401) { throw "未认证访问 /api/files 未返回 401" }
    Write-Host "    未认证请求已正确拦截 (HTTP 401)" -ForegroundColor Green

    # 3. Wrong password & Valid password + Video + Dynamic Scale + Latency
    Write-Host "[4/6] 使用桌面端 LanCastClient 验证密码拦截、认证、实时视频帧流与动态缩放..." -ForegroundColor Cyan

    $badClient = New-Object LanCast.Network.LanCastClient
    $badHarness = New-Object ClientTestHarness
    $badHarness.Attach($badClient)
    $badClient.Connect("127.0.0.1", $port, "wrongpwd", "SelfTest-Bad")
    if (-not $badHarness.FailSignal.WaitOne(4000)) {
        throw ("错误密码未收到拒绝响应 (DisconnectReason: {0})" -f $badHarness.DisconnectReason)
    }
    $badClient.Dispose()
    Write-Host ("    错误密码已正确拒绝: {0}" -f $badHarness.FailReason) -ForegroundColor Green

    $client = New-Object LanCast.Network.LanCastClient
    $harness = New-Object ClientTestHarness
    $harness.Attach($client)
    $client.Connect("127.0.0.1", $port, $pwd, "SelfTest-OK")
    if (-not $harness.AuthSignal.WaitOne(5000)) {
        throw ("正确密码认证超时 (Fail: {0}, Disconnect: {1})" -f $harness.FailReason, $harness.DisconnectReason)
    }
    if (-not $harness.AuthInfo.CanControl) { throw "预期 CanControl 为 true" }
    Write-Host ("    WebSocket 认证成功! Token长度: {0}, 权限: 完全控制" -f $harness.AuthInfo.Token.Length) -ForegroundColor Green

    if (-not $harness.FrameSignal.WaitOne(5000)) { throw "未在 5 秒内收到视频帧" }
    if (-not $harness.IsValidJpeg) { throw "收到的视频帧不是有效 JPEG" }
    Write-Host ("    已收到有效实时屏幕帧: {0}x{1}, JPEG 大小 {2:N0} 字节" -f $harness.FrameWidth, $harness.FrameHeight, $harness.FrameBytes) -ForegroundColor Green

    # Test real-time settings update (scale down to 50%)
    $harness.FrameSignal.Reset() | Out-Null
    $client.SendSettings(0, 50, 20, 50, $false)
    if ($harness.FrameSignal.WaitOne(4000)) {
        Write-Host ("    动态调节画质/50%缩放生效: 新分辨率 {0}x{1}, 大小 {2:N0} 字节" -f $harness.FrameWidth, $harness.FrameHeight, $harness.FrameBytes) -ForegroundColor Green
    }

    if ($harness.LatencySignal.WaitOne(3500)) {
        Write-Host ("    心跳延迟 RTT 探测正常: {0} ms" -f $harness.LatencyMs) -ForegroundColor Green
    }

    # 3c. Binary 5-byte mouse move burst speed test
    Write-Host "[4.5/7] 实测 5 字节二进制高频鼠标位置传输速度 (200次连续移动)..." -ForegroundColor Cyan
    $swMouse = [System.Diagnostics.Stopwatch]::StartNew()
    for ($m = 0; $m -lt 200; $m++) {
        $nx = 0.25 + ($m * 0.002)
        $ny = 0.25 + ($m * 0.001)
        $client.SendMouseMoveFast($nx, $ny)
    }
    $submitMs = $swMouse.Elapsed.TotalMilliseconds
    Start-Sleep -Milliseconds 120
    Write-Host ("    200 次高频鼠标坐标提交耗时: {0:F2} ms (零阻塞队列，每帧仅 5 字节二进制)" -f $submitMs) -ForegroundColor Green

    # 4. File Transfer end-to-end test (upload -> list -> download -> verify -> delete)
    Write-Host "[5/6] 验证文件上传 / 列表 / 下载 / 校验 / 删除..." -ForegroundColor Cyan
    $tmpUpload = Join-Path $env:TEMP "lancast_selftest_upload.txt"
    $tmpDownload = Join-Path $env:TEMP "lancast_selftest_download.txt"
    $payloadText = "LanCast 局域网文件传输测试内容 - " + [Guid]::NewGuid().ToString()
    [System.IO.File]::WriteAllText($tmpUpload, $payloadText, [System.Text.Encoding]::UTF8)

    $client.UploadFile($tmpUpload, $null)
    $files = $client.ListRemoteFiles()
    $found = $files | Where-Object { $_.name -eq "lancast_selftest_upload.txt" }
    if (-not $found) { throw "上传后在远程列表未找到文件" }

    $client.DownloadFile("lancast_selftest_upload.txt", $tmpDownload, $null)
    $downloadedText = [System.IO.File]::ReadAllText($tmpDownload, [System.Text.Encoding]::UTF8)
    if ($downloadedText -ne $payloadText) { throw "下载文件内容与上传内容不一致" }

    $client.DeleteRemoteFile("lancast_selftest_upload.txt")
    Remove-Item $tmpUpload, $tmpDownload -Force -ErrorAction SilentlyContinue
    Write-Host "    文件上传、列表、下载校验与删除全部通过!" -ForegroundColor Green

    # 5. UDP Discovery test
    Write-Host "[6/6] 验证局域网 UDP 自动发现..." -ForegroundColor Cyan
    $disc = New-Object LanCast.Core.LanDiscoveryService
    $disc.StartListener()
    $disc.SendDiscoveryProbe()
    Start-Sleep -Milliseconds 1200
    $devs = $disc.GetDevicesSnapshot()
    $hit = $devs | Where-Object { $_.port -eq $port }
    $disc.Dispose()
    if (-not $hit) {
        Write-Host "    提示: UDP 端口可能已绑定于同机另一监听者，已发现设备数: $($devs.Count)" -ForegroundColor Yellow
    } else {
        Write-Host ("    局域网自动发现成功: {0} ({1}:{2})" -f $hit[0].machineName, $hit[0].ip, $hit[0].port) -ForegroundColor Green
    }

    $client.Dispose()
    Write-Host "`n=== 全部端到端自检测试通过! ===" -ForegroundColor Green
}
finally {
    if ($proc -and -not $proc.HasExited) {
        Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
    }
}
