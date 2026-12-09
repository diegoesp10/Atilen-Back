# Abre Docker Desktop apartando antes el socket que deja un cierre sin su parada (apagar Windows con Docker abierto, un
# cierre forzado, un cuelgue). Ese engine.sock de %LOCALAPPDATA%\docker-secrets-engine no se puede abrir ni borrar
# (error 1920, «El sistema no tiene acceso al archivo») y Docker se cae al arrancar con «initializing Secrets Engine».
# Basta con apartar la carpeta, que Docker vuelve a crear. Nunca «Reset to factory defaults»: borra imágenes y volúmenes.
#   (sin parámetros)   si el motor ya responde, no hace nada. Si Docker está cerrado, aparta la carpeta, lo abre y espera
#                      al motor. Si está abierto pero caído por ese error (el diálogo «An unexpected error occurred»), lo
#                      cierra y hace lo mismo. Cualquier otra caída la deja como está y la cuenta.
#   -TimeoutSeconds N  espera máxima al motor (180 s por defecto).
#   -Notify            si falla, lo dice en una ventana (para el acceso del menú Inicio, que va sin consola).
#   -Install           copia el script a %LOCALAPPDATA%\Atilen y crea en el menú Inicio «Abrir Docker Desktop (Atilen)»,
#                      con el icono de Docker. Tras cambiar el script, -Install otra vez para poner al día la copia.
#   -Uninstall         quita el acceso y la copia.
# Lo que hace queda en %LOCALAPPDATA%\Atilen\docker-desktop.log. Los Start-Docker.ps1 lo usan si Docker no responde.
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
$secretsDir = Join-Path $env:LOCALAPPDATA 'docker-secrets-engine'
$backendLog = Join-Path $env:LOCALAPPDATA 'Docker\log\host\com.docker.backend.exe.log'
$toolsDir = Join-Path $env:LOCALAPPDATA 'Atilen'
$launcherLog = Join-Path $toolsDir 'docker-desktop.log'
$installedScript = Join-Path $toolsDir 'Start-DockerDesktop.ps1'
$shortcutPath = Join-Path ([Environment]::GetFolderPath('Programs')) 'Abrir Docker Desktop (Atilen).lnk'
$crashPattern = '^\[(?<at>\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d)[^\]]*\]\[com\.docker\.backend\.exe\] backend crashed[^:]*: (?<reason>.+)$'

