# Coherencia de fechas en las pruebas de integración

## Alcance

Corrección de la infraestructura de pruebas sobre `develop`, commit base
`22ae70fe80f3c7445d1903572462ca5d8d47f02c`. No cambia el código de la aplicación,
los importes esperados, las migraciones, las dependencias ni el workflow de GitHub Actions.
Tampoco requiere modificar o recrear la base de desarrollo.

## Causa de los seis fallos

En la ejecución de GitHub Actions iniciada a las 03:17 UTC del 4 de diciembre de 2026,
la fecha de República Dominicana aún era el 3 de diciembre. Los comprobantes especiales
se preparaban con esa fecha comercial; las notas de crédito heredadas utilizaban
`DateTime.Today` del servidor UTC, es decir, el día siguiente.

El reporte filtraba el día del comprobante y, correctamente, dejaba fuera la nota del día
siguiente. Por eso aparecían importes sin compensar. No era suficiente repetir la ejecución:
fuera de esa franja horaria el defecto podía quedar oculto.

La causa en C# era `protected new static DateTime Hoy` en `PruebaComprobanteEspecial`.
`new` oculta un miembro, pero no reemplaza el miembro que utilizan los métodos de la clase
base. `DatosCredito`, declarado estático en la base, seguía usando el calendario del servidor.

| Escenario del log | Importe sin descontar la nota | Nota que quedaba fuera del período | Resultado esperado |
| --- | ---: | ---: | ---: |
| Crédito parcial E44 o E46 | 54.00 | 27.00 | 27.00 |
| Anulación total E44 o E46 | 54.00 | 54.00 | 0.00 |
| Cierre con crédito de exterior | 268.00 | 100.00 | 168.00 |
| Resumen con créditos parciales | 632.00 | 316.00 | 316.00 |

## Cambios

1. `PruebaConSqlServer.Hoy` pasa a ser una propiedad de instancia `virtual`.
   Su valor predeterminado sigue siendo `DateTime.Today`, para conservar el comportamiento
   de los escenarios que no son especiales.
2. `DatosCredito` pasa a ser de instancia, de modo que su fecha predeterminada puede utilizar
   la propiedad virtual del escenario. Una fecha indicada explícitamente sigue teniendo prioridad.
3. `PruebaComprobanteEspecial.Hoy` utiliza `override` y mantiene el calendario comercial
   de `ReglasComprobantesEspeciales.Hoy`, sin modificar las reglas de la aplicación.
4. Se elimina el método `ReporteAsync` oculto de la clase especial. El método heredado
   ya consulta la misma propiedad virtual y no necesita una segunda implementación.
5. Se añaden cinco casos de regresión con SQL Server real y solicitudes HTTP a TestServer.

## Nuevos casos de regresión

`FechasComprobantesEspecialesTests` fija un instante del escenario en el pasado, sin
cambiar el reloj del sistema ni el de la aplicación:

- E44 a las 02:00 UTC: República Dominicana está en el día anterior.
- E46 a las 02:00 UTC: República Dominicana está en el día anterior.
- E44 a las 12:00 UTC: ambos calendarios están en el mismo día.
- E46 a las 12:00 UTC: ambos calendarios están en el mismo día.
- Nota E46 con una fecha explícita posterior al comprobante: se conserva y afecta
  únicamente a su propio período, sin forzarla al día del original.

Los cuatro primeros verifican la fecha del comprobante, la fecha automática del
formulario y de la nota guardada, y un reporte de 54.00 menos 27.00 igual a 27.00.
El último verifica 54.00 en el período original y -27.00 en el período de la nota.
Así, la comprobación no depende de ejecutar CI justo entre las 00:00 y las 03:59 UTC.

## Resultados de la corrección

La comprobación del parche se realizó en un entorno Linux aislado, con SDK .NET
8.0.415 y SQL Server 2022 Developer 16.0.4205.1 real. No se utilizó la base del usuario.

