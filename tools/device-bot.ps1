$ErrorActionPreference = 'Stop'

$body = $env:ISSUE_BODY
if ([string]::IsNullOrWhiteSpace($body)) { exit 0 }

$bt = [char]96
$catalogPath = Join-Path (Get-Location) 'devices.json'
$catalog = Get-Content $catalogPath -Raw -Encoding UTF8 | ConvertFrom-Json

# Extract SELECTED VID:PID lines from sanitized SoG's Device Report (or fallback to any known vendor VID:PID)
$selectedMatches = [regex]::Matches($body, '\[SELECTED\]\s+([0-9A-Fa-f]{4}):([0-9A-Fa-f]{4})\s*\|\s*([^|\r\n]+)')
if ($selectedMatches.Count -eq 0) {
    $selectedMatches = [regex]::Matches($body, '\b(1038|046D|054C|1532|1B1C|03F0|0951):([0-9A-Fa-f]{4})\b(?:\s*\|\s*([^|\r\n]+))?')
}

# Extract optional user-reported battery % for byte-offset correlation on unknown devices
$pctMatch = [regex]::Match($body, 'Vendor App Battery=(\d{1,3})%')
$reportedPct = if ($pctMatch.Success) { [int]$pctMatch.Groups[1].Value } else { -1 }

$lines = New-Object System.Collections.Generic.List[string]
$lines.Add("### 🤖 SoG's Otomatik Cihaz Analizi")
$lines.Add("")

if ($selectedMatches.Count -eq 0) {
    $lines.Add("Raporda işlenebilir bir ${bt}VID:PID${bt} donanım kimliği bulunamadı. Lütfen uygulamadaki **Ayarlar → Genel → Gelişmiş → Cihaz bildir** sihirbazının ürettiği raporu eksiksiz yapıştırın.")
    [System.IO.File]::WriteAllText((Join-Path (Get-Location) 'bot-comment.md'), ($lines -join "`n"), (New-Object System.Text.UTF8Encoding($false)))
    exit 0
}

$addedAny = $false
$addedLabels = New-Object System.Collections.Generic.List[string]

foreach ($m in $selectedMatches) {
    $vid = $m.Groups[1].Value.ToUpperInvariant()
    $pidHex = $m.Groups[2].Value.ToUpperInvariant()
    $hwId = "${vid}:${pidHex}"
    $name = if ($m.Groups.Count -ge 4 -and -not [string]::IsNullOrWhiteSpace($m.Groups[3].Value)) { $m.Groups[3].Value.Trim() } else { "Device $hwId" }

    # Check if already present in devices.json
    $alreadySs = $vid -eq '1038' -and ($catalog.steelseries | Where-Object { $_.pids -contains $pidHex }).Count -gt 0
    $alreadyLogi = $vid -eq '046D' -and (($catalog.logitechReceivers.PSObject.Properties.Name -contains $pidHex) -or ($catalog.logitechHeadsets | Where-Object { $_.pid -eq $pidHex }).Count -gt 0)

    if ($alreadySs -or $alreadyLogi) {
        $lines.Add("- **${hwId} (${bt}${name}${bt})**: Bu donanım kimliği zaten ${bt}devices.json${bt} kataloğunda destekleniyor! Uygulamayı açıp güncel kataloğun senkronize olmasını beklemeniz yeterli.")
        continue
    }

    if ($vid -eq '1038') {
        $lower = $name.ToLowerInvariant()
        $proto = $null
        $kind = 'Mouse'
        $iface = 3
        $page = '0000'
        $conn = 'Dongle'
        if ($lower -match 'aerox|prime') {
            $proto = if ($lower -match 'wired') { 'aerox_wired' } else { 'aerox_dongle' }
            $conn = if ($lower -match 'wired') { 'Wired' } else { 'Dongle' }
        } elseif ($lower -match 'rival') {
            $proto = 'rival'
        } elseif ($lower -match 'nova\s*3|nova\s*5') {
            $proto = 'nova5'; $kind = 'Headset'; $page = 'FFC0'
        } elseif ($lower -match 'nova\s*7') {
            $proto = 'nova7'; $kind = 'Headset'; $page = 'FFC0'
        }

        if ($proto) {
            $slug = ($lower -replace '[^a-z0-9]+', '-').Trim('-')
            $entry = [ordered]@{
                canonicalKey = "steelseries:$slug"
                name = $name
                pids = @($pidHex)
                interfaceIndex = $iface
                usagePage = $page
                protocol = $proto
                kind = $kind
                connection = $conn
            }
            $catalog.steelseries += [pscustomobject]$entry
            $addedAny = $true
            $addedLabels.Add("$name ($hwId)")
            $lines.Add("- **${hwId} (${bt}${name}${bt})**: Bilinen **SteelSeries (${bt}${proto}${bt})** protokol ailesiyle eşleşti → ${bt}devices.json${bt} güncellemesi için hazır **Pull Request** açıldı!")
            continue
        }
    }

    $hasDeviceFf00 = [regex]::IsMatch($body, "(?im)$([regex]::Escape($hwId))[^\r\n]*UsagePage=0xFF00")
    if ($vid -eq '046D' -and $hasDeviceFf00) {
        $catalog.logitechReceivers | Add-Member -NotePropertyName $pidHex -NotePropertyValue 'Lightspeed' -Force
        $addedAny = $true
        $addedLabels.Add("$name ($hwId)")
        $lines.Add("- **${hwId} (${bt}${name}${bt})**: **Logitech HID++ 2.0 (${bt}0xFF00${bt})** alıcısı tespit edildi → ${bt}devices.json${bt} güncellemesi için hazır **Pull Request** açıldı!")
        continue
    }

    # Unknown protocol: correlate passive SAMPLE hex packets against reported battery %
    $lines.Add("- **${hwId} (${bt}${name}${bt})**: Henüz yerleşik bir marka protokolüyle eşleşmedi — geliştirici incelemesi gerekiyor.")
    if ($reportedPct -ge 0 -and $reportedPct -le 100) {
        $hexByte = $reportedPct.ToString('X2')
        $sampleHits = [regex]::Matches($body, "SAMPLE:[^\r\n]*$hexByte[^\r\n]*")
        if ($sampleHits.Count -gt 0) {
            $lines.Add("  - Bildirilen pil ${bt}%${reportedPct}${bt} (${bt}0x${hexByte}${bt}) değeri **$($sampleHits.Count)** pasif HID paket örneğinde tespit edildi (protokol analizine hazır).")
        }
    }
}

if ($addedAny) {
    $catalog.catalogVersion = [int]$catalog.catalogVersion + 1
    $catalog.updatedUtc = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
    $jsonOut = $catalog | ConvertTo-Json -Depth 6
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($catalogPath, $jsonOut + "`n", $utf8NoBom)

    if ($env:GITHUB_OUTPUT) {
        $outText = "pr_ready=true`ndevice_label=$($addedLabels -join ', ')`n"
        [System.IO.File]::AppendAllText($env:GITHUB_OUTPUT, $outText, $utf8NoBom)
    }
}

$lines.Add("")
$lines.Add("*(Bu analiz otomatik oluşturuldu. Pull Request tek tıkla onaylandığında tüm SoG's kullanıcıları yeni ${bt}.exe${bt} indirmeden güncel cihaz listesini otomatik alacaktır.)*")
[System.IO.File]::WriteAllText((Join-Path (Get-Location) 'bot-comment.md'), ($lines -join "`n"), (New-Object System.Text.UTF8Encoding($false)))
