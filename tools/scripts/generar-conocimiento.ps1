# Feature 041: arma lo que el asistente sabe del sistema (src/Core/IngenIA365ERP.Application/Assistant/Conocimiento/conocimiento.g.json) con el
# manual de la aplicacion, el mapa del menu y las recetas de docs/manual marcadas para el usuario final.
# Se corre al cambiar cualquiera de los tres; ElConocimientoDelAsistenteEstaAlDia falla si se olvida.
$env:ASISTENTE_ESCRIBIR_CONOCIMIENTO = 'si'
try {
    dotnet test (Join-Path $PSScriptRoot '..\..\tests\IngenIA365ERP.Shared.Tests') -m:1 --filter 'FullyQualifiedName~ElConocimientoDelAsistenteEstaAlDia'
}
finally { Remove-Item Env:ASISTENTE_ESCRIBIR_CONOCIMIENTO }
