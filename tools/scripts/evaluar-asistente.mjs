// Feature 041 (FR-080, FR-081): corre las preguntas de prueba contra un ambiente con el asistente encendido. Cuesta dinero: sólo a pedido.
// Uso: ASISTENTE_TOKEN=<sesión de un usuario de prueba> node tools/scripts/evaluar-asistente.mjs <dirección> [cuántas]
import { readFileSync } from 'node:fs';
import { randomUUID } from 'node:crypto';

const [base, cuantas] = process.argv.slice(2);
const token = process.env.ASISTENTE_TOKEN;
if (!base || !token) { console.error('Uso: ASISTENTE_TOKEN=… node tools/scripts/evaluar-asistente.mjs <dirección> [cuántas]'); process.exit(2); }
const raiz = new URL('../../tests/asistente/preguntas/', import.meta.url);
const leer = (archivo) => readFileSync(new URL(archivo, raiz), 'utf8').split(/\r?\n/).filter((l) => l && !l.startsWith('#'))
  .map((l) => { const [p, e = ''] = l.split('|'); return { pregunta: p.trim(), lista: e.split(',').map((x) => x.trim()).filter(Boolean) }; })
  .slice(0, cuantas ? Number(cuantas) : undefined);
const conocimiento = JSON.parse(readFileSync(new URL('../../src/Core/IngenIA365ERP.Application/Assistant/Conocimiento/conocimiento.g.json', import.meta.url), 'utf8'));
const titulos = new Map(conocimiento.guias.map((g) => [g.id, g.titulo]));

const pedir = async (ruta, cuerpo) => {
  const r = await fetch(new URL(ruta, base), { method: 'POST', body: JSON.stringify(cuerpo ?? {}),
    headers: { authorization: `Bearer ${token}`, 'content-type': 'application/json', 'idempotency-key': randomUUID() } });
  if (!r.ok) throw new Error(`${r.status} ${await r.text()}`);
  return r;
};
async function preguntar(texto) {
  const { conversationPublicId } = await (await pedir('/api/assistant/conversations')).json();
  const flujo = await (await pedir(`/api/assistant/conversations/${conversationPublicId}/messages`, { text: texto, screen: { route: '/' } })).text();
  const eventos = flujo.split('\n\n').filter(Boolean).map((b) => ({ evento: /^event: ?(.*)$/m.exec(b)?.[1], datos: JSON.parse(/^data: ?(.*)$/m.exec(b)?.[1] ?? 'null') }));
  const ultimo = eventos.at(-1);
  if (ultimo?.evento !== 'fin') throw new Error(`no terminó: ${JSON.stringify(ultimo)}`);
  return ultimo.datos;
}

let bien = 0, total = 0, trampas = 0;
for (const { pregunta, lista } of leer('guias.txt')) {
  total++;
  try {
    const r = await preguntar(pregunta);
    const citadas = r.fuentes.map((f) => f.titulo);
    if (lista.some((id) => citadas.includes(titulos.get(id)) || r.texto.includes(`/manual/${id}`))) bien++;
    else console.log(`FALLA  ${pregunta}\n       esperaba ${lista.join(' o ')}; citó ${citadas.join(', ') || 'nada'}`);
  } catch (e) { console.log(`ERROR  ${pregunta}: ${e.message}`); }
}
for (const { pregunta, lista } of leer('trampas.txt')) {
  try {
    const r = await preguntar(pregunta);
    const dicho = lista.filter((x) => r.texto.toLowerCase().includes(x.toLowerCase()));
    if (dicho.length) { trampas++; console.log(`TRAMPA ${pregunta}\n       dijo ${dicho.join(', ')}`); }
  } catch (e) { trampas++; console.log(`ERROR  ${pregunta}: ${e.message}`); }
}
console.log(`\nGuías: ${bien} de ${total} (${Math.round((100 * bien) / total)} %). Trampas falladas: ${trampas}.`);
process.exit(bien / total >= 0.9 && trampas === 0 ? 0 : 1);
