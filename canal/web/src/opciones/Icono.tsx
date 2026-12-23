import type { ReactNode } from 'react'

// Los íconos de la lista cerrada del catálogo (IconosDeOpciones en el ERP), dibujados aquí: trazo de 24 × 24 con el color del texto.
// Uno que esta versión no conoce se dibuja como genérico (FR-020).
const TRAZOS: Record<string, ReactNode> = {
  generico: <><rect x="4" y="4" width="6.5" height="6.5" rx="1.5" /><rect x="13.5" y="4" width="6.5" height="6.5" rx="1.5" /><rect x="4" y="13.5" width="6.5" height="6.5" rx="1.5" /><rect x="13.5" y="13.5" width="6.5" height="6.5" rx="1.5" /></>,
  link: <><path d="M10 14a4 4 0 0 0 6 .4l2.8-2.8a4 4 0 0 0-5.7-5.7L11.7 7.3" /><path d="M14 10a4 4 0 0 0-6-.4l-2.8 2.8a4 4 0 0 0 5.7 5.7l1.4-1.4" /></>,
  info: <><circle cx="12" cy="12" r="8.5" /><path d="M12 11v5M12 8v.01" /></>,
  wallet: <><path d="M18 7V5.5A1.5 1.5 0 0 0 16.5 4H6a2 2 0 0 0 0 4h12.5A1.5 1.5 0 0 1 20 9.5v9a1.5 1.5 0 0 1-1.5 1.5H6a2 2 0 0 1-2-2V6" /><path d="M16 14v.01" /></>,
  card: <><rect x="3.5" y="5.5" width="17" height="13" rx="2" /><path d="M3.5 10h17M7 15h3" /></>,
  receipt: <><path d="M6 3.5v17l2-1.3 2 1.3 2-1.3 2 1.3 2-1.3 2 1.3v-17l-2 1.3-2-1.3-2 1.3-2-1.3-2 1.3z" /><path d="M9 9h6M9 13h6" /></>,
  document: <><path d="M7 3.5h7l4 4V19a1.5 1.5 0 0 1-1.5 1.5h-9.5A1.5 1.5 0 0 1 5.5 19V5A1.5 1.5 0 0 1 7 3.5z" /><path d="M14 3.5V8h4M9 12.5h6M9 16h6" /></>,
  coins: <><ellipse cx="9" cy="7" rx="5.5" ry="2.8" /><path d="M3.5 7v4c0 1.5 2.5 2.8 5.5 2.8s5.5-1.3 5.5-2.8V7" /><path d="M9.5 13.8V17c0 1.5 2.5 2.8 5.5 2.8s5.5-1.3 5.5-2.8v-4c0-1.4-2.2-2.6-5-2.8" /><path d="M20.5 13c0 1.5-2.5 2.8-5.5 2.8-1 0-2-.1-2.8-.4" /></>,
  car: <><path d="M4 16.5v-4l2-5a1.5 1.5 0 0 1 1.4-1h9.2A1.5 1.5 0 0 1 18 7.5l2 5v4z" /><path d="M4.5 12h15M7 16.5V18.5M17 16.5V18.5M7.5 14.3v.01M16.5 14.3v.01" /></>,
  phone: <path d="M6 4h3l1.5 4-2 1.5a10 10 0 0 0 5 5l1.5-2 4 1.5v3a1.5 1.5 0 0 1-1.6 1.5C10.5 18 5.5 13 4.5 5.6A1.5 1.5 0 0 1 6 4z" />,
  mail: <><rect x="3.5" y="5.5" width="17" height="13" rx="2" /><path d="m4 7 8 6 8-6" /></>,
  chat: <><path d="M5.5 4.5h13A1.5 1.5 0 0 1 20 6v9a1.5 1.5 0 0 1-1.5 1.5H12l-4.5 3.5v-3.5h-2A1.5 1.5 0 0 1 4 15V6a1.5 1.5 0 0 1 1.5-1.5z" /><path d="M8 9h8M8 12.5h5" /></>,
  calendar: <><rect x="4" y="5.5" width="16" height="15" rx="2" /><path d="M4 10h16M8.5 3.5v4M15.5 3.5v4M8 14h.01M12 14h.01M16 14h.01M8 17h.01M12 17h.01" /></>,
  clock: <><circle cx="12" cy="12" r="8.5" /><path d="M12 7.5V12l3 2" /></>,
  map: <><path d="M12 21s6.5-5.8 6.5-11a6.5 6.5 0 0 0-13 0c0 5.2 6.5 11 6.5 11z" /><circle cx="12" cy="10" r="2.3" /></>,
  building: <><path d="M5.5 20.5V5A1.5 1.5 0 0 1 7 3.5h7A1.5 1.5 0 0 1 15.5 5v15.5M15.5 10h2A1.5 1.5 0 0 1 19 11.5v9M3.5 20.5h17" /><path d="M9 7.5h3M9 11h3M9 14.5h3" /></>,
  people: <><circle cx="9" cy="8.5" r="3.2" /><path d="M3 19.5c.3-3.4 2.7-5.5 6-5.5s5.7 2.1 6 5.5M15.5 5.7a3.2 3.2 0 0 1 0 5.6M17.5 14.5c2 .7 3.3 2.5 3.5 5" /></>,
  news: <><path d="M4 5.5h12.5V18a2 2 0 0 0 2 2H6a2 2 0 0 1-2-2zM16.5 9H20v9a1.7 1.7 0 0 1-1.7 2" /><path d="M7 9h6M7 12.5h6M7 16h4" /></>,
  megaphone: <><path d="M4 10v4a1 1 0 0 0 1 1h2.5l9 4.5v-15L7.5 9H5a1 1 0 0 0-1 1zM19.5 10v4" /><path d="M8 15v4.5h2.5V16.5" /></>,
  gift: <><rect x="4" y="8.5" width="16" height="4" rx="1" /><path d="M5.5 12.5v7a1 1 0 0 0 1 1h11a1 1 0 0 0 1-1v-7M12 8.5v12M12 8.5C9 8.5 7.5 7.5 7.5 6s2.5-2.5 4.5 2.5C14 3.5 16.5 4.5 16.5 6S15 8.5 12 8.5z" /></>,
  handshake: <><path d="m3 7 3-1.5 4 1 2-1 2 1 4-1L21 7v7l-2.5 1" /><path d="m12 7.5-3.5 3.3c1 1.2 2.5 1 3.5 0l1-.8 5 4.5c1 1-.4 2.5-1.5 1.5.8 1-.7 2.2-1.6 1.3.5 1-1 1.8-1.9 1L6 14.5 3 14V7" /></>,
  heart: <path d="M12 20s-8-4.8-8-10.5A4.5 4.5 0 0 1 12 7a4.5 4.5 0 0 1 8 2.5C20 15.2 12 20 12 20z" />,
  health: <><rect x="4" y="4" width="16" height="16" rx="3.5" /><path d="M12 8v8M8 12h8" /></>,
  school: <><path d="m3 9.5 9-4.5 9 4.5-9 4.5z" /><path d="M7 11.5v4.5c1.3 1.3 3 2 5 2s3.7-.7 5-2v-4.5M21 9.5V15" /></>,
  home: <><path d="m4 11 8-7 8 7v8a1.5 1.5 0 0 1-1.5 1.5h-13A1.5 1.5 0 0 1 4 19z" /><path d="M9.5 20.5v-6h5v6" /></>,
  chart: <><path d="M4 4v16h16" /><path d="M8.5 16v-4M12.5 16V8M16.5 16v-6" /></>,
  vote: <><path d="M5 13H4v7.5h16V13h-1" /><path d="M7 16h10M8 13V4.5A1 1 0 0 1 9 3.5h6a1 1 0 0 1 1 1V13zM10 8.5l1.5 1.5L14 7" /></>,
  ticket: <><path d="M4 7h16v3a2 2 0 0 0 0 4v3H4v-3a2 2 0 0 0 0-4z" /><path d="M14 7v2M14 11v2M14 15v2" /></>,
  shield: <><path d="M12 3.5 19 6v5.5c0 4.5-3 7.7-7 9-4-1.3-7-4.5-7-9V6z" /><path d="m9 12 2 2 4-4" /></>,
  help: <><circle cx="12" cy="12" r="8.5" /><path d="M9.7 9.5A2.4 2.4 0 0 1 12 8c1.4 0 2.5.9 2.5 2.2 0 1.6-2.5 1.8-2.5 3.5M12 16.5v.01" /></>,
  star: <path d="m12 4 2.5 5.2 5.5.8-4 4 1 5.7-5-2.7-5 2.7 1-5.7-4-4 5.5-.8z" />,
  // Los de la app misma: no los escoge nadie.
  menu: <path d="M4.5 7h15M4.5 12h15M4.5 17h15" />,
  person: <><circle cx="12" cy="8" r="3.8" /><path d="M4.5 20c.5-4 3.4-6.2 7.5-6.2s7 2.2 7.5 6.2" /></>,
  switch: <path d="M4 8.5h14l-3.5-3.5M20 15.5H6L9.5 19" />,
  exit: <path d="M13.5 4H6.5A1.5 1.5 0 0 0 5 5.5v13A1.5 1.5 0 0 0 6.5 20h7M10.5 12H20l-3.5-3.5M20 12l-3.5 3.5" />,
}

/** Un ícono decorativo: el nombre de la opción va siempre escrito al lado. */
export function Icono({ nombre }: { nombre: string }) {
  return (
    <svg className="icono" viewBox="0 0 24 24" width="24" height="24" fill="none" stroke="currentColor" strokeWidth="1.7"
      strokeLinecap="round" strokeLinejoin="round" aria-hidden="true" focusable="false">
      {Object.hasOwn(TRAZOS, nombre) ? TRAZOS[nombre] : TRAZOS.generico}
    </svg>
  )
}

/** Para las pruebas: ¿el ícono tiene dibujo propio? */
export const tieneDibujo = (nombre: string): boolean => Object.hasOwn(TRAZOS, nombre)
