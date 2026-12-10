# Aplica a un bucket de Cloudflare R2 sus reglas de ciclo de vida: las de infra\r2\<bucket>.lifecycle.json, que es el
# cuerpo tal cual de la API de Cloudflare. El fichero es toda la configuración del bucket: la API sustituye las reglas
# enteras, así que lo que no esté en él desaparece.
#   .\infra\r2\Set-R2Lifecycle.ps1 -Bucket atilen-videos-pruebas -WhatIf   Enseña las reglas del bucket y las del
#                                                                          fichero, sin tocar nada.
#   .\infra\r2\Set-R2Lifecycle.ps1 -Bucket atilen-videos-pruebas           Las aplica (pide confirmación) y comprueba
#                                                                          que el bucket ha quedado igual que el fichero.
#   .\infra\r2\Set-R2Lifecycle.ps1 -Bucket atilen-copias                   Las del bucket de las copias de seguridad.
# Necesita un token de la API de Cloudflare con el permiso «Workers R2 Storage Write» (para -WhatIf basta «Read») en
# CLOUDFLARE_API_TOKEN; si no está, lo pide sin enseñarlo, y no se guarda en ningún sitio. No vale la clave S3 del servicio
# de vídeo, y así tiene que seguir: esa solo lee y escribe archivos, nunca la configuración del bucket.
[CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'High')]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^[a-z0-9][a-z0-9-]{1,61}[a-z0-9]$')]
    [string]$Bucket,

    # La del bucket, que se elige al crearlo: "eu" para los de la Unión Europea, vacío si no tiene.
    [string]$Jurisdiction = 'eu',

    # Por defecto, la del servicio de vídeo (Videos:Storage:R2:AccountId de su appsettings.json).
    [string]$AccountId
)

$ErrorActionPreference = 'Stop'

$rulesFile = Join-Path $PSScriptRoot "$Bucket.lifecycle.json"
if (-not (Test-Path $rulesFile)) { throw "No hay reglas para el bucket ${Bucket}: falta infra\r2\$Bucket.lifecycle.json." }
$desiredJson = [IO.File]::ReadAllText($rulesFile, [Text.Encoding]::UTF8)
$desired = @(($desiredJson | ConvertFrom-Json).rules)

# La app es la única que borra vídeos: con una regla que borrara archivos, la base y el espacio de cada club contarían
# vídeos que ya no están. Solo el bucket de las copias de seguridad (Backup:Store:R2:Bucket de la API) borra por reglas:
# cada copia, cuando pasa su tiempo (docs/copias-de-seguridad.md).
$apiSettings = (Resolve-Path (Join-Path $PSScriptRoot '..\..\src\Atilen.Api\appsettings.json')).Path
$backupBucket = ([IO.File]::ReadAllText($apiSettings, [Text.Encoding]::UTF8) | ConvertFrom-Json).Backup.Store.R2.Bucket
if ($Bucket -ne $backupBucket -and ($desired | Where-Object { $_.deleteObjectsTransition })) {
    throw "$Bucket.lifecycle.json tiene una regla que borra archivos, y los vídeos solo los borra la app."
}

if (-not $AccountId) {
    $settings = (Resolve-Path (Join-Path $PSScriptRoot '..\..\src\Atilen.Videos\appsettings.json')).Path
    $AccountId = ([IO.File]::ReadAllText($settings, [Text.Encoding]::UTF8) | ConvertFrom-Json).Videos.Storage.R2.AccountId
    if (-not $AccountId) { throw 'Falta -AccountId y no está en Videos:Storage:R2:AccountId del servicio de vídeo.' }
}

$token = $env:CLOUDFLARE_API_TOKEN
if (-not $token) {
    $secure = Read-Host 'Token de la API de Cloudflare (Workers R2 Storage Write)' -AsSecureString
    $token = (New-Object System.Net.NetworkCredential('', $secure)).Password
}
if (-not $token) { throw 'Sin un token de la API de Cloudflare no se puede leer ni cambiar el bucket.' }

