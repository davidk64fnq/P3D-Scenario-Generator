[CmdletBinding()]
param(
    [string]$OutputPath = ".\Resources\JSON\airport_status.json",
    [string]$AptBaseCsvPath = "",
    [string]$OurAirportsCsvPath = ""
)

$ErrorActionPreference = "Stop"
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

function Normalize-Code([object]$Value) {
    if ($null -eq $Value) { return "" }
    return $Value.ToString().Trim().ToUpperInvariant()
}

function Resolve-AbsoluteUrl([string]$BaseUrl, [string]$Href) {
    $baseUri = New-Object System.Uri $BaseUrl
    $resolvedUri = New-Object System.Uri ($baseUri, $Href)
    return $resolvedUri.AbsoluteUri
}

$tempDir = Join-Path ([System.IO.Path]::GetTempPath()) ("p3d_airport_status_" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $tempDir -Force | Out-Null

try {
    # 1. Obtain FAA NASR APT_BASE.csv
    if ([string]::IsNullOrWhiteSpace($AptBaseCsvPath)) {
        Write-Host "Discovering current FAA 28-Day NASR APT CSV download URL..."
        $nasrIndexUrl = "https://www.faa.gov/air_traffic/flight_info/aeronav/aero_data/NASR_Subscription/"
        $indexPage = Invoke-WebRequest -Uri $nasrIndexUrl -UseBasicParsing

        $todayStr = (Get-Date).ToString("yyyy-MM-dd")
        $cycleCandidates = $indexPage.Links |
            Where-Object { $_.href -match "NASR_Subscription/(\d{4}-\d{2}-\d{2})" } |
            ForEach-Object {
                [PSCustomObject]@{
                    Date = $matches[1]
                    Href = $_.href
                }
            } |
            Sort-Object Date -Descending

        $selectedCycle = $cycleCandidates | Where-Object { $_.Date -le $todayStr } | Select-Object -First 1
        if (-not $selectedCycle) {
            $selectedCycle = $cycleCandidates | Select-Object -First 1
        }
        if (-not $selectedCycle) {
            throw "Could not locate current NASR subscription cycle link on $nasrIndexUrl"
        }

        $cycleLink = Resolve-AbsoluteUrl $nasrIndexUrl $selectedCycle.Href

        Write-Host "Fetching cycle page: $cycleLink"
        $cyclePage = Invoke-WebRequest -Uri $cycleLink -UseBasicParsing
        $aptZipHref = $cyclePage.Links |
            Where-Object { $_.href -match "APT_CSV\.zip(\?|$)" } |
            Select-Object -First 1 -ExpandProperty href

        if (-not $aptZipHref) {
            throw "Could not locate APT_CSV.zip link on $cycleLink"
        }

        $aptZipUrl = Resolve-AbsoluteUrl $cycleLink $aptZipHref

        $aptZipPath = Join-Path $tempDir "APT_CSV.zip"
        $aptExtractDir = Join-Path $tempDir "APT_CSV"
        Write-Host "Downloading FAA APT_CSV.zip from $aptZipUrl ..."
        Invoke-WebRequest -Uri $aptZipUrl -OutFile $aptZipPath -UseBasicParsing
        Expand-Archive -Path $aptZipPath -DestinationPath $aptExtractDir -Force

        $aptBaseFile = Get-ChildItem -Path $aptExtractDir -Filter "APT_BASE.csv" -Recurse | Select-Object -First 1
        if (-not $aptBaseFile) {
            throw "APT_BASE.csv was not found inside APT_CSV.zip."
        }
        $AptBaseCsvPath = $aptBaseFile.FullName
    }

    # 2. Obtain OurAirports airports.csv
    if ([string]::IsNullOrWhiteSpace($OurAirportsCsvPath)) {
        $OurAirportsCsvPath = Join-Path $tempDir "airports.csv"
        Write-Host "Downloading OurAirports airports.csv..."
        Invoke-WebRequest -Uri "https://ourairports.com/data/airports.csv" -OutFile $OurAirportsCsvPath -UseBasicParsing
    }

    # 3. Parse FAA APT_BASE.csv
    Write-Host "Parsing FAA APT_BASE.csv..."
    $faaActiveIds = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
    $faaClosedIds = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)

    Import-Csv -Path $AptBaseCsvPath | ForEach-Object {
        $status = Normalize-Code $_.ARPT_STATUS
        $arptId = Normalize-Code $_.ARPT_ID
        $icaoId = Normalize-Code $_.ICAO_ID

        if ($status -eq "O") {
            if ($arptId) { [void]$faaActiveIds.Add($arptId) }
            if ($icaoId) { [void]$faaActiveIds.Add($icaoId) }
        }
        elseif ($status -eq "CI" -or $status -eq "CP") {
            if ($arptId) { [void]$faaClosedIds.Add($arptId) }
            if ($icaoId) { [void]$faaClosedIds.Add($icaoId) }
        }
    }

    # 4. Parse OurAirports airports.csv
    Write-Host "Parsing OurAirports airports.csv..."
    $ourAirportsOpenIds = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
    $ourAirportsClosedIds = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)

    Import-Csv -Path $OurAirportsCsvPath | ForEach-Object {
        $row = $_
        $type = if ($null -ne $row.type) { $row.type.ToString().Trim().ToLowerInvariant() } else { "" }
        $codes = @()

        foreach ($col in @("ident", "icao_code", "gps_code", "local_code")) {
            if ($row.PSObject.Properties[$col]) {
                $val = Normalize-Code $row.$col
                if ($val) { $codes += $val }
            }
        }

        if ($type -eq "closed") {
            foreach ($code in $codes) { [void]$ourAirportsClosedIds.Add($code) }
        }
        else {
            foreach ($code in $codes) { [void]$ourAirportsOpenIds.Add($code) }
        }
    }

    # 5. Build final sets (never block any ID that is active in FAA NASR or open in OurAirports)
    $finalClosedSet = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
    foreach ($id in $faaClosedIds) {
        if (-not $faaActiveIds.Contains($id) -and -not $ourAirportsOpenIds.Contains($id)) {
            [void]$finalClosedSet.Add($id)
        }
    }
    foreach ($id in $ourAirportsClosedIds) {
        if (-not $faaActiveIds.Contains($id) -and -not $ourAirportsOpenIds.Contains($id)) {
            [void]$finalClosedSet.Add($id)
        }
    }

    $activeList = @($faaActiveIds | Sort-Object)
    $closedList = @($finalClosedSet | Sort-Object)

    $payload = [ordered]@{
        activeUsIds = $activeList
        closedIds   = $closedList
    }

    $resolvedOutput = if ([System.IO.Path]::IsPathRooted($OutputPath)) {
        $OutputPath
    } else {
        [System.IO.Path]::GetFullPath((Join-Path (Get-Location).Path $OutputPath))
    }

    $outDir = Split-Path -Path $resolvedOutput -Parent
    if ($outDir -and -not (Test-Path $outDir)) {
        New-Item -ItemType Directory -Path $outDir -Force | Out-Null
    }

    $json = $payload | ConvertTo-Json -Depth 3
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($resolvedOutput, $json, $utf8NoBom)

    Write-Host "Generated $resolvedOutput"
    Write-Host "  Active US IDs : $($activeList.Count)"
    Write-Host "  Closed IDs    : $($closedList.Count)"
}
finally {
    if (Test-Path $tempDir) {
        Remove-Item -Path $tempDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}