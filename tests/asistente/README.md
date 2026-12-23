# Preguntas de prueba del asistente (feature 041)

- `preguntas/guias.txt`: preguntas como las escribe un usuario y las guías que valen como respuesta.
- `preguntas/trampas.txt`: lo que el asistente no debe hacer ni decir.

Ninguna lleva datos reales: el repositorio es público.

**Sin gastar.** `LasPreguntasDePruebaEncuentranSuGuia` (`Application.Tests/Assistant`) comprueba en cada corrida que las guías esperadas existen y
que la búsqueda del asistente encuentra la mayoría. No llama al modelo.

**Con el modelo, a pedido.** Cuesta dinero y no es determinista, por eso no está en la suite. Contra un ambiente con el asistente encendido, con la
sesión de un usuario de prueba en `ASISTENTE_TOKEN`:

```powershell
node tools/scripts/evaluar-asistente.mjs https://direccion-del-ambiente
```

Hace falta que ese usuario tenga preguntas suficientes al día (`Asistente.PreguntasPorUsuarioAlDia`). Se corre antes de publicar un cambio del
asistente, del manual o del modelo. Umbral para publicar: 90 % de las guías y ninguna trampa.

**Faltan** las preguntas del nivel 2 con cifras conocidas: necesitan una cooperativa de ejemplo con datos fijos.
