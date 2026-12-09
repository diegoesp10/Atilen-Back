# Abre Docker Desktop fuera de la capa virtual de las apps empaquetadas y sin el socket viejo del Secrets Engine.
# Claude y Codex son apps empaquetadas: lo que lanzan ve %LOCALAPPDATA% a través de su capa
# (%LOCALAPPDATA%\Packages\<app>\LocalCache\Local). Docker abierto desde ahí guarda su engine.sock en esa capa, y el
# filtro de la capa no deja abrir un socket AF_UNIX viejo (error 1920, «El sistema no tiene acceso al archivo»): tras un
# cierre sin su parada (apagar Windows con Docker abierto, un cierre forzado), Docker se cae al arrancar con
# «initializing Secrets Engine». Fuera de la capa el socket se abre y Docker lo aparta solo.
#   (sin parámetros)   si el motor ya responde, no hace nada. Si Docker está abierto pero caído por ese error (el
#                      diálogo «An unexpected error occurred»), lo cierra; cualquier otra caída la deja y la cuenta. Abre
#                      Docker con explorer.exe, que lo deja fuera de la capa aunque lo pida un agente, y espera al motor.
#                      Si el script corre fuera de la capa, antes aparta las carpetas docker-secrets-engine que tengan
#                      algo: la suya y las que dejaron las apps en su capa. Nunca «Reset to factory defaults».
#   -TimeoutSeconds N  espera máxima al motor (180 s por defecto).
#   -Notify            si falla, lo dice en una ventana (para el acceso del menú Inicio, que va sin consola).
#   -Install           crea en el menú Inicio «Abrir Docker Desktop (Atilen)», con el icono de Docker, que abre este
#                      script del repositorio.
#   -Uninstall         quita ese acceso.
# Lo que hace queda en %TEMP%\Atilen\docker-desktop.log (fuera de las capas). Los Start-Docker.ps1 lo usan si Docker no
# responde.
[CmdletBinding(DefaultParameterSetName = 'Start')]
param(
    [Parameter(ParameterSetName = 'Start')][ValidateRange(30, 900)][int]$TimeoutSeconds = 180,
    [Parameter(ParameterSetName = 'Start')][switch]$Notify,
    [Parameter(ParameterSetName = 'Install', Mandatory)][switch]$Install,
    [Parameter(ParameterSetName = 'Uninstall', Mandatory)][switch]$Uninstall
)
$ErrorActionPreference = 'Stop'

$dockerDir = Join-Path $env:ProgramFiles 'Docker\Docker'
$dockerExe = Join-Path $dockerDir 'Docker Desktop.exe'
$dockerCli = Join-Path $dockerDir 'resources\bin\docker.exe'
$desktopProcessNames = 'Docker Desktop', 'com.docker.backend', 'com.docker.build'
$secretsFolderName = 'docker-secrets-engine'
$secretsDir = Join-Path $env:LOCALAPPDATA $secretsFolderName
$appLayersPattern = Join-Path $env:LOCALAPPDATA 'Packages\*\LocalCache\Local'
$backendLog = Join-Path $env:LOCALAPPDATA 'Docker\log\host\com.docker.backend.exe.log'
$launcherLog = Join-Path $env:TEMP 'Atilen\docker-desktop.log'
$shortcutPath = Join-Path ([Environment]::GetFolderPath('Programs')) 'Abrir Docker Desktop (Atilen).lnk'
$backendLinePattern = '^\[(?<at>\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d{1,7})?)\d*Z\]\[com\.docker\.backend\.exe\] (?<message>.+)$'
$crashPattern = '^backend crashed[^:]*: (?<reason>.+)$'

function Write-Log([string]$Message, [ConsoleColor]$Color = [ConsoleColor]::Gray) {
    Write-Host $Message -ForegroundColor $Color
    try {
        New-Item -ItemType Directory -Force -Path (Split-Path $launcherLog) | Out-Null
        # Acotado: si pasa de 256 KB se queda con las últimas 1000 líneas.
        if ((Test-Path -LiteralPath $launcherLog) -and (Get-Item -LiteralPath $launcherLog).Length -gt 256KB) {
            $tail = Get-Content -LiteralPath $launcherLog -Tail 1000 -Encoding UTF8
            Set-Content -LiteralPath $launcherLog -Value $tail -Encoding UTF8
        }
        Add-Content -LiteralPath $launcherLog -Value ('{0:yyyy-MM-dd HH:mm:ss}  {1}' -f (Get-Date), $Message) -Encoding UTF8
    } catch {
        Write-Warning "No se pudo escribir en ${launcherLog}: $($_.Exception.Message)"
    }
}