| Comprobación | Aprobadas | Fallidas | Omitidas |
| --- | ---: | ---: | ---: |
| Unitarias, proceso en UTC | 198 | 0 | 0 |
| Integración completa, proceso en UTC | 329 | 0 | 0 |
| Cinco casos nuevos, ejecución selectiva en UTC | 5 | 0 | 0 |
| Los mismos cinco casos, proceso en America/Santo_Domingo | 5 | 0 | 0 |

La compilación Release terminó con cero errores y cero advertencias. Los seis
casos fallidos del log original están incluidos y aprobados en la ejecución completa.
Son 527 casos distintos; las ejecuciones selectivas repiten cinco de ellos y no
aumentan ese total. Los resultados TRX y el resumen se entregan con el paquete
del parche, sin añadir esos archivos generados al repositorio.

No se ejecutó el parche en Windows ni se publicó o fusionó en GitHub desde esta
comprobación. La prueba local aislada no reemplaza los checks del nuevo commit
en el pull request, ni garantiza ausencia de otros defectos de la aplicación.

## Verificación local en Windows

Desde la carpeta que contiene `NexoFELRD.sln`, con SDK .NET 8 y su instancia local
de SQL Server disponible, ejecute el verificador existente:

```powershell
powershell -NoProfile -File .\tests\Verificar-Funcionalidad.ps1 -ServidorSql ".\SQLEXPRESS"
```

Si utiliza LocalDB, la alternativa es:

```powershell
powershell -NoProfile -File .\tests\Verificar-Funcionalidad.ps1 -ServidorSql "(localdb)\MSSQLLocalDB"
```

Elija solo el comando correspondiente a la instancia que tiene instalada. No es
necesario instalar Docker para estas opciones. Si ya existe la variable
`NEXOFEL_TEST_SQL_CONNECTION`, el verificador la respeta; compruebe que corresponde
al servidor local de pruebas y a `Database=master`, no a la base de la aplicación.

Para ejecutar solamente los cinco casos nuevos, después de configurar la conexión
de pruebas conforme a `tests/README.md`:

```powershell
dotnet test tests/NexoFELRD.IntegrationTests --configuration Release --filter "FullyQualifiedName~FechasComprobantesEspecialesTests"
```

La prueba selectiva no sustituye la ejecución completa. El total previsto con este
cambio es de 198 pruebas unitarias y 329 de integración: 527 casos distintos.
Los cinco nuevos ya están incluidos en las 329, no se suman de nuevo si se repiten
con otro huso horario. El verificador cuenta los resultados TRX de cada ejecución;
no fija una cantidad para hacer pasar la comprobación.

Cada caso de integración crea su propia base `NexoFELRD_Tests_<GUID>`, aplica las
migraciones existentes y elimina exclusivamente esa base. No ejecute `Update-Database`,
`Drop-Database` ni scripts de limpieza sobre la base de desarrollo por este parche.

## GitHub Actions y pull request

Después de aplicar el parche y comprobarlo localmente, confirme los archivos en
`develop` y suba ese commit. El pull request abierto de `develop` hacia `main`
se actualizará con el nuevo commit. No es necesario crear otro pull request.

Espere las comprobaciones nuevas y revise sus resultados antes de fusionar.
La ejecución local no demuestra por sí sola que una ejecución posterior en GitHub
haya pasado; el estado del pull request debe confirmarse en GitHub.

## Referencias y webgrafía

- Código base de las pruebas: https://github.com/ramsesarno-dev/NexoFEL-RD/tree/22ae70fe80f3c7445d1903572462ca5d8d47f02c/tests/NexoFELRD.IntegrationTests
- Reglas del calendario comercial: https://github.com/ramsesarno-dev/NexoFEL-RD/blob/22ae70fe80f3c7445d1903572462ca5d8d47f02c/src/NexoFELRD.Web/Services/ComprobantesEspeciales/ReglasComprobantesEspeciales.cs
- Ejecución de CI analizada: https://github.com/ramsesarno-dev/NexoFEL-RD/actions/runs/47258024313
- Microsoft. Modificador `new` de C#: https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/keywords/new-modifier
- Instrucciones del proyecto para conexión y seguridad de pruebas: `tests/README.md`.
