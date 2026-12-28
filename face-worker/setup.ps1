#requires -Version 5.1
<#
Smart X-Ray: local face worker setup for Windows PowerShell 5.1 or newer.

Creates a private Python environment and downloads the two pinned OpenCV Zoo
models into the target directory. It never calls a global pip and never changes
the Jellyfin configuration or service environment.
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [string]$Target = (Join-Path $env:ProgramData 'SmartXRay\face'),
    [string]$Python = ''
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
try {
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
} catch {
    # Newer runtimes negotiate TLS themselves.
}

function Stop-Setup([string]$Message) {
    throw $Message
}

function Get-PythonVersion([string]$Path) {
    # Windows PowerShell 5.1 strips embedded double quotes from native
    # arguments, so this expression deliberately contains no string literals.
    $text = & $Path -c 'import sys; print(sys.version_info[0], sys.version_info[1], sys.version_info[2], sep=chr(46))' 2>$null
    if ($LASTEXITCODE -ne 0 -or -not $text) { return $null }
    $line = @($text)[0]
    if ($null -eq $line) { return $null }
    return ("$line").Trim()
}

function Test-PythonVersion([string]$Version) {
    return ($Version -match '^3\.(10|11|12|13|14)\.')
}

function Find-Python([string]$Requested) {
    if ($Requested) {
        $candidate = $Requested
        if (-not (Test-Path -LiteralPath $candidate -PathType Leaf)) {
            $command = Get-Command $candidate -ErrorAction SilentlyContinue
            if ($command -and $command.Source) {
                $candidate = $command.Source
            } else {
                Stop-Setup "Python nicht gefunden: $Requested"
            }
        }
        $version = Get-PythonVersion $candidate
        if (-not $version) { Stop-Setup "Python konnte nicht gestartet werden: $candidate" }
        if (-not (Test-PythonVersion $version)) {
            Stop-Setup "Python $version wird nicht unterstuetzt. Erforderlich ist Python 3.10 bis 3.14."
        }
        return @{ Path = (Resolve-Path -LiteralPath $candidate).Path; Version = $version }
    }

    $candidates = New-Object System.Collections.Generic.List[string]
    foreach ($name in @('python.exe', 'python3.exe')) {
        $command = Get-Command $name -ErrorAction SilentlyContinue
        # Avoid the Microsoft Store alias stubs. A real interpreter can still
        # be supplied explicitly with -Python.
        if ($command -and $command.Source -and $command.Source -notmatch '\\WindowsApps\\') {
            $candidates.Add($command.Source)
        }
    }
    $launcher = Get-Command 'py.exe' -ErrorAction SilentlyContinue
    if ($launcher -and $launcher.Source -and $launcher.Source -notmatch '\\WindowsApps\\') {
        try {
            $resolved = & $launcher.Source -3 -c 'import sys; print(sys.executable)' 2>$null
            if ($LASTEXITCODE -eq 0 -and $resolved) {
                $line = @($resolved)[0]
                if ($line) { $candidates.Add(("$line").Trim()) }
            }
        } catch {
            # Try the remaining candidates and report a clear error below.
        }
    }
    foreach ($candidate in ($candidates | Select-Object -Unique)) {
        if (-not (Test-Path -LiteralPath $candidate -PathType Leaf)) { continue }
        $version = Get-PythonVersion $candidate
        if ($version -and (Test-PythonVersion $version)) {
            return @{ Path = $candidate; Version = $version }
        }
    }
    Stop-Setup "Keine geeignete Python-Installation (3.10 bis 3.14) gefunden. Python installieren oder den echten Interpreter mit -Python <Pfad> angeben."
}