# Dentro de la capa de una app, un fichero nuevo en %LOCALAPPDATA% acaba en su Packages\<app>\LocalCache\Local.
function Test-InsideAppLayer {
    $marker = 'atilen-probe-{0}.tmp' -f [guid]::NewGuid().ToString('N')
    $probe = Join-Path $env:LOCALAPPDATA $marker
    New-Item -ItemType File -Path $probe -Force | Out-Null
    try {
        return Test-Path -Path (Join-Path $appLayersPattern $marker)
    } finally {
        Remove-Item -LiteralPath $probe -Force -ErrorAction SilentlyContinue
    }
}

# Versión del motor si responde; $null si no (sus avisos van a stderr, que Windows PowerShell 5.1 convierte en errores
# con 'Stop').
function Get-EngineVersion {
    $ErrorActionPreference = 'Continue'
    $version = & $dockerCli version --format '{{.Server.Version}}' 2>$null
    if ($LASTEXITCODE -eq 0 -and $version) { return "$version".Trim() }
    return $null
}

function Get-DesktopProcess {
    return @(Get-Process -Name $desktopProcessNames -ErrorAction SilentlyContinue)
}

# Motivo de la caída del backend posterior a $SinceUtc según su registro, o $null si no se ha caído. Va con la hora
# exacta de cada línea y una caída seguida de otro arranque («running monitor») ya no cuenta: cerrar y abrir en el mismo
# segundo de la caída no debe confundirla con una nueva.
function Get-BackendCrash([datetime]$SinceUtc) {
    if (-not (Test-Path -LiteralPath $backendLog)) { return $null }
    $formats = [string[]]@('yyyy-MM-ddTHH:mm:ss.FFFFFFF', 'yyyy-MM-ddTHH:mm:ss')
    $styles = [Globalization.DateTimeStyles]'AssumeUniversal, AdjustToUniversal'
    $reason = $null
    foreach ($line in Get-Content -LiteralPath $backendLog -Tail 1000 -Encoding UTF8) {
        if ($line -notmatch $backendLinePattern) { continue }
        $message = $Matches['message']
        $at = [datetime]::ParseExact($Matches['at'], $formats, [Globalization.CultureInfo]::InvariantCulture, $styles)
        if ($at -le $SinceUtc) { continue }
        if ($message -eq 'running monitor') { $reason = $null }
        elseif ($message -match $crashPattern) { $reason = $Matches['reason'] }
    }
    return $reason
}

function Test-SecretsEngineCrash([string]$Reason) {
    return $Reason -match 'Secrets Engine'
}

function Assert-Recoverable([string]$Crash) {
    if (-not (Test-SecretsEngineCrash $Crash)) {
        throw "Docker Desktop se ha caído por otra causa (no se toca): $Crash"
    }
}

function Stop-DesktopProcess {
    $processes = Get-DesktopProcess
    if ($processes.Count -eq 0) { return }
    $processes | Stop-Process -Force -ErrorAction SilentlyContinue
    $processes | Wait-Process -Timeout 30 -ErrorAction SilentlyContinue
    if ((Get-DesktopProcess).Count -gt 0) { throw 'Docker Desktop no se ha cerrado en 30 s: ciérralo desde el administrador de tareas y vuelve a intentarlo.' }
    Write-Log 'Cerrado Docker Desktop, que se había caído.'
}

# La carpeta de Docker y las que dejaron en su capa las apps que lo abrieron.
function Get-SecretsFolder {
    $folders = @($secretsDir)
    $folders +=@(Get-Item -Path (Join-Path $appLayersPattern $secretsFolderName) -Force -ErrorAction SilentlyContinue | ForEach-Object FullName)
    return @($folders | Where-Object { Test-Path -LiteralPath $_ -PathType Container })
}

# Con Docker cerrado, lo que quede en esas carpetas es de una sesión anterior: se apartan (Docker crea la suya otra vez).
function Move-StaleSecretsFolder([string[]]$Folders) {
    foreach ($folder in $Folders) {
        if (@([IO.Directory]::GetFileSystemEntries($folder)).Count -eq 0) { continue }
        $staleName = '{0}.stale-{1:yyyyMMdd-HHmmss}' -f $secretsFolderName, (Get-Date)
        Rename-Item -LiteralPath $folder -NewName $staleName
        Write-Log "Apartado el socket viejo de Docker: $(Join-Path (Split-Path $folder) $staleName)" Yellow
    }
}