function Write-Log([string]$Message, [ConsoleColor]$Color = [ConsoleColor]::Gray) {
    Write-Host $Message -ForegroundColor $Color
    try {
        New-Item -ItemType Directory -Force -Path $toolsDir | Out-Null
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

# Motivo de la última caída del backend desde $SinceUtc según su registro, o $null si no se ha caído.
function Get-BackendCrash([datetime]$SinceUtc) {
    if (-not (Test-Path -LiteralPath $backendLog)) { return $null }
    $reason = $null
    foreach ($line in Get-Content -LiteralPath $backendLog -Tail 1000 -Encoding UTF8) {
        if ($line -notmatch $crashPattern) { continue }
        $at = [datetime]::ParseExact($Matches['at'], 'yyyy-MM-ddTHH:mm:ss', [Globalization.CultureInfo]::InvariantCulture,
            [Globalization.DateTimeStyles]'AssumeUniversal, AdjustToUniversal')
        if ($at -ge $SinceUtc) { $reason = $Matches['reason'] }
    }
    return $reason
}

function Test-SecretsEngineCrash([string]$Reason) {
    return $Reason -match 'Secrets Engine'
}

function Stop-DesktopProcess {
    $processes = Get-DesktopProcess
    if ($processes.Count -eq 0) { return }
    $processes | Stop-Process -Force -ErrorAction SilentlyContinue
    $processes | Wait-Process -Timeout 30 -ErrorAction SilentlyContinue
    if ((Get-DesktopProcess).Count -gt 0) { throw 'Docker Desktop no se ha cerrado en 30 s: ciérralo desde el administrador de tareas y vuelve a intentarlo.' }
    Write-Log 'Cerrado Docker Desktop, que se había caído.'
}

# Con Docker cerrado, cualquier cosa que quede en la carpeta es de una sesión anterior.
function Move-StaleSecretsFolder {
    if (-not (Test-Path -LiteralPath $secretsDir)) { return }
    if (@([IO.Directory]::GetFileSystemEntries($secretsDir)).Count -eq 0) { return }
    $staleName = '{0}.stale-{1:yyyyMMdd-HHmmss}' -f (Split-Path $secretsDir -Leaf), (Get-Date)
    Rename-Item -LiteralPath $secretsDir -NewName $staleName
    Write-Log "Apartado el socket viejo de Docker a $staleName." Yellow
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

function Assert-Recoverable([string]$Crash) {
    if (-not (Test-SecretsEngineCrash $Crash)) {
        throw "Docker Desktop se ha caído por otra causa (no se toca): $Crash"
    }
}

function Start-DesktopSafely {
    $version = Get-EngineVersion
    if ($version) {
        Write-Log "Docker ya responde (motor $version)." Green
        return
    }

    $running = Get-DesktopProcess
    if ($running.Count -gt 0) {
        $sinceUtc = ($running | Measure-Object -Property StartTime -Minimum).Minimum.ToUniversalTime().AddSeconds(-5)
        $crash = Get-BackendCrash $sinceUtc
        if (-not $crash) {
            Write-Log 'Docker Desktop se está abriendo: se espera al motor.'
            $crash = Wait-Engine $sinceUtc
            if (-not $crash) { return }
        }
        Assert-Recoverable $crash
        Write-Log 'Docker Desktop está caído por el socket viejo: se cierra para apartarlo.' Yellow
        Stop-DesktopProcess
    }

    # Un segundo intento por si el primero coincide con otro cierre a medias.
    foreach ($attempt in 1..2) {
        Move-StaleSecretsFolder
        $sinceUtc = [datetime]::UtcNow.AddSeconds(-2)
        Start-Process -FilePath $dockerExe
        Write-Log 'Abriendo Docker Desktop…'
        $crash = Wait-Engine $sinceUtc
        if (-not $crash) { return }
        Assert-Recoverable $crash
        Write-Log "Se ha caído otra vez por el socket viejo (intento $attempt)." Yellow
        Stop-DesktopProcess
    }
    throw "Docker Desktop sigue cayéndose por el socket del Secrets Engine. Mira el final de $backendLog."
}

function Install-Launcher {
    New-Item -ItemType Directory -Force -Path $toolsDir | Out-Null
    if ($PSCommandPath -ne $installedScript) { Copy-Item -LiteralPath $PSCommandPath -Destination $installedScript -Force }
    $shell = New-Object -ComObject WScript.Shell
    try {
        $shortcut = $shell.CreateShortcut($shortcutPath)
        $shortcut.TargetPath = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
        $shortcut.Arguments = '-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "{0}" -Notify' -f $installedScript
        $shortcut.WorkingDirectory = $toolsDir
        $shortcut.IconLocation = "$dockerExe,0"
        $shortcut.WindowStyle = 7
        $shortcut.Description = 'Aparta el socket viejo de Docker Desktop y lo abre'
        $shortcut.Save()
    } finally {
        [void][Runtime.InteropServices.Marshal]::ReleaseComObject($shell)
    }
    Write-Log "Instalado: «$([IO.Path]::GetFileNameWithoutExtension($shortcutPath))» en el menú Inicio (copia en $installedScript)." Green
}

function Uninstall-Launcher {
    foreach ($path in $shortcutPath, $installedScript) {
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
    }
    Write-Log 'Quitados el acceso del menú Inicio y la copia del script.' Green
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