function Get-VerifiedModel {
    param(
        [string]$Name,
        [string]$ExpectedSha256,
        [long]$ExpectedBytes,
        [string]$Url
    )
    $destination = Join-Path $models $Name
    if (Test-Path -LiteralPath $destination) {
        if (-not (Test-Path -LiteralPath $destination -PathType Leaf)) {
            Stop-Setup "Modellpfad ist keine regulaere Datei: $destination"
        }
        $existingHash = (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($existingHash -eq $ExpectedSha256) {
            Write-Host "Modell vorhanden und verifiziert: $Name"
            return
        }
        Stop-Setup "Vorhandenes Modell hat eine falsche Pruefsumme: $destination. Datei entfernen und erneut ausfuehren."
    }

    $temporary = Join-Path $models (".{0}.{1}.tmp" -f $Name, $PID)
    if (Test-Path -LiteralPath $temporary) {
        Remove-Item -LiteralPath $temporary -Force
    }
    Write-Host "Lade Modell: $Name ($ExpectedBytes Bytes) ..."
    try {
        $client = New-Object System.Net.WebClient
        try {
            $client.Headers.Add('User-Agent', 'SmartXRay-setup/0.2')
            $client.DownloadFile($Url, $temporary)
        } finally {
            $client.Dispose()
        }
        if (-not (Test-Path -LiteralPath $temporary -PathType Leaf)) {
            Stop-Setup "Download fehlgeschlagen: $Url"
        }
        $size = (Get-Item -LiteralPath $temporary).Length
        if ($size -ne $ExpectedBytes) {
            Stop-Setup "Unerwartete Groesse fuer $Name : $size statt $ExpectedBytes Bytes (LFS-Zeiger oder Fehlerseite?). Download verworfen."
        }
        $actualHash = (Get-FileHash -LiteralPath $temporary -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actualHash -ne $ExpectedSha256) {
            Stop-Setup "SHA-256 fuer $Name stimmt nicht. Download verworfen."
        }
        Move-Item -LiteralPath $temporary -Destination $destination -Force
        Write-Host "Modell verifiziert: $Name"
    } catch {
        if (Test-Path -LiteralPath $temporary) {
            Remove-Item -LiteralPath $temporary -Force -ErrorAction SilentlyContinue
        }
        throw
    }
}

try {
    if ([string]::IsNullOrWhiteSpace($Target)) { Stop-Setup "Kein Zielverzeichnis angegeben." }
    if (-not [IO.Path]::IsPathRooted($Target)) {
        Stop-Setup "Das Zielverzeichnis muss absolut sein: $Target"
    }
    $Target = [IO.Path]::GetFullPath($Target)
    if (Test-Path -LiteralPath $Target) {
        $targetItem = Get-Item -LiteralPath $Target -Force
        if (($targetItem.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            Stop-Setup "Das Zielverzeichnis darf kein symbolischer Link sein: $Target"
        }
    }
    if (Test-Path -LiteralPath $Target -PathType Leaf) {
        Stop-Setup "Das Ziel ist vorhanden, aber kein Verzeichnis: $Target"
    }
    if (-not (Test-Path -LiteralPath $Target)) {
        New-Item -ItemType Directory -Path $Target -Force | Out-Null
    }
    $models = Join-Path $Target 'models'
    if (-not (Test-Path -LiteralPath $models)) {
        New-Item -ItemType Directory -Path $models -Force | Out-Null
    }

    $here = $PSScriptRoot
    if (-not $here) { $here = Split-Path -Parent $MyInvocation.MyCommand.Definition }
    $worker = Join-Path $here 'worker.py'
    $requirements = Join-Path $here 'requirements.txt'
    if (-not (Test-Path -LiteralPath $worker -PathType Leaf)) {
        Stop-Setup "worker.py fehlt neben setup.ps1: $here"
    }
    if (-not (Test-Path -LiteralPath $requirements -PathType Leaf)) {
        Stop-Setup "requirements.txt fehlt neben setup.ps1: $here"
    }

    $pythonInfo = Find-Python $Python
    $pythonPath = $pythonInfo.Path
    Write-Host "Python: $($pythonInfo.Version) ($pythonPath)"

    $venv = Join-Path $Target 'venv'
    $venvPython = Join-Path $venv 'Scripts\python.exe'
    if (Test-Path -LiteralPath $venv) {
        if (-not (Test-Path -LiteralPath $venv -PathType Container)) {
            Stop-Setup "Der venv-Pfad ist vorhanden, aber kein Verzeichnis: $venv"
        }
        if (-not (Test-Path -LiteralPath $venvPython -PathType Leaf)) {
            Stop-Setup "Vorhandene venv ist unvollstaendig oder plattformfremd: $venv. Verzeichnis entfernen und erneut ausfuehren."
        }
        Write-Host "Verwende vorhandene venv: $venv"
    } else {
        Write-Host "Erstelle Python-venv in $venv ..."
        & $pythonPath -m venv $venv
        if ($LASTEXITCODE -ne 0) { Stop-Setup "venv konnte nicht erstellt werden." }
        if (-not (Test-Path -LiteralPath $venvPython -PathType Leaf)) {
            Stop-Setup "venv wurde erstellt, enthaelt aber keinen Python-Interpreter: $venv"
        }
    }

    $venvVersion = Get-PythonVersion $venvPython
    if (-not $venvVersion) { Stop-Setup "Der Python-Interpreter der venv konnte nicht gestartet werden." }
    if (-not (Test-PythonVersion $venvVersion)) {
        Stop-Setup "Die vorhandene venv verwendet Python $venvVersion und wird nicht unterstuetzt (erforderlich 3.10 bis 3.14)."
    }
    Write-Host "venv-Python: $venvVersion"

    & $venvPython -m pip --version | Out-Null
    if ($LASTEXITCODE -ne 0) {
        Stop-Setup "pip fehlt in der venv. Python-Installation mit venv/ensurepip pruefen und die venv neu anlegen."
    }
    Write-Host "Installiere gehashte Python-Abhaengigkeiten ..."
    & $venvPython -m pip install --disable-pip-version-check --no-input --require-hashes `
        --only-binary=:all: -r $requirements
    if ($LASTEXITCODE -ne 0) {
        Stop-Setup "Installation der Python-Abhaengigkeiten fehlgeschlagen (Netzwerk, Proxy oder Plattform pruefen)."
    }
    & $venvPython -m pip check | Out-Null
    if ($LASTEXITCODE -ne 0) { Stop-Setup "Die Abhaengigkeiten der venv sind inkonsistent (pip check)." }

    # The repository stores the ONNX files through Git LFS. GitHub's raw host
    # returns a short pointer file, so these media URLs are required. The commit
    # is pinned and both the exact byte count and SHA-256 are checked before
    # moving a download into place. A mismatch never leaves a partial model.
    $zooCommit = '48b10fa505aeb51fbd127fc60a5c660040e823b7'
    $zooBase = "https://media.githubusercontent.com/media/opencv/opencv_zoo/$zooCommit/models"
    Get-VerifiedModel -Name 'face_detection_yunet_2023mar.onnx' `
        -ExpectedSha256 '8f2383e4dd3cfbb4553ea8718107fc0423210dc964f9f4280604804ed2552fa4' `
        -ExpectedBytes 232589 `
        -Url "$zooBase/face_detection_yunet/face_detection_yunet_2023mar.onnx"
    Get-VerifiedModel -Name 'face_recognition_sface_2021dec.onnx' `
        -ExpectedSha256 '0ba9fbfa01b5270c96627c4ef784da859931e02f04419c829e83484087c34e79' `
        -ExpectedBytes 38696353 `
        -Url "$zooBase/face_recognition_sface/face_recognition_sface_2021dec.onnx"

    Write-Host "Pruefe Modelle und Worker ..."
    $payload = '{"portraits":[],"frames":[],"threshold":0.55,"margin":0.1}'
    $expected = '{"ok":true,"referenceCount":0,"frames":[]}'
    $response = $payload | & $venvPython -I -B -u $worker --models $models --threads 1 --memory-mb 512
    if ($LASTEXITCODE -ne 0) {
        Stop-Setup "Worker-Smoke-Test fehlgeschlagen. Python-/OpenCV-Installation und Modelle pruefen."
    }
    $responseText = (($response | Out-String).Trim())
    if ($responseText -ne $expected) {
        Stop-Setup "Worker-Smoke-Test lieferte eine unerwartete Antwort: $responseText"
    }

    Write-Host ""
    Write-Host "Einrichtung abgeschlossen."
    Write-Host "Ziel: $Target"
    Write-Host "Modelle: $models (SHA-256 geprueft)"
    Write-Host ""
    Write-Host "Naechste Schritte:"
    Write-Host "  1. SMARTXRAY_FACE_HOME fuer den Jellyfin-Dienst setzen (als Administrator):"
    Write-Host ('       setx /M SMARTXRAY_FACE_HOME "{0}"' -f $Target)
    Write-Host "  2. Den Jellyfin-Dienst neu starten (Dienstname z. B. JellyfinServer)."
    Write-Host "  3. Im Dashboard unter Plugins -> Smart X-Ray die lokale Gesichtserkennung"
    Write-Host "     aktivieren, speichern und 'Statistik aktualisieren' waehlen."
    Write-Host "  4. Einen Film oder eine Episode ohne Zeitachse pruefen; Details in docs/Gesichter.md."
    exit 0
} catch {
    [Console]::Error.WriteLine("Fehler: " + $_.Exception.Message)
    exit 1
}