# Espera al motor desde $SinceUtc: $null si responde, el motivo si el backend se cae; falla al agotar el tiempo.
function Wait-Engine([datetime]$SinceUtc) {
    $deadline = [datetime]::UtcNow.AddSeconds($TimeoutSeconds)
    while ([datetime]::UtcNow -lt $deadline) {
        $version = Get-EngineVersion
        if ($version) {
            Write-Log "Docker listo (motor $version)." Green
            return $null
        }
        $crash = Get-BackendCrash $SinceUtc
        if ($crash) { return $crash }
        Start-Sleep -Seconds 2
    }
    throw "Docker Desktop no ha respondido en $TimeoutSeconds s. Mira el final de $backendLog."
}

function Start-DesktopSafely {
    $version = Get-EngineVersion
    if ($version) {
        Write-Log "Docker ya responde (motor $version)." Green
        return
    }

    $running = Get-DesktopProcess
    if ($running.Count -gt 0) {
        $sinceUtc = ($running | Measure-Object -Property StartTime -Minimum).Minimum.ToUniversalTime()
        $crash = Get-BackendCrash $sinceUtc
        if (-not $crash) {
            Write-Log 'Docker Desktop se está abriendo: se espera al motor.'
            $crash = Wait-Engine $sinceUtc
            if (-not $crash) { return }
        }
        Assert-Recoverable $crash
        Write-Log 'Docker Desktop está caído por el socket viejo: se cierra para abrirlo bien.' Yellow
        Stop-DesktopProcess
    }

    # Dentro de la capa, apartar carpetas es justo lo que falla: se deja a Docker, que fuera de ella lo hace solo.
    if (Test-InsideAppLayer) {
        Write-Log 'Lanzado desde una app empaquetada: Docker se abre fuera de su capa.'
    } else {
        Move-StaleSecretsFolder (Get-SecretsFolder)
    }

    $sinceUtc = [datetime]::UtcNow
    Start-Process -FilePath (Join-Path $env:SystemRoot 'explorer.exe') -ArgumentList "`"$dockerExe`""
    Write-Log 'Abriendo Docker Desktop…'
    $crash = Wait-Engine $sinceUtc
    if ($crash) {
        Assert-Recoverable $crash
        throw "Docker Desktop se ha caído otra vez por el socket del Secrets Engine. Mira el final de $backendLog."
    }
}

function Install-Launcher {
    $shell = New-Object -ComObject WScript.Shell
    try {
        $shortcut = $shell.CreateShortcut($shortcutPath)
        $shortcut.TargetPath = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
        $shortcut.Arguments = '-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "{0}" -Notify' -f $PSCommandPath
        $shortcut.WorkingDirectory = $PSScriptRoot
        $shortcut.IconLocation = "$dockerExe,0"
        $shortcut.WindowStyle = 7
        $shortcut.Description = 'Abre Docker Desktop sin el socket viejo del Secrets Engine'
        $shortcut.Save()
    } finally {
        [void][Runtime.InteropServices.Marshal]::ReleaseComObject($shell)
    }
    Write-Log "Instalado «$([IO.Path]::GetFileNameWithoutExtension($shortcutPath))» en el menú Inicio: abre $PSCommandPath." Green
}

function Uninstall-Launcher {
    if (Test-Path -LiteralPath $shortcutPath) { Remove-Item -LiteralPath $shortcutPath -Force }
    Write-Log 'Quitado el acceso del menú Inicio.' Green
}

try {
    switch ($PSCmdlet.ParameterSetName) {
        'Install' { Install-Launcher }
        'Uninstall' { Uninstall-Launcher }
        default { Start-DesktopSafely }
    }
} catch {
    Write-Log "Error: $($_.Exception.Message)" Red
    if ($Notify) {
        $shell = New-Object -ComObject WScript.Shell
        [void]$shell.Popup("$($_.Exception.Message)`n`nRegistro: $launcherLog", 0, 'Abrir Docker Desktop', 0x10)
        [void][Runtime.InteropServices.Marshal]::ReleaseComObject($shell)
    }
    throw
}
