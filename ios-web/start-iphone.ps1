param(
  [int]$Port = 5188
)

$ErrorActionPreference = 'Stop'
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $scriptDir

$ip = (Get-NetIPAddress -AddressFamily IPv4 |
  Where-Object {
    $_.IPAddress -notlike '127.*' -and
    $_.IPAddress -notlike '169.254.*' -and
    $_.InterfaceAlias -notlike '*VMware*' -and
    $_.InterfaceAlias -notlike '*Virtual*' -and
    $_.InterfaceAlias -notlike '*Loopback*' -and
    $_.InterfaceAlias -notlike '*vEthernet*'
  } |
  Sort-Object -Property InterfaceMetric |
  Select-Object -First 1 -ExpandProperty IPAddress)

if (-not $ip) {
  $ip = (Get-NetIPAddress -AddressFamily IPv4 |
    Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*' } |
    Select-Object -First 1 -ExpandProperty IPAddress)
}

$url = "http://${ip}:${Port}"
Write-Host ""
Write-Host "  ================================================" -ForegroundColor Cyan
Write-Host "   DayNew iOS 端真机实测服务" -ForegroundColor White
Write-Host "   iPhone Safari 打开: $url" -ForegroundColor Green
Write-Host "   打开后点击底部「分享」->「添加到主屏幕」即可全屏体验" -ForegroundColor Gray
Write-Host "  ================================================" -ForegroundColor Cyan
Write-Host ""

if (Test-Path (Join-Path $scriptDir 'node_modules\qrcode')) {
  node -e "import('qrcode').then(q => q.default.toString('$url', { type: 'terminal', small: true }).then(console.log))"
}

npm.cmd run dev -- --host 0.0.0.0 --port $Port