$uri = "https://api.cloudflare.com/client/v4/accounts/$AccountId/r2/buckets/$Bucket/lifecycle"
$headers = @{ Authorization = "Bearer $token" }
if ($Jurisdiction) { $headers['cf-r2-jurisdiction'] = $Jurisdiction }

# Lo que contesta Cloudflare cuando falla, nunca la petición (lleva el token en la cabecera).
function Get-CloudflareError($ErrorRecord) {
    $body = $ErrorRecord.ErrorDetails.Message
    if ($body) {
        try {
            $errors = @(($body | ConvertFrom-Json).errors)
            if ($errors.Count -gt 0) { return ($errors | ForEach-Object { "$($_.code) $($_.message)" }) -join '; ' }
        }
        catch { }
        return $body
    }
    return $ErrorRecord.Exception.Message
}

function Invoke-Lifecycle([string]$Method, [string]$Body) {
    $request = @{ Method = $Method; Uri = $uri; Headers = $headers }
    if ($Body) {
        $request.Body = [Text.Encoding]::UTF8.GetBytes($Body)
        $request.ContentType = 'application/json'
    }
    try { return Invoke-RestMethod @request }
    catch { throw "Cloudflare no ha aceptado el $Method de las reglas de ${Bucket}: $(Get-CloudflareError $_)" }
}

function Format-Condition($Condition) {
    if ($Condition.type -eq 'Age') {
        $days = $Condition.maxAge / 86400
        if ($days -eq 1) { return 'a 1 día' }
        return "a los $days días"
    }
    return "el $($Condition.date)"
}

# Una línea por regla con lo que hace: así se comparan las del bucket con las del fichero, aunque Cloudflare devuelva los
# campos en otro orden.
function Format-Rule($Rule) {
    $actions = @()
    foreach ($transition in @($Rule.storageClassTransitions)) {
        if ($transition) { $actions += "pasar a $($transition.storageClass) $(Format-Condition $transition.condition)" }
    }
    if ($Rule.abortMultipartUploadsTransition) {
        $actions += "abortar las subidas sin terminar $(Format-Condition $Rule.abortMultipartUploadsTransition.condition)"
    }
    if ($Rule.deleteObjectsTransition) { $actions += "BORRAR $(Format-Condition $Rule.deleteObjectsTransition.condition)" }
    $where = if ($Rule.conditions.prefix) { $Rule.conditions.prefix } else { 'todo el bucket' }
    $state = if ($Rule.enabled) { '' } else { ' (desactivada)' }
    return "$($Rule.id)$state · $where · $($actions -join ', ')"
}

function Get-BucketRules {
    return @((Invoke-Lifecycle 'GET').result.rules | Where-Object { $_ } | ForEach-Object { Format-Rule $_ } | Sort-Object)
}

function Show-Rules([string]$Title, [string[]]$Rules) {
    Write-Host $Title -ForegroundColor Cyan
    if (-not $Rules) { Write-Host '  (ninguna)'; return }
    $Rules | ForEach-Object { Write-Host "  $_" }
}

$wanted = @($desired | ForEach-Object { Format-Rule $_ } | Sort-Object)
$current = Get-BucketRules
Show-Rules "Reglas del bucket $Bucket ahora:" $current
Show-Rules "Reglas de $Bucket.lifecycle.json:" $wanted

if (($current -join "`n") -ceq ($wanted -join "`n")) {
    Write-Host 'El bucket ya tiene estas reglas: no hay nada que cambiar.' -ForegroundColor Green
    return
}

if (-not $PSCmdlet.ShouldProcess($Bucket, 'Sustituir sus reglas de ciclo de vida por las del fichero')) { return }

Invoke-Lifecycle 'PUT' $desiredJson | Out-Null
$applied = Get-BucketRules
if (($applied -join "`n") -cne ($wanted -join "`n")) {
    Show-Rules "Reglas del bucket $Bucket después:" $applied
    throw 'Cloudflare ha aceptado las reglas, pero el bucket no ha quedado igual que el fichero.'
}
Write-Host "Reglas aplicadas a $Bucket. Los archivos que ya las cumplen cambian en las próximas 24 horas." -ForegroundColor Green
