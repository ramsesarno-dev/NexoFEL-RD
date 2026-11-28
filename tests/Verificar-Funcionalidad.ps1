[CmdletBinding()]
param(
    [string]$ServidorSql = ".\SQLEXPRESS"
)

$ErrorActionPreference = "Stop"
$raizProyecto = Split-Path -Parent $PSScriptRoot
$conexionAnterior = $env:NEXOFEL_TEST_SQL_CONNECTION
$directorioAnterior = Get-Location

function Ejecutar-Dotnet {
    param([string[]]$Argumentos)
    & dotnet @Argumentos
    if ($LASTEXITCODE -ne 0) {
        throw "La comprobacion se detuvo: dotnet devolvio $LASTEXITCODE."
    }
}

function Leer-Resultado {
    param([string]$Ruta)
    if (-not (Test-Path -LiteralPath $Ruta)) { throw "No se genero el resultado TRX esperado." }
    [xml]$trx = Get-Content -LiteralPath $Ruta -Raw
    $c = $trx.TestRun.ResultSummary.Counters
    if ([int]$c.total -le 0 -or [int]$c.failed -ne 0 -or [int]$c.notExecuted -ne 0 -or
        [int]$c.passed -ne [int]$c.total -or [int]$c.executed -ne [int]$c.total) {
        throw "Hay pruebas fallidas, omitidas o sin ejecutar. Revise el archivo TRX."
    }
    return [int]$c.passed
}

try {
    Set-Location -LiteralPath $raizProyecto
    if (-not (Test-Path -LiteralPath "NexoFELRD.sln")) { throw "Ejecute el script desde el proyecto NexoFEL RD." }
    $null = Get-Command dotnet -ErrorAction Stop
    if ([string]::IsNullOrWhiteSpace($env:NEXOFEL_TEST_SQL_CONNECTION)) {
        # Solo autenticacion integrada. Nunca se lee DefaultConnection ni se guarda una clave.
        if ($ServidorSql -notmatch '^[A-Za-z0-9_.()\\,:-]+$') { throw "El nombre de servidor no es valido." }
        $env:NEXOFEL_TEST_SQL_CONNECTION = "Server=$ServidorSql;Database=master;Integrated Security=True;Encrypt=False;TrustServerCertificate=True;"
    }
    # La fixture rechaza servidores remotos y bases distintas de master antes de crear datos.
    # Crea y elimina exclusivamente NexoFELRD_Tests_<GUID>; no borra la base de la aplicacion.
    $marca = (Get-Date).ToString("yyyyMMdd-HHmmss") + "-" + [guid]::NewGuid().ToString("N").Substring(0, 8)
    $resultados = Join-Path $raizProyecto ("TestResults\cierre\" + $marca)
    $unitarias = Join-Path $resultados "unitarias"
    $integracion = Join-Path $resultados "integracion"
    Ejecutar-Dotnet -Argumentos @("restore", "NexoFELRD.sln", "--disable-parallel", "--property:BuildInParallel=false")
    Ejecutar-Dotnet -Argumentos @("build", "NexoFELRD.sln", "--configuration", "Release", "--no-restore", "--maxcpucount:1")
    Ejecutar-Dotnet -Argumentos @("test", "tests/NexoFELRD.UnitTests", "--configuration", "Release", "--no-build",
        "--logger", "trx;LogFileName=unitarias.trx", "--results-directory", $unitarias)
    Ejecutar-Dotnet -Argumentos @("test", "tests/NexoFELRD.IntegrationTests", "--configuration", "Release", "--no-build",
        "--logger", "trx;LogFileName=integracion.trx", "--results-directory", $integracion)
    $total = (Leer-Resultado -Ruta (Join-Path $unitarias "unitarias.trx")) +
        (Leer-Resultado -Ruta (Join-Path $integracion "integracion.trx"))
    Write-Host ("VERIFICACION CORRECTA: " + $total + " pruebas aprobadas, sin fallos ni omisiones.")
    Write-Host ("Resultados: " + $resultados)
}
finally {
    $env:NEXOFEL_TEST_SQL_CONNECTION = $conexionAnterior
    Set-Location -LiteralPath $directorioAnterior
}
