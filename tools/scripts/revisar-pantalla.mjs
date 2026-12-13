#!/usr/bin/env node
// Feature 036 (etapa 2, T210): revisa una pantalla contra el estándar de interfaz y dice, línea por línea, qué componente va en
// vez de lo encontrado. Sin dependencias: Node 22.
//
//   node tools/scripts/revisar-pantalla.mjs <archivo.razor> [más archivos]   la revisión de esos archivos
//   node tools/scripts/revisar-pantalla.mjs --todo                           todas las pantallas, contra las listas de pendientes
//   node tools/scripts/revisar-pantalla.mjs --hook                           gancho de Claude Code: lee su JSON por la entrada
//
// Lee la MISMA tabla que las pruebas de arquitectura (tools/scripts/estandar-de-interfaz.json) y cuenta igual que
// tests/IngenIA365ERP.Architecture.Tests/Helpers/EstandarDeInterfaz.cs: se quitan los comentarios de Razor y de HTML sin mover
// las líneas, se saltan las líneas que empiezan con «//» y cada patrón se busca línea por línea. Si se cambia una mitad, se
// cambia la otra; «--todo» dice si las dos siguen dando lo mismo.
//
// Sale con 0 si no hay nada que corregir, con 1 si algún archivo subió su cuenta o incumple sin estar en la lista de
// pendientes, y con 2 si no se pudo leer algo. Como gancho sale siempre con 0: avisa, no bloquea el guardado.

