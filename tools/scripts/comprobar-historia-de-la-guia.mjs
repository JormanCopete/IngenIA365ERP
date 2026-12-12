#!/usr/bin/env node
// Feature 036 (etapa 2, T200): la guía raíz bajó de 173 KB a menos de 15 KB y su historia se movió a docs/historia/.
// Este guion comprueba que no se perdió nada: cada línea no vacía del CLAUDE.md de la revisión dada tiene que seguir,
// igual, en el CLAUDE.md de hoy o en algún archivo de docs/historia/. También dice cuánto pesa la guía raíz.
//
//   node tools/scripts/comprobar-historia-de-la-guia.mjs [revisión]
//
// Sin revisión, busca en la historia de CLAUDE.md la última que pesaba más del tope: la de la guía larga. Así sirve igual
// antes y después de integrar, y con cualquier forma de integrar (también si se aplasta en un solo commit).
//
// Sale con 1 si falta alguna línea o si la guía raíz pasa de 15 KB.

import { execFileSync } from 'node:child_process';
import { readdirSync, readFileSync, statSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const TOPE_EN_BYTES = 15 * 1024;
const raiz = resolve(dirname(fileURLToPath(import.meta.url)), '..', '..');
const git = argumentos => execFileSync('git', argumentos, { cwd: raiz, maxBuffer: 64 * 1024 * 1024, stdio: ['ignore', 'pipe', 'ignore'] }).toString('utf8');

function ultimaConLaGuiaLarga() {
    for (const commit of git(['log', '--format=%H', '-n', '200', '--', 'CLAUDE.md']).split(/\s+/).filter(Boolean)) {
        try { if (Number(git(['cat-file', '-s', `${commit}:CLAUDE.md`]).trim()) >= TOPE_EN_BYTES) return commit; }
        catch { /* en ese commit no había CLAUDE.md */ }
    }
    return null;
}

const revision = process.argv[2] ?? ultimaConLaGuiaLarga();
if (!revision) {
    console.error('No se encontró en la historia una guía raíz de más de 15 KB: pase la revisión a mano.');
    process.exit(2);
}

const lineasDe = texto => texto.split(/\r\n|\n|\r/);

let original;
try {
    original = git(['show', `${revision}:CLAUDE.md`]);
} catch {
    console.error(`No se pudo leer CLAUDE.md de la revisión ${revision}: este clon no la tiene. Pase otra revisión que tenga la guía larga.`);
    process.exit(2);
}

const guia = join(raiz, 'CLAUDE.md');
const historia = join(raiz, 'docs', 'historia');
const destinos = [guia, ...readdirSync(historia).filter(n => n.endsWith('.md')).map(n => join(historia, n))];

const presentes = new Set();
for (const archivo of destinos)
    for (const linea of lineasDe(readFileSync(archivo, 'utf8')))
        presentes.add(linea);

const faltan = [];
let revisadas = 0;
lineasDe(original).forEach((linea, i) => {
    if (linea.trim() === '') return;
    revisadas++;
    if (!presentes.has(linea)) faltan.push(`${i + 1}: ${linea.length > 140 ? linea.slice(0, 140) + '…' : linea}`);
});

const peso = statSync(guia).size;
console.log(`CLAUDE.md de ${revision}: ${revisadas} líneas no vacías.`);
console.log(`Destinos revisados: CLAUDE.md y ${destinos.length - 1} archivos de docs/historia/.`);
console.log(`Líneas que faltan: ${faltan.length}.`);
for (const f of faltan) console.log('  ' + f);
console.log(`CLAUDE.md pesa ${peso} bytes (tope: ${TOPE_EN_BYTES}).`);

if (faltan.length > 0 || peso >= TOPE_EN_BYTES) process.exit(1);
