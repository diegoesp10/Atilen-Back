# Una clave de cifrado para las copias de seguridad (TT_BACKUP_KEY del .env; docs/copias-de-seguridad.md): 32 bytes
# aleatorios en base64. Piloto, desarrollo y datos falsos la generan solos (Start-Docker.ps1); publicación la trae en
# .env.production. Guárdala también fuera del servidor, en el gestor de contraseñas: sin ella no se puede leer ninguna
# copia.
#   .\scripts\New-BackupKey.ps1
$ErrorActionPreference = 'Stop'
$bytes = New-Object byte[] 32
$random = [Security.Cryptography.RandomNumberGenerator]::Create()
try { $random.GetBytes($bytes) } finally { $random.Dispose() }
[Convert]::ToBase64String($bytes)