import { existsSync, readFileSync, readdirSync } from 'node:fs';
import { dirname, join, relative, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';
import { execFileSync } from 'node:child_process';

const RAIZ_DEL_GUION = resolve(dirname(fileURLToPath(import.meta.url)), '..', '..');
const TABLA = 'tools/scripts/estandar-de-interfaz.json';
const PENDIENTES = 'tests/IngenIA365ERP.Architecture.Tests/Principles/Pendientes';
const REGLAS = { kit: 'LasPantallasUsanElKit', medidas: 'LasMedidasLasPoneElKit', tamano: 'LasPantallasNoPasanDeSuTamano' };
const UNIDADES = { kit: 'elemento(s) directo(s)', medidas: 'medida(s) propia(s)', tamano: 'líneas' };
const FIN_DE_NOMBRE = '(?![A-Za-z0-9_-])';
const BAJAR = regla => `ESTANDAR_ESCRIBIR_PENDIENTES=1 dotnet test tests/IngenIA365ERP.Architecture.Tests --filter "FullyQualifiedName~${regla}"`;

// ── La tabla y el ámbito ─────────────────────────────────────────────────────────────────────────────────────────────

/** La raíz del repositorio (o del worktree) al que pertenece un archivo: la carpeta de más arriba con la solución. */
function raizDe(archivo) {
  let carpeta = dirname(resolve(archivo));
  for (;;) {
    if (existsSync(join(carpeta, 'IngenIA365ERP.slnx'))) return carpeta;
    const arriba = dirname(carpeta);
    if (arriba === carpeta) return null;
    carpeta = arriba;
  }
}

const tablas = new Map();
function tablaDe(raiz) {
  if (tablas.has(raiz)) return tablas.get(raiz);
  let ruta = join(raiz, TABLA);
  if (!existsSync(ruta)) ruta = join(RAIZ_DEL_GUION, TABLA);
  const cruda = JSON.parse(readFileSync(ruta, 'utf8'));
  const conExpresion = p => ({ ...p, necesidades: p.necesidades ?? [], expresion: new RegExp(p.patron, 'g') });
  const tabla = {
    raices: cruda.ambito.raices,
    kit: cruda.ambito.kit,
    limite: cruda.ambito.limiteDeLineas,
    componentes: cruda.componentes,
    directos: cruda.directos.map(conExpresion),
    medidas: cruda.medidas.map(conExpresion),
    // El motor de un componente que YA existe: escrito directo fuera de sus archivos, cuenta.
    motoresConKit: cruda.componentes.filter(c => c.existe).flatMap(c => (c.motor ?? []).map(motor => ({
      motor,
      componente: c,
      expresion: new RegExp('<' + motor + FIN_DE_NOMBRE, 'g'),
      admitidos: new Set([...(c.archivos ?? []), ...(c.tambienEn ?? [])]),
    }))),
  };
  tablas.set(raiz, tabla);
  return tabla;
}

/** ¿Le toca el estándar? Un .razor bajo una raíz, que no es generado ni vive en la carpeta del kit. */
function enElAmbito(tabla, ruta) {
  return ruta.endsWith('.razor')
    && tabla.raices.some(r => ruta.startsWith(r + '/'))
    && !ruta.startsWith(tabla.kit)
    && !/\/obj\//i.test(ruta)
    && !/\/bin\//i.test(ruta);
}

// ── Contar ───────────────────────────────────────────────────────────────────────────────────────────────────────────

/** Las líneas de un fuente, sin comentarios y sin mover ninguna: la línea 120 sigue siendo la 120. */
function lineasDe(texto) {
  if (texto.charCodeAt(0) === 0xFEFF) texto = texto.slice(1);
  const enBlanco = m => m.replace(/[^\r\n]/g, ' ');
  texto = texto.replace(/@\*[\s\S]*?\*@/g, enBlanco).replace(/<!--[\s\S]*?-->/g, enBlanco);
  const lineas = texto.split(/\r\n|\n|\r/);
  if (lineas.length > 0 && lineas[lineas.length - 1] === '') lineas.pop();
  return lineas.map(l => (/^[ \t]*\/\//.test(l) ? '' : l));
}

const cuantos = (expresion, linea) => linea.match(expresion)?.length ?? 0;

function revisar(tabla, ruta, texto) {
  const lineas = lineasDe(texto);
  const motores = tabla.motoresConKit.filter(m => !m.admitidos.has(ruta));
  const kit = [];
  const medidas = [];
  lineas.forEach((linea, i) => {
    if (linea === '') return;
    for (const p of tabla.directos)
      for (let n = cuantos(p.expresion, linea); n > 0; n--)
        kit.push({ linea: i + 1, clave: p.clave, encontrado: p.encontrado, va: p.va, necesidades: p.necesidades });
    for (const m of motores)
      for (let n = cuantos(m.expresion, linea); n > 0; n--)
        kit.push({ linea: i + 1, clave: 'motor:' + m.motor, encontrado: `${m.motor} escrito directo`,
          va: `${m.componente.kit.join(' o ')}, que ya existe`, necesidades: [] });
    for (const p of tabla.medidas)
      for (let n = cuantos(p.expresion, linea); n > 0; n--)
        medidas.push({ linea: i + 1, clave: p.clave, encontrado: p.encontrado, va: p.va, necesidades: [] });
  });
  return { ruta, lineas: lineas.length, kit, medidas };
}

/** Las cuentas de una pantalla por regla: en tamaño, sus líneas si pasa del límite. */
const cuentasDe = (tabla, r) => ({ kit: r.kit.length, medidas: r.medidas.length, tamano: r.lineas > tabla.limite ? r.lineas : 0 });

// ── Las listas de pendientes ─────────────────────────────────────────────────────────────────────────────────────────

const listas = new Map();
/** La lista de una regla («ruta = cuenta» por línea, «#» comenta), o null si esta rama no la tiene. */
function pendientesDe(raiz, regla) {
  const clave = raiz + '|' + regla;
  if (listas.has(clave)) return listas.get(clave);
  const ruta = join(raiz, PENDIENTES, regla + '.txt');
  let lista = null;
  if (existsSync(ruta)) {
    lista = new Map();
    for (const cruda of readFileSync(ruta, 'utf8').split(/\r\n|\n|\r/)) {
      const linea = cruda.trim();
      if (linea === '' || linea[0] === '#') continue;
      const corte = linea.lastIndexOf(' = ');
      if (corte > 0) lista.set(linea.slice(0, corte), Number(linea.slice(corte + 3)));
    }
  }
  listas.set(clave, lista);
  return lista;
}

/** Cómo queda un archivo frente a la lista: limpio, igual, bajo, sobra, subio, nuevo o sinLista. */
function estadoDe(hoy, lista, ruta) {
  if (lista === null) return hoy === 0 ? 'limpio' : 'sinLista';
  const antes = lista.get(ruta);
  if (hoy === 0) return antes === undefined ? 'limpio' : 'sobra';
  if (antes === undefined) return 'nuevo';
  return hoy > antes ? 'subio' : hoy < antes ? 'bajo' : 'igual';
}

function frase(clave, estado, hoy, antes, tabla) {
  const regla = REGLAS[clave];
  const que = clave === 'tamano' ? `${miles(hoy)} líneas (el límite es ${tabla.limite})` : `${miles(hoy)} ${UNIDADES[clave]}`;
  switch (estado) {
    case 'limpio': return clave === 'tamano' ? 'dentro del límite.' : 'nada.';
    case 'igual': return `${que}; está en la lista de pendientes con ${miles(antes)}: no puede subir.`;
    case 'bajo': return `${que}; BAJÓ de ${miles(antes)}. Bien: ahora baje la lista → ${BAJAR(regla)}`;
    case 'sobra': return `ya cumple y sigue en la lista de pendientes con ${miles(antes)}. Bien: ahora quite su entrada → ${BAJAR(regla)}`;
    case 'subio': return `${que}; SUBIÓ de ${miles(antes)}: la prueba ${regla} falla. Hay que corregir el archivo.`;
    case 'nuevo': return `${que} y no está en la lista de pendientes: la prueba ${regla} falla. Hay que corregir el archivo.`;
    default: return `${que} (esta rama no tiene lista de pendientes para comparar).`;
  }
}

// ── El informe de un archivo ─────────────────────────────────────────────────────────────────────────────────────────

const miles = n => String(n).replace(/\B(?=(\d{3})+(?!\d))/g, '.');

/** Qué va en su lugar y, si el componente del kit todavía no existe, qué se usa mientras tanto. */
function leyenda(tabla, hallazgos) {
  const vistos = new Map();
  for (const h of hallazgos) if (!vistos.has(h.clave)) vistos.set(h.clave, h);
  const lineas = [];
  for (const h of vistos.values()) {
    lineas.push(`  • ${h.encontrado} → ${h.va}`);
    const mientras = h.necesidades
      .map(n => tabla.componentes.find(c => c.necesidad === n))
      .filter(c => c && !c.existe && c.mientras)
      .map(c => `${c.necesidad.toLowerCase()}: ${c.mientras}`);
    if (mientras.length > 0) lineas.push(`      hoy, mientras ese componente del kit no existe → ${mientras.join(' · ')}`);
  }
  return lineas;
}

function revisarArchivo(archivo) {
  const absoluta = resolve(archivo);
  if (!existsSync(absoluta)) return { archivo, error: 'no existe' };
  const raiz = raizDe(absoluta);
  if (raiz === null) return { archivo, fuera: true };
  const tabla = tablaDe(raiz);
  const ruta = relative(raiz, absoluta).split(sep).join('/');
  if (!enElAmbito(tabla, ruta)) return { archivo, ruta, fuera: true };
  const r = revisar(tabla, ruta, readFileSync(absoluta, 'utf8'));
  const cuentas = cuentasDe(tabla, r);
  const estados = {};
  const antes = {};
  for (const clave of Object.keys(REGLAS)) {
    const lista = pendientesDe(raiz, REGLAS[clave]);
    estados[clave] = estadoDe(cuentas[clave], lista, ruta);
    antes[clave] = lista?.get(ruta);
  }
  return { archivo, raiz, tabla, ...r, cuentas, estados, antes };
}

const porCorregir = r => !r.fuera && !r.error && Object.values(r.estados).some(e => e === 'subio' || e === 'nuevo');
const porBajar = r => !r.fuera && !r.error && Object.values(r.estados).some(e => e === 'bajo' || e === 'sobra');

function encabezado(r) {
  return [
    `  Kit:     ${frase('kit', r.estados.kit, r.cuentas.kit, r.antes.kit, r.tabla)}`,
    `  Medidas: ${frase('medidas', r.estados.medidas, r.cuentas.medidas, r.antes.medidas, r.tabla)}`,
    `  Tamaño:  ${frase('tamano', r.estados.tamano, r.cuentas.tamano, r.antes.tamano, r.tabla)}`,
  ];
}

function informeCompleto(r) {
  if (r.error) return `${r.archivo}: ${r.error}.`;
  if (r.fuera) return `${r.ruta ?? r.archivo}: no le toca el estándar de interfaz (no es una pantalla, o vive en la carpeta del kit).`;
  const texto = [r.ruta, ...encabezado(r)];
  const todos = [...r.kit.map(h => ({ ...h, regla: 'kit    ' })), ...r.medidas.map(h => ({ ...h, regla: 'medida ' }))]
    .sort((a, b) => a.linea - b.linea);
  if (todos.length > 0) {
    texto.push('', '  Línea por línea');
    for (const h of todos) texto.push(`    L${String(h.linea).padStart(5)}  ${h.regla} ${h.encontrado}`);
    texto.push('', '  Qué va en su lugar', ...leyenda(r.tabla, todos).map(l => '  ' + l));
  }
  if (r.cuentas.tamano > 0)
    texto.push('', `  Más de ${r.tabla.limite} líneas: lo que no cabe se parte en componentes de la pantalla (su carpeta en Shared/Components/<Módulo>/)`,
      '  o baja a un servicio. No se parte en archivos «partial» para esconder las líneas.');
  return texto.join('\n');
}

// ── Como gancho: breve, y primero lo que se acaba de tocar ───────────────────────────────────────────────────────────

/** Las líneas que cambiaron frente al último commit: un conjunto, «todas» si el archivo es nuevo, o null si git no responde. */
function lineasCambiadas(raiz, ruta) {
  const git = args => execFileSync('git', ['-C', raiz, ...args], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'], timeout: 8000 });
  try {
    git(['rev-parse', '--is-inside-work-tree']);
  } catch {
    return null;
  }
  try {
    git(['ls-files', '--error-unmatch', '--', ruta]);
  } catch {
    return 'todas';
  }
  try {
    const cambiadas = new Set();
    for (const m of git(['diff', '--unified=0', '--no-color', 'HEAD', '--', ruta]).matchAll(/^@@ -\d+(?:,\d+)? \+(\d+)(?:,(\d+))? @@/gm)) {
      const desde = Number(m[1]);
      const cuantas = m[2] === undefined ? 1 : Number(m[2]);
      for (let i = 0; i < cuantas; i++) cambiadas.add(desde + i);
    }
    return cambiadas;
  } catch {
    return null;
  }
}

function informeDelGancho(r) {
  if (r.error || r.fuera) return null;
  const todos = [...r.kit, ...r.medidas].sort((a, b) => a.linea - b.linea);
  const cambiadas = lineasCambiadas(r.raiz, r.ruta);
  const tocados = cambiadas === null ? [] : cambiadas === 'todas' ? todos : todos.filter(h => cambiadas.has(h.linea));
  // Sin nada que corregir, nada que bajar y nada en lo recién tocado, el gancho calla: no se repite lo pendiente en cada guardado.
  if (!porCorregir(r) && !porBajar(r) && tocados.length === 0) return null;

  const texto = [`Estándar de interfaz — ${r.ruta}`, ...encabezado(r)];
  const mostrar = tocados.length > 0 ? tocados : porCorregir(r) ? todos : [];
  if (mostrar.length > 0) {
    const tope = 25;
    texto.push(tocados.length > 0
      ? (cambiadas === 'todas' ? '  El archivo es nuevo:' : '  En las líneas que cambiaron frente al último commit:')
      : '  Lo que tiene hoy:');
    for (const h of mostrar.slice(0, tope)) texto.push(`    L${h.linea}  ${h.encontrado}`);
    if (mostrar.length > tope) texto.push(`    … y ${mostrar.length - tope} más`);
    texto.push('  Qué va en su lugar:', ...leyenda(r.tabla, mostrar));
  }
  texto.push(`  Todo, línea por línea: node tools/scripts/revisar-pantalla.mjs ${r.ruta}`,
    '  La tabla del estándar y los moldes: src/Presentation/IngenIA365ERP.Shared/CLAUDE.md');
  return texto.join('\n');
}

function comoGancho() {
  try {
    const entrada = JSON.parse(readFileSync(0, 'utf8'));
    const archivo = entrada?.tool_input?.file_path ?? entrada?.tool_response?.filePath;
    if (typeof archivo !== 'string' || !archivo.endsWith('.razor')) return;
    const texto = informeDelGancho(revisarArchivo(archivo));
    if (texto === null) return;
    process.stdout.write(JSON.stringify({ hookSpecificOutput: { hookEventName: 'PostToolUse', additionalContext: texto } }));
  } catch {
    // Un gancho que falla no debe estorbar el guardado: calla.
  }
}

// ── Todas las pantallas ──────────────────────────────────────────────────────────────────────────────────────────────

function* razorBajo(carpeta) {
  for (const entrada of readdirSync(carpeta, { withFileTypes: true })) {
    const ruta = join(carpeta, entrada.name);
    if (entrada.isDirectory()) {
      if (entrada.name !== 'obj' && entrada.name !== 'bin' && entrada.name !== 'node_modules') yield* razorBajo(ruta);
    } else if (entrada.name.endsWith('.razor')) {
      yield ruta;
    }
  }
}

function todas(raiz) {
  const tabla = tablaDe(raiz);
  const hoy = { kit: new Map(), medidas: new Map(), tamano: new Map() };
  const porTipo = new Map();
  let pantallas = 0;
  for (const carpeta of tabla.raices) {
    const absoluta = join(raiz, carpeta);
    if (!existsSync(absoluta)) continue;
    for (const archivo of razorBajo(absoluta)) {
      const ruta = relative(raiz, archivo).split(sep).join('/');
      if (!enElAmbito(tabla, ruta)) continue;
      pantallas++;
      const r = revisar(tabla, ruta, readFileSync(archivo, 'utf8'));
      const cuentas = cuentasDe(tabla, r);
      for (const clave of Object.keys(REGLAS)) if (cuentas[clave] > 0) hoy[clave].set(ruta, cuentas[clave]);
      for (const h of [...r.kit, ...r.medidas]) porTipo.set(h.clave, (porTipo.get(h.clave) ?? 0) + 1);
    }
  }

  const suma = mapa => [...mapa.values()].reduce((a, b) => a + b, 0);
  console.log(`Estándar de interfaz — ${miles(pantallas)} pantallas revisadas en ${tabla.raices.join(', ')}`);
  let diferencias = 0;
  for (const clave of Object.keys(REGLAS)) {
    const regla = REGLAS[clave];
    const lista = pendientesDe(raiz, regla);
    const total = clave === 'tamano'
      ? `${miles(hoy[clave].size)} archivos de más de ${tabla.limite} líneas`
      : `${miles(suma(hoy[clave]))} ${UNIDADES[clave]} en ${miles(hoy[clave].size)} archivos`;
    if (lista === null) {
      console.log(`  ${regla}: ${total}. Sin lista de pendientes en esta rama.`);
      continue;
    }
    const enLista = clave === 'tamano' ? `${miles(lista.size)} archivos` : `${miles(suma(lista))} en ${miles(lista.size)} archivos`;
    const distintos = [];
    for (const [ruta, cuenta] of hoy[clave]) {
      const antes = lista.get(ruta);
      if (antes === undefined) distintos.push(`    NUEVO  ${ruta}: ${cuenta}`);
      else if (cuenta !== antes) distintos.push(`    ${cuenta > antes ? 'SUBIÓ' : 'BAJÓ '}  ${ruta}: de ${antes} a ${cuenta}`);
    }
    for (const [ruta, antes] of lista) if (!hoy[clave].has(ruta)) distintos.push(`    SOBRA  ${ruta}: estaba con ${antes}`);
    diferencias += distintos.length;
    console.log(`  ${regla}: ${total}. Lista de pendientes: ${enLista}. ${distintos.length === 0 ? 'Cuadra.' : `${distintos.length} diferencia(s):`}`);
    for (const d of distintos.sort().slice(0, 60)) console.log(d);
    if (distintos.length > 60) console.log(`    … y ${distintos.length - 60} más`);
  }
  console.log('  Por tipo: ' + [...porTipo].sort((a, b) => b[1] - a[1]).map(([clave, n]) => `${clave} ${miles(n)}`).join(' · '));
  return diferencias === 0 ? 0 : 1;
}

// ── Entrada ──────────────────────────────────────────────────────────────────────────────────────────────────────────

const argumentos = process.argv.slice(2);
if (argumentos.includes('--hook')) {
  comoGancho();
  process.exit(0);
} else if (argumentos.includes('--todo')) {
  process.exit(todas(raizDe(join(process.cwd(), 'x')) ?? RAIZ_DEL_GUION));
} else if (argumentos.length === 0 || argumentos.includes('--help') || argumentos.includes('-h')) {
  console.log('Uso: node tools/scripts/revisar-pantalla.mjs <archivo.razor> [más archivos] | --todo | --hook');
  process.exit(argumentos.length === 0 ? 2 : 0);
} else {
  let salida = 0;
  argumentos.forEach((archivo, i) => {
    let r;
    try {
      r = revisarArchivo(archivo);
    } catch (e) {
      r = { archivo, error: `no se pudo revisar (${e.message})` };
    }
    if (i > 0) console.log('');
    console.log(informeCompleto(r));
    if (r.error) salida = 2;
    else if (porCorregir(r) && salida === 0) salida = 1;
  });
  process.exit(salida);
}
